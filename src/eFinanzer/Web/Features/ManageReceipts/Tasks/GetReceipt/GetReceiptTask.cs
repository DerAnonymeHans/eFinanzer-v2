using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets;
using eFinanzer.Features.ManageReceipts.Models;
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
            .Include(x => x.Positions)
            .FirstOrDefaultAsync(x => x.AccountingUnitKey == accountingUnitKey &&
                                      x.FiscalYearKey == fiscalYearKey &&
                                      x.Number == number, ct);
        if (receipt is null)
            return new NotFoundError(nameof(Receipt), $"{accountingUnitKey}/{fiscalYearKey}/{number}");

        var potNames = await context.GetBudgetPotNames(accountingUnitKey, fiscalYearKey,
            receipt.BudgetPotKey is { } potKey ? [potKey] : [],
            DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime), ct);

        return new GetReceiptDto
        {
            Number = receipt.Number,
            AccountingUnitKey = receipt.AccountingUnitKey,
            FiscalYearKey = receipt.FiscalYearKey,
            ReceiptAt = receipt.ReceiptAt,
            CreatedAt = receipt.CreatedAt,
            UpdatedAt = receipt.UpdatedAt,
            CreatorId = receipt.CreatorId,
            Description = receipt.Description,
            PaymentType = receipt.PaymentType,
            Type = receipt.Type,
            Receiver = ReceiptReceiverDto.FromEntity(receipt.Receiver),
            BudgetPot = receipt.BudgetPotKey is { } budgetPotKey
                ? new ReceiptBudgetPotDto
                {
                    Key = budgetPotKey,
                    Name = potNames.GetValueOrDefault(budgetPotKey),
                }
                : null,
            Positions = receipt.Positions!
                .OrderBy(x => x.CreatedAt)
                .ThenBy(x => x.Id)
                .Select(ReceiptPositionDto.FromEntity)
                .ToArray(),
        };
    }
}
