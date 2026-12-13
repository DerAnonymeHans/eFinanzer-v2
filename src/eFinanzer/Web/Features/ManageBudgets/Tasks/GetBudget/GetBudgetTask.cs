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
        var budget = await context.Budgets
            .Where(x => x.AccountingUnitKey == accountingUnitKey &&
                        x.FiscalYearKey == fiscalYearKey &&
                        x.ValidFrom != null &&
                        x.ValidFrom <= today)
            .OrderByDescending(x => x.ValidFrom)
            .ThenByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Key)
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
            .Select(x => new GetBudgetDto.GroupDto
            {
                Key = x.Key,
                Name = x.Name,
                Description = x.Description,
                Pots = context.BudgetPotVersions
                    .Where(p => p.BudgetGroupId == x.Id)
                    .OrderBy(p => p.Id)
                    .Select(p => new GetBudgetDto.PotDto
                    {
                        Key = p.BudgetPotKey,
                        Name = p.Name,
                        Description = p.Description,
                        ExpenditureAmount = p.ExpenditureAmount,
                        IsDefault = p.IsDefault,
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
                        CompletedBalance = context.ReceiptPositions
                            .Where(r => r.Receipt!.AccountingUnitKey == p.AccountingUnitKey &&
                                        r.Receipt.FiscalYearKey == p.FiscalYearKey &&
                                        r.Receipt.BudgetPotKey == p.BudgetPotKey &&
                                        r.State == ReceiptPositionState.Completed)
                            .Sum(r => r.Amount),
                    })
                    .ToArray(),
            })
            .ToArrayAsync(ct);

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
            ValidFrom = budget.ValidFrom,
            ExpectedAmount = budget.ExpectedAmount,
            Groups = groups,
        };
    }
}
