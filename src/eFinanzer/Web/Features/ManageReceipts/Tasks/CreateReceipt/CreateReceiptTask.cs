using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Features.ManageReceipts.Models;
using eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt.Models;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt;

public interface ICreateReceiptTask
{
    Task<Result<CreatedReceiptDto>> Create(CreateReceiptCommand command, CancellationToken ct);
}

public class CreateReceiptTask(
    EFinanzerDbContext context,
    IManageReceiptFilesTask manageReceiptFilesTask,
    TimeProvider timeProvider,
    ILogger<CreateReceiptTask> logger
    ) : ICreateReceiptTask
{
    /// <summary>
    /// Random numbers tried before giving up. A fiscal year has far fewer receipts than the 6760 possible numbers, so a
    /// free one is almost always found at the first try.
    /// </summary>
    internal const int MaxNumberAttempts = 100;

    /// <summary>
    /// A concurrently created receipt can take the chosen number, in which case another one is chosen
    /// </summary>
    internal const int MaxSaveAttempts = 3;

    public async Task<Result<CreatedReceiptDto>> Create(CreateReceiptCommand command, CancellationToken ct)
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
            ReceiptFileValidation.Validate(command.Files, command.Positions?.Select(x => x.Files) ?? [], command.Uploads,
                allowExisting: false),
        ];
        var failedValidation = validations.FirstOrDefault(x => x.IsError);
        if (failedValidation is not null)
            return failedValidation.Error!;

        var today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        var budgetPotKey = ReceiptValidation.ResolveBudgetPotKey(command.Type, command.BudgetPotKey);
        var referenceValidation = await context.ValidateReferences(command.AccountingUnitKey, command.FiscalYearKey,
            command.ReceiptAt, budgetPotKey, existingBudgetPotKey: null, today, ct);
        if (referenceValidation.IsError)
            return referenceValidation.Error;

        var uploadHashes = await manageReceiptFilesTask.ComputeHashes(command.Uploads, ct);

        for (var saveAttempt = 1; ; saveAttempt++)
        {
            var number = await FindFreeNumber(command.AccountingUnitKey, command.FiscalYearKey, ct);
            if (number is null)
                return new ReceiptNumbersExhaustedError(command.AccountingUnitKey, command.FiscalYearKey);

            var receipt = CreateReceipt(command, number, budgetPotKey);
            var newFiles = AddFiles(receipt, command, uploadHashes);

            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            context.Receipts.Add(receipt);
            try
            {
                await context.SaveChangesAsync(ct);
            }
            // very unlikely case
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } && saveAttempt < MaxSaveAttempts)
            {
                logger.LogWarning("Receipt number {ReceiptNumber} of fiscal year {FiscalYearKey} of accounting unit " +
                                  "{AccountingUnitKey} was taken concurrently, retrying with another one",
                    number, command.FiscalYearKey, command.AccountingUnitKey);
                context.ChangeTracker.Clear();
                continue;
            }

            var storeResult = await manageReceiptFilesTask.Store(command.AccountingUnitKey, command.FiscalYearKey, number,
                newFiles, ct);
            if (storeResult.IsError)
                return storeResult.Error;

            await transaction.CommitAsync(CancellationToken.None);

            logger.LogInformation("Created receipt {ReceiptNumber} in fiscal year {FiscalYearKey} of accounting unit {AccountingUnitKey}",
                number, command.FiscalYearKey, command.AccountingUnitKey);
            return new CreatedReceiptDto { Number = number };
        }
    }

    /// <summary>
    /// Random number not used in the fiscal year yet, null if none was found within <see cref="MaxNumberAttempts"/>
    /// </summary>
    private async Task<string?> FindFreeNumber(string accountingUnitKey, string fiscalYearKey, CancellationToken ct)
    {
        var usedNumbers = await context.Receipts
            .Where(x => x.AccountingUnitKey == accountingUnitKey && x.FiscalYearKey == fiscalYearKey)
            .Select(x => x.Number)
            .ToHashSetAsync(ct);

        for (var i = 0; i < MaxNumberAttempts; i++)
        {
            var number = GenerateNumber();
            if (!usedNumbers.Contains(number))
                return number;
        }

        return null;
    }

    /// <summary>
    /// Letter, digit, letter, e.g. <c>K7Q</c>
    /// </summary>
    public static string GenerateNumber()
        => $"{RandomLetter()}{Random.Shared.Next(10)}{RandomLetter()}";

    private static char RandomLetter() => (char)('A' + Random.Shared.Next(26));

    private Receipt CreateReceipt(CreateReceiptCommand command, string number, string budgetPotKey)
    {
        var now = timeProvider.GetUtcNow();
        return new Receipt
        {
            Number = number,
            AccountingUnitKey = command.AccountingUnitKey,
            FiscalYearKey = command.FiscalYearKey,
            CreatorId = command.CreatorId,
            CreatedAt = now,
            UpdatedAt = now,
            ReceiptAt = command.ReceiptAt,
            BookedAt = command.BookedAt,
            Purpose = command.Purpose.Trim(),
            Comment = command.Comment,
            ApprovalComment = command.ApprovalComment,
            PaymentType = command.PaymentType,
            Type = command.Type,
            Correspondent = command.Correspondent?.ToEntity(),
            BudgetPotKey = budgetPotKey,
            Files = [],
            Positions = command.Positions
                .Select(x => new ReceiptPosition
                {
                    // Set by EF from the receipt it is added with
                    ReceiptId = 0,
                    CreatedAt = now,
                    UpdatedAt = now,
                    Description = x.Description.Trim(),
                    Comment = x.Comment,
                    Amount = x.Amount,
                    DepositAmount = x.DepositAmount,
                    State = x.State,
                    Files = [],
                })
                .ToList(),
        };
    }

    /// <summary>
    /// Adds the file entries to the receipt and its positions. Returns the files to store by their names.
    /// </summary>
    private static Dictionary<string, IFormFile> AddFiles(Receipt receipt, CreateReceiptCommand command,
        Dictionary<IFormFile, string> uploadHashes)
    {
        var newFiles = new Dictionary<string, IFormFile>();

        foreach (var upload in GetUploads(command.Files))
        {
            var fileName = ReceiptFileNaming.GetStorageName(upload.FileName, newFiles.Keys);
            newFiles.Add(fileName, upload);
            receipt.Files!.Add(new ReceiptFile
            {
                ReceiptId = 0,
                FileName = fileName,
                SizeInBytes = upload.Length,
                Sha256 = uploadHashes[upload],
                CreatedAt = receipt.CreatedAt,
                CreatorId = command.CreatorId,
            });
        }

        foreach (var (position, input) in receipt.Positions!.Zip(command.Positions))
        {
            foreach (var upload in GetUploads(input.Files))
            {
                var fileName = ReceiptFileNaming.GetStorageName(upload.FileName, newFiles.Keys);
                newFiles.Add(fileName, upload);
                position.Files!.Add(new ReceiptPositionFile
                {
                    ReceiptPositionId = 0,
                    FileName = fileName,
                    SizeInBytes = upload.Length,
                    Sha256 = uploadHashes[upload],
                    CreatedAt = receipt.CreatedAt,
                    CreatorId = command.CreatorId,
                });
            }
        }

        return newFiles;

        IEnumerable<IFormFile> GetUploads(ReceiptFileInput[] files) => files.Select(x => command.Uploads.GetFile(x.Content!)!);
    }
}
