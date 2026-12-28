using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipt.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageReceipts.Tasks.GetReceipt;

public interface IGetReceiptTask
{
    Task<Result<GetReceiptDto>> Get(string accountingUnitKey, string fiscalYearKey, string number, CancellationToken ct);
}

public class GetReceiptTask(
    EFinanzerDbContext context,
    TimeProvider timeProvider
    ) : IGetReceiptTask
{
    public async Task<Result<GetReceiptDto>> Get(string accountingUnitKey, string fiscalYearKey, string number, CancellationToken ct)
    {
        number = ReceiptValidation.NormalizeNumber(number);
        var receipt = await context.Receipts
            .Include(x => x.Files)
            .Include(x => x.Positions!)
            .ThenInclude(x => x.Files)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.AccountingUnitKey == accountingUnitKey &&
                                      x.FiscalYearKey == fiscalYearKey &&
                                      x.Number == number, ct);
        if (receipt is null)
            return new NotFoundError(nameof(Receipt), $"{accountingUnitKey}/{fiscalYearKey}/{number}");

        var pot = (await context.GetBudgetPotDetails(accountingUnitKey, fiscalYearKey,
            [receipt.BudgetPotKey],
            DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime), ct)).GetValueOrDefault(receipt.BudgetPotKey);

        // Pots no budget contains have no approval requirement
        return GetReceiptDto.FromEntity(receipt, pot?.Name, pot?.DoReceiptsRequireApproval ?? false);
    }
}
