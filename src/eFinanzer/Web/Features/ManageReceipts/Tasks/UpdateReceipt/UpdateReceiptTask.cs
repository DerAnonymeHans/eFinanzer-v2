using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Models;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;
using eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt;

public interface IUpdateReceiptTask
{
    Task<Result> Update(UpdateReceiptCommand command, CancellationToken ct);
}

public class UpdateReceiptTask(
    EFinanzerDbContext context,
    IManageReceiptFilesTask manageReceiptFilesTask,
    IManageReceiptSignaturesTask manageReceiptSignaturesTask,
    TimeProvider timeProvider,
    ILogger<UpdateReceiptTask> logger
    ) : IUpdateReceiptTask
{
    public async Task<Result> Update(UpdateReceiptCommand command, CancellationToken ct)
    {
        Result[] validations =
        [
            ReceiptValidation.ValidatePurpose(command.Purpose),
            ReceiptValidation.ValidateComment(command.Comment),
            ReceiptValidation.ValidateApprovalComment(command.ApprovalComment),
            ReceiptValidation.ValidatePaymentType(command.PaymentType),
            ReceiptValidation.ValidateType(command.Type),
            ReceiptValidation.ValidateBudgetPot(command.Type, command.BudgetPotKey),
            ReceiptValidation.ValidateCorrespondent(command.Correspondent),
            ReceiptValidation.ValidatePositionCount(command.Positions?.Length),
            .. command.Positions?.Select((x, i) => ReceiptValidation.ValidatePosition(i, x.Description, x.Comment,
                x.Amount, x.DepositAmount, x.State)) ?? [],
            ValidatePositionIds(command.Positions),
            ReceiptFileValidation.Validate(command.Files, command.Positions?.Select(x => x.Files) ?? [], command.Uploads),
        ];
        var failedValidation = validations.FirstOrDefault(x => x.IsError);
        if (failedValidation is not null)
            return failedValidation;

        var number = ReceiptValidation.NormalizeNumber(command.Number);
        var uploadHashes = await manageReceiptFilesTask.ComputeHashes(command.Uploads, ct);

        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await context.LockReceipt(command.AccountingUnitKey, command.FiscalYearKey, number, ct);

        var receipt = await context.Receipts
            .AsTracking()
            .IncludePositionsAndFiles()
            .FirstOrDefaultAsync(x => x.AccountingUnitKey == command.AccountingUnitKey &&
                                      x.FiscalYearKey == command.FiscalYearKey &&
                                      x.Number == number, ct);
        if (receipt is null)
            return new NotFoundError(nameof(Receipt), $"{command.AccountingUnitKey}/{command.FiscalYearKey}/{number}");

        if (receipt.UpdatedAt != command.UpdatedAt)
            return new ReceiptChangedError(command.AccountingUnitKey, command.FiscalYearKey, number);

        var today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        var budgetPotKey = ReceiptValidation.ResolveBudgetPotKey(command.Type, command.BudgetPotKey);
        var referenceValidation = await context.ValidateReferences(command.AccountingUnitKey, command.FiscalYearKey,
            command.ReceiptAt, budgetPotKey, receipt.BudgetPotKey, today, ct);
        if (referenceValidation.IsError)
            return referenceValidation;

        // Not null, checked by the validation
        var positions = command.Positions!;
        var existingPositions = receipt.Positions!.ToDictionary(x => x.Id);
        var unknownPositionId = positions
            .Select(x => x.Id)
            .FirstOrDefault(id => id is not null && !existingPositions.ContainsKey(id.Value));
        if (unknownPositionId is not null)
            return new NotFoundError(nameof(ReceiptPosition), unknownPositionId.Value.ToString());

        var now = timeProvider.GetUtcNow();
        var previousDataHash = manageReceiptSignaturesTask.ComputeDataHash(receipt);

        receipt.ReceiptAt = command.ReceiptAt;
        receipt.BookedAt = command.BookedAt;
        receipt.Purpose = command.Purpose.Trim();
        receipt.Comment = command.Comment;
        receipt.ApprovalComment = command.ApprovalComment;
        receipt.PaymentType = command.PaymentType;
        receipt.Type = command.Type;
        receipt.Correspondent = command.Correspondent?.ToEntity();
        receipt.BudgetPotKey = budgetPotKey;
        context.Entry(receipt).Property(x => x.UpdatedAt).CurrentValue = now;

        var keptPositionIds = positions.Where(x => x.Id is not null).Select(x => x.Id!.Value).ToHashSet();
        var removedPositions = existingPositions.Values.Where(x => !keptPositionIds.Contains(x.Id)).ToList();
        var previousFileNames = receipt.Files!.Select(x => x.FileName)
            .Concat(receipt.Positions!.SelectMany(x => x.Files!).Select(x => x.FileName))
            .ToList();
        var positionFiles = new List<(ReceiptPosition Position, ReceiptFileInput[] Files)>();

        foreach (var input in positions)
        {
            if (input.Id is null)
            {
                var newPosition = new ReceiptPosition
                {
                    ReceiptId = receipt.Id,
                    CreatedAt = now,
                    UpdatedAt = now,
                    Description = input.Description.Trim(),
                    Comment = input.Comment,
                    Amount = input.Amount,
                    DepositAmount = input.DepositAmount,
                    State = input.State,
                    Files = [],
                };
                receipt.Positions!.Add(newPosition);
                positionFiles.Add((newPosition, input.Files));
                continue;
            }

            var position = existingPositions[input.Id.Value];
            position.Description = input.Description.Trim();
            position.Comment = input.Comment;
            position.Amount = input.Amount;
            position.DepositAmount = input.DepositAmount;
            position.State = input.State;
            positionFiles.Add((position, input.Files));

            // Only positions that actually changed get a new timestamp
            var positionEntry = context.Entry(position);
            if (positionEntry.State == EntityState.Modified)
                positionEntry.Property(x => x.UpdatedAt).CurrentValue = now;
        }

        var newFilesResult = UpdateFiles(receipt, command, uploadHashes, positionFiles, previousFileNames, now);
        if (newFilesResult.IsError)
            return newFilesResult.Error;

        context.ReceiptPositions.RemoveRange(removedPositions);
        await context.SaveChangesAsync(ct);
        var revokedSignatures = await RevokeSignaturesIfChanged(receipt.Id, previousDataHash, command.UserId, now, ct);

        var storeResult = await manageReceiptFilesTask.Store(command.AccountingUnitKey, command.FiscalYearKey, number,
            newFilesResult.Value, ct);
        if (storeResult.IsError)
            return storeResult;

        await transaction.CommitAsync(CancellationToken.None);
        await transaction.DisposeAsync();

        await DeleteUnusedFiles(receipt, previousFileNames);

        logger.LogInformation("Updated receipt {ReceiptNumber} in fiscal year {FiscalYearKey} of accounting unit {AccountingUnitKey}",
            number, command.FiscalYearKey, command.AccountingUnitKey);
        if (revokedSignatures > 0)
            logger.LogInformation("The update by {UserId} revoked {SignatureCount} signatures of receipt {ReceiptNumber} in fiscal " +
                                  "year {FiscalYearKey} of accounting unit {AccountingUnitKey}",
                command.UserId, revokedSignatures, number, command.FiscalYearKey, command.AccountingUnitKey);
        return Result.Ok();
    }

    /// <summary>
    /// Revokes the active signatures of all documents if the signed data changed. Returns their number.
    /// </summary>
    private async Task<int> RevokeSignaturesIfChanged(int receiptId, string previousDataHash, string userId,
        DateTimeOffset now, CancellationToken ct)
    {
        // Loaded again, so the hash is calculated from the same data as when verifying signatures
        var saved = await context.Receipts
            .AsNoTracking()
            .IncludePositionsAndFiles()
            .FirstAsync(x => x.Id == receiptId, ct);
        if (manageReceiptSignaturesTask.ComputeDataHash(saved) == previousDataHash)
            return 0;

        return await context.ReceiptSignatures
            .Where(x => x.ReceiptId == receiptId && x.RevokedAt == null)
            .ExecuteUpdateAsync(x => x
                .SetProperty(s => s.RevokedAt, now)
                .SetProperty(s => s.RevokedBy, userId), ct);
    }

    /// <summary>
    /// Updates the file entries of the receipt and its positions. Returns the files to store by their names.
    /// </summary>
    private static Result<Dictionary<string, IFormFile>> UpdateFiles(Receipt receipt, UpdateReceiptCommand command,
        Dictionary<IFormFile, string> uploadHashes, List<(ReceiptPosition Position, ReceiptFileInput[] Files)> positionFiles,
        List<string> previousFileNames, DateTimeOffset now)
    {
        var newFiles = new Dictionary<string, IFormFile>();
        var usedNames = previousFileNames.ToList();

        var receiptResult = UpdateList(receipt.Files!, command.Files, (fileName, upload) => new ReceiptFile
        {
            ReceiptId = receipt.Id,
            FileName = fileName,
            SizeInBytes = upload.Length,
            Sha256 = uploadHashes[upload],
            CreatedAt = now,
            CreatorId = command.UserId,
        });
        if (receiptResult.IsError)
            return receiptResult.Error;

        foreach (var (position, files) in positionFiles)
        {
            var positionResult = UpdateList(position.Files!, files, (fileName, upload) => new ReceiptPositionFile
            {
                ReceiptPositionId = position.Id,
                FileName = fileName,
                SizeInBytes = upload.Length,
                Sha256 = uploadHashes[upload],
                CreatedAt = now,
                CreatorId = command.UserId,
            });
            if (positionResult.IsError)
                return positionResult.Error;
        }

        return newFiles;

        Result UpdateList<TFile>(List<TFile> files, ReceiptFileInput[] inputs, Func<string, IFormFile, TFile> create)
            where TFile : IStoredFile
        {
            var existingFiles = files.ToDictionary(x => x.Id);
            var keptIds = inputs.Where(x => x.Id is not null).Select(x => x.Id!.Value).ToHashSet();
            foreach (var id in keptIds)
            {
                if (!existingFiles.ContainsKey(id))
                    return new NotFoundError(typeof(TFile).Name, id.ToString());
            }

            files.RemoveAll(x => !keptIds.Contains(x.Id));

            foreach (var input in inputs.Where(x => x.Content is not null))
            {
                var upload = command.Uploads.GetFile(input.Content!)!;
                var fileName = ReceiptFileNaming.GetStorageName(upload.FileName, usedNames);
                usedNames.Add(fileName);
                newFiles.Add(fileName, upload);

                if (input.Id is null)
                {
                    files.Add(create(fileName, upload));
                    continue;
                }

                // Under a new name, so the previous content is kept if saving fails
                var file = existingFiles[input.Id.Value];
                file.FileName = fileName;
                file.SizeInBytes = upload.Length;
                file.Sha256 = uploadHashes[upload];
                file.CreatedAt = now;
                file.CreatorId = command.UserId;
            }

            return Result.Ok();
        }
    }

    /// <summary>
    /// Deletes previous files without an entry. Failures are only logged, as the receipt is saved already.
    /// </summary>
    private async Task DeleteUnusedFiles(Receipt receipt, List<string> previousFileNames)
    {
        if (previousFileNames.Count == 0)
            return;

        try
        {
            // Another request may have reused the names since the commit
            await using var transaction = await context.Database.BeginTransactionAsync(CancellationToken.None);
            var receiptId = await context.LockReceipt(receipt.AccountingUnitKey, receipt.FiscalYearKey, receipt.Number,
                CancellationToken.None);
            if (receiptId != receipt.Id)
                return;

            var usedNames = await context.ReceiptFiles
                .Where(x => x.ReceiptId == receiptId)
                .Select(x => x.FileName)
                .Concat(context.ReceiptPositionFiles
                    .Where(x => x.ReceiptPosition!.ReceiptId == receiptId)
                    .Select(x => x.FileName))
                .ToListAsync(CancellationToken.None);
            manageReceiptFilesTask.Delete(receipt.AccountingUnitKey, receipt.FiscalYearKey, receipt.Number,
                previousFileNames.Except(usedNames, StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Deleting unused files of receipt {ReceiptNumber} in fiscal year {FiscalYearKey} " +
                                       "of accounting unit {AccountingUnitKey} failed",
                receipt.Number, receipt.FiscalYearKey, receipt.AccountingUnitKey);
        }
    }

    private static Result ValidatePositionIds(UpdateReceiptPosition[]? positions)
    {
        var duplicateId = positions?
            .Where(x => x.Id is not null)
            .GroupBy(x => x.Id)
            .FirstOrDefault(x => x.Count() > 1);
        if (duplicateId is not null)
            return new InvalidInputError("Positions", $"Position {duplicateId.Key} is listed more than once");

        return Result.Ok();
    }
}
