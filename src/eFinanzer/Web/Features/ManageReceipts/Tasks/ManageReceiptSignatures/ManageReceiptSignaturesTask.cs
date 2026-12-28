using System.Data;
using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Models;
using eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt.Errors;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;

public interface IManageReceiptSignaturesTask
{
    /// <summary>
    /// Active signatures of all documents of the receipt, oldest first
    /// </summary>
    Task<Result<ReceiptSignatureDto[]>> List(string accountingUnitKey, string fiscalYearKey, string number, CancellationToken ct);

    /// <summary>
    /// Does not check whether the user may sign the slot
    /// </summary>
    Task<Result> Sign(SignReceiptCommand command, CancellationToken ct);

    /// <summary>
    /// Revokes the active signature of the user in the slot
    /// </summary>
    Task<Result> Withdraw(WithdrawReceiptSignatureCommand command, CancellationToken ct);

    /// <summary>
    /// Hash of the data covered by signatures. They have to be revoked when it changes.
    /// </summary>
    /// <param name="receipt">With its files, its positions and their files loaded</param>
    string ComputeDataHash(Receipt receipt);

    /// <summary>
    /// False if the signature or the receipt was altered outside of eFinanzer, or the signing key is unknown. Both have
    /// to be loaded from the same snapshot of the database.
    /// </summary>
    /// <param name="receipt">With its files, its positions and their files loaded</param>
    bool IsValid(ReceiptSignature signature, Receipt receipt);
}

