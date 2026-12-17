using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.GetBudget.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageBudgets.Tasks.GetBudget;

public interface IGetBudgetTask
{
    Task<Result<GetBudgetDto>> Get(string accountingUnitKey, string fiscalYearKey, string key, CancellationToken ct);

    /// <summary>
    /// The budget of the fiscal year with the latest <see cref="Budget.ValidFrom"/> that is not in the future
    /// </summary>
    Task<Result<GetBudgetDto>> GetCurrent(string accountingUnitKey, string fiscalYearKey, CancellationToken ct);
}

public class GetBudgetTask(
    EFinanzerDbContext context,
    TimeProvider timeProvider
    ) : IGetBudgetTask
{
    public async Task<Result<GetBudgetDto>> Get(string accountingUnitKey, string fiscalYearKey, string key, CancellationToken ct)
    {
        var budget = await context.Budgets
            .FirstOrDefaultAsync(x => x.AccountingUnitKey == accountingUnitKey &&
                                      x.FiscalYearKey == fiscalYearKey &&
                                      x.Key == key, ct);
        if (budget is null)
            return new NotFoundError(nameof(Budget), $"{accountingUnitKey}/{fiscalYearKey}/{key}");

        return await ToDto(budget, ct);
    }

    public async Task<Result<GetBudgetDto>> GetCurrent(string accountingUnitKey, string fiscalYearKey, CancellationToken ct)
    {
        // Distinguishes an unknown fiscal year from one without a current budget
        var fiscalYearExists = await context.FiscalYears
            .AnyAsync(x => x.AccountingUnitKey == accountingUnitKey && x.Key == fiscalYearKey, ct);
        if (!fiscalYearExists)
            return new NotFoundError(nameof(FiscalYear), $"{accountingUnitKey}/{fiscalYearKey}");

        var today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        var budget = await context.GetCurrentBudgets(accountingUnitKey, fiscalYearKey, today)
            .FirstOrDefaultAsync(ct);
        if (budget is null)
            return new NotFoundError(nameof(Budget), $"{accountingUnitKey}/{fiscalYearKey}/current");

        return await ToDto(budget, ct);
    }

    private async Task<GetBudgetDto> ToDto(Budget budget, CancellationToken ct)
    {
        var groups = await context.BudgetGroups
            .Where(x => x.BudgetId == budget.Id)
            .OrderBy(x => x.Id)
            .Select(x => new
            {
                x.Type,
                x.Key,
                x.Name,
                x.Description,
                Pots = context.BudgetPotVersions
                    .Where(p => p.BudgetGroupId == x.Id)
                    .OrderBy(p => p.Id)
                    .Select(p => new
                    {
                        Key = p.BudgetPotKey,
                        p.Name,
                        p.Description,
                        p.Amount,
                        p.DoReceiptsRequireApproval,
                        CappedByKey = p.CappedByBudgetPotKey,
                        PlannedBalance = context.ReceiptPositions
                            .Where(r => r.Receipt!.AccountingUnitKey == p.AccountingUnitKey &&
                                        r.Receipt.FiscalYearKey == p.FiscalYearKey &&
                                        r.Receipt.BudgetPotKey == p.BudgetPotKey)
                            .Sum(r => r.Amount),
                        PayableBalance = context.ReceiptPositions
                            .Where(r => r.Receipt!.AccountingUnitKey == p.AccountingUnitKey &&
                                        r.Receipt.FiscalYearKey == p.FiscalYearKey &&
                                        r.Receipt.BudgetPotKey == p.BudgetPotKey &&
                                        r.State != ReceiptPositionState.Planned)
                            .Sum(r => r.Amount),
                        BookedBalance = context.ReceiptPositions
                            .Where(r => r.Receipt!.AccountingUnitKey == p.AccountingUnitKey &&
                                        r.Receipt.FiscalYearKey == p.FiscalYearKey &&
                                        r.Receipt.BudgetPotKey == p.BudgetPotKey &&
                                        r.State == ReceiptPositionState.Booked)
                            .Sum(r => r.Amount),
                    })
                    .ToArray(),
            })
            .ToListAsync(ct);

        // Capping only exists between expenditure pots
        var expenditurePots = groups
            .Where(x => x.Type == BudgetPotType.Expenditure)
            .SelectMany(x => x.Pots)
            .ToList();
        var planned = CappedBalanceCalculator.Calculate(expenditurePots
            .Select(p => new CappedBalanceCalculator.Pot(p.Key, p.CappedByKey, p.Amount, p.PlannedBalance)).ToList());
        var payable = CappedBalanceCalculator.Calculate(expenditurePots
            .Select(p => new CappedBalanceCalculator.Pot(p.Key, p.CappedByKey, p.Amount, p.PayableBalance)).ToList());
        var booked = CappedBalanceCalculator.Calculate(expenditurePots
            .Select(p => new CappedBalanceCalculator.Pot(p.Key, p.CappedByKey, p.Amount, p.BookedBalance)).ToList());

        var groupDtos = groups
            .Select(x => new
            {
                x.Type,
                Group = new GetBudgetDto.GroupDto
                {
                    Key = x.Key,
                    Name = x.Name,
                    Description = x.Description,
                    Pots = x.Pots
                        .Select(p => new GetBudgetDto.PotDto
                        {
                            Key = p.Key,
                            Name = p.Name,
                            Description = p.Description,
                            Amount = p.Amount,
                            DoReceiptsRequireApproval = p.DoReceiptsRequireApproval,
                            CappedByKey = p.CappedByKey,
                            PlannedBalanceWithoutCapping = p.PlannedBalance,
                            PayableBalanceWithoutCapping = p.PayableBalance,
                            BookedBalanceWithoutCapping = p.BookedBalance,
                            // Income pots are not part of the calculation
                            PlannedBalanceWithCapping = planned.GetValueOrDefault(p.Key, p.PlannedBalance),
                            PayableBalanceWithCapping = payable.GetValueOrDefault(p.Key, p.PayableBalance),
                            BookedBalanceWithCapping = booked.GetValueOrDefault(p.Key, p.BookedBalance),
                        })
                        .ToArray(),
                },
            })
            .ToList();

        return new GetBudgetDto
        {
            Key = budget.Key,
            AccountingUnitKey = budget.AccountingUnitKey,
            FiscalYearKey = budget.FiscalYearKey,
            Title = budget.Title,
            Description = budget.Description,
            CreatorId = budget.CreatorId,
            CreatedAt = budget.CreatedAt,
            SetApprovedBy = budget.SetApprovedBy,
            ApprovedAt = budget.ApprovedAt,
            ApprovalComment = budget.ApprovalComment,
            ValidFrom = budget.ValidFrom,
            IncomeGroups = groupDtos.Where(x => x.Type == BudgetPotType.Income).Select(x => x.Group).ToArray(),
            ExpenditureGroups = groupDtos.Where(x => x.Type == BudgetPotType.Expenditure).Select(x => x.Group).ToArray(),
        };
    }
}
