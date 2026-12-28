using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageReceipts.Tasks.DeleteReceipt;

public interface IDeleteReceiptTask
{
    Task<Result> Delete(string accountingUnitKey, string fiscalYearKey, string number, CancellationToken ct);
}

public class DeleteReceiptTask(
    EFinanzerDbContext context,
    IManageReceiptFilesTask manageReceiptFilesTask,
    ILogger<DeleteReceiptTask> logger
    ) : IDeleteReceiptTask
{
    public async Task<Result> Delete(string accountingUnitKey, string fiscalYearKey, string number, CancellationToken ct)
    {
        number = ReceiptValidation.NormalizeNumber(number);

        await using var transaction = await context.Database.BeginTransactionAsync(ct);

        // Positions and file entries are deleted by cascade
        var deletedRows = await context.Receipts
            .Where(x => x.AccountingUnitKey == accountingUnitKey && x.FiscalYearKey == fiscalYearKey && x.Number == number)
            .ExecuteDeleteAsync(ct);

        if (deletedRows == 0)
            return new NotFoundError(nameof(Receipt), $"{accountingUnitKey}/{fiscalYearKey}/{number}");

        // Before the commit, so the number can't be reused while the old files still exist
        var deleteFilesResult = manageReceiptFilesTask.DeleteReceiptFolder(accountingUnitKey, fiscalYearKey, number);
        if (deleteFilesResult.IsError)
            return deleteFilesResult;

        await transaction.CommitAsync(CancellationToken.None);

        logger.LogInformation("Deleted receipt {ReceiptNumber} in fiscal year {FiscalYearKey} of accounting unit {AccountingUnitKey}",
            number, fiscalYearKey, accountingUnitKey);
        return Result.Ok();
    }
}