public class ManageReceiptSignaturesTask(
    EFinanzerDbContext context,
    IManageReceiptFilesTask manageReceiptFilesTask,
    IReceiptSigner receiptSigner,
    TimeProvider timeProvider,
    ILogger<ManageReceiptSignaturesTask> logger
    ) : IManageReceiptSignaturesTask
{
    public async Task<Result<ReceiptSignatureDto[]>> List(string accountingUnitKey, string fiscalYearKey, string number,
        CancellationToken ct)
    {
        number = ReceiptValidation.NormalizeNumber(number);

        // One snapshot for all queries, otherwise a concurrent update looks like an altered receipt
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var receipt = await context.Receipts
            .IncludePositionsAndFiles()
            .FirstOrDefaultAsync(x => x.AccountingUnitKey == accountingUnitKey &&
                                      x.FiscalYearKey == fiscalYearKey &&
                                      x.Number == number, ct);
        if (receipt is null)
            return new NotFoundError(nameof(Receipt), $"{accountingUnitKey}/{fiscalYearKey}/{number}");

        var signatures = await context.ReceiptSignatures
            .Where(x => x.ReceiptId == receipt.Id && x.RevokedAt == null)
            .OrderBy(x => x.SignedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(ct);
        return signatures.Select(x => ToDto(x, receipt)).ToArray();
    }

    public async Task<Result> Sign(SignReceiptCommand command, CancellationToken ct)
    {
        if (ReceiptSignatureSlot.Find(command.DocumentType, command.SignatureType) is null)
            return new InvalidInputError("SignatureType", $"The document '{command.DocumentType}' has no signature '{command.SignatureType}'");

        var number = ReceiptValidation.NormalizeNumber(command.Number);

        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var receiptId = await context.LockReceipt(command.AccountingUnitKey, command.FiscalYearKey, number, ct);
        if (receiptId is null)
            return new NotFoundError(nameof(Receipt), $"{command.AccountingUnitKey}/{command.FiscalYearKey}/{number}");

        var receipt = await context.Receipts
            .IncludePositionsAndFiles()
            .FirstAsync(x => x.Id == receiptId, ct);
        if (receipt.UpdatedAt != command.UpdatedAt)
            return new ReceiptChangedError(command.AccountingUnitKey, command.FiscalYearKey, number);

        // Can't change until the commit, as signing requires the lock
        var activeSignatures = await context.ReceiptSignatures
            .Where(x => x.ReceiptId == receiptId && x.DocumentType == command.DocumentType && x.RevokedAt == null)
            .Select(x => new { x.SignatureType, x.UserId })
            .ToListAsync(ct);
        if (activeSignatures.Any(x => x.UserId == command.UserId))
            return new DocumentAlreadySignedError(command.DocumentType, command.UserId);
        if (activeSignatures.Any(x => x.SignatureType == command.SignatureType))
            return new SignatureSlotTakenError(command.DocumentType, command.SignatureType);

        var files = receipt.Files!.Concat<IStoredFile>(receipt.Positions!.SelectMany(x => x.Files!));
        var verifyResult = await manageReceiptFilesTask.VerifyHashes(command.AccountingUnitKey, command.FiscalYearKey, number, files, ct);
        if (verifyResult.IsError)
            return verifyResult;

        var signResult = receiptSigner.Sign(new ReceiptSignature
        {
            ReceiptId = receipt.Id,
            DocumentType = command.DocumentType,
            SignatureType = command.SignatureType,
            UserId = command.UserId,
            UserName = command.UserName,
            UserRoles = command.UserRoles.Select(x => x.ToString()).ToArray(),
            SignedAt = timeProvider.GetUtcNow(),
            DataHash = ComputeDataHash(receipt),
            HashVersion = ReceiptDataHash.CurrentVersion,
        });
        if (signResult.IsError)
        {
            logger.LogError("Signing receipt {ReceiptNumber} failed: {Error}", number, signResult.Error);
            return signResult;
        }

        context.ReceiptSignatures.Add(signResult.Value);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(CancellationToken.None);

        logger.LogInformation("User {UserId} signed {DocumentType}/{SignatureType} of receipt {ReceiptNumber} in fiscal year " +
                              "{FiscalYearKey} of accounting unit {AccountingUnitKey}",
            command.UserId, command.DocumentType, command.SignatureType, number, command.FiscalYearKey, command.AccountingUnitKey);
        return Result.Ok();
    }

    public async Task<Result> Withdraw(WithdrawReceiptSignatureCommand command, CancellationToken ct)
    {
        var number = ReceiptValidation.NormalizeNumber(command.Number);
        var now = timeProvider.GetUtcNow();

        var revokedRows = await context.ReceiptSignatures
            .Where(x => x.Receipt!.AccountingUnitKey == command.AccountingUnitKey &&
                        x.Receipt.FiscalYearKey == command.FiscalYearKey &&
                        x.Receipt.Number == number &&
                        x.DocumentType == command.DocumentType &&
                        x.SignatureType == command.SignatureType &&
                        x.UserId == command.UserId &&
                        x.RevokedAt == null)
            .ExecuteUpdateAsync(x => x
                .SetProperty(s => s.RevokedAt, now)
                .SetProperty(s => s.RevokedBy, command.UserId), ct);
        if (revokedRows == 0)
            return new NotFoundError(nameof(ReceiptSignature),
                $"{command.AccountingUnitKey}/{command.FiscalYearKey}/{number}/{command.DocumentType}/{command.SignatureType}/{command.UserId}");

        logger.LogInformation("User {UserId} withdrew the signature {DocumentType}/{SignatureType} of receipt {ReceiptNumber} in fiscal year " +
                              "{FiscalYearKey} of accounting unit {AccountingUnitKey}",
            command.UserId, command.DocumentType, command.SignatureType, number, command.FiscalYearKey, command.AccountingUnitKey);
        return Result.Ok();
    }

    public string ComputeDataHash(Receipt receipt) => ReceiptDataHash.Compute(receipt);

    public bool IsValid(ReceiptSignature signature, Receipt receipt)
    {
        var isValid = receiptSigner.Verify(signature) &&
                      ReceiptDataHash.Compute(receipt, signature.HashVersion) == signature.DataHash;
        if (!isValid)
            logger.LogWarning("Signature {SignatureId} of receipt {ReceiptNumber} is invalid", signature.Id, receipt.Number);
        return isValid;
    }

    private ReceiptSignatureDto ToDto(ReceiptSignature signature, Receipt receipt) => new()
    {
        DocumentType = signature.DocumentType,
        SignatureType = signature.SignatureType,
        UserId = signature.UserId,
        UserName = signature.UserName,
        SignedAt = signature.SignedAt,
        IsValid = IsValid(signature, receipt),
    };
}
