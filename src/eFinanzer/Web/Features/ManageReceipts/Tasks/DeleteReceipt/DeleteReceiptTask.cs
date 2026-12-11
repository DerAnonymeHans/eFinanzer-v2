using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Results.Errors;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageReceipts.Tasks.DeleteReceipt;

public interface IDeleteReceiptTask
{
    Task<Result> Delete(string accountingUnitKey, string fiscalYearKey, string number, CancellationToken ct);
}

public class DeleteReceiptTask(
    EFinanzerDbContext context,
    ILogger<DeleteReceiptTask> logger
    ) : IDeleteReceiptTask
{
    public async Task<Result> Delete(string accountingUnitKey, string fiscalYearKey, string number, CancellationToken ct)
    {
        number = ReceiptValidation.NormalizeNumber(number);

        // The positions are deleted by the database, their foreign key cascades
        var deletedRows = await context.Receipts
            .Where(x => x.AccountingUnitKey == accountingUnitKey && x.FiscalYearKey == fiscalYearKey && x.Number == number)
            .ExecuteDeleteAsync(ct);

        if (deletedRows == 0)
            return new NotFoundError(nameof(Receipt), $"{accountingUnitKey}/{fiscalYearKey}/{number}");

        logger.LogInformation("Deleted receipt {ReceiptNumber} in fiscal year {FiscalYearKey} of accounting unit {AccountingUnitKey}",
            number, fiscalYearKey, accountingUnitKey);
        return Result.Ok();
    }
}
