using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Pagination;
using eFinanzer.Common.Pagination.Errors;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.GetBudgets.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageBudgets.Tasks.GetBudgets;

public interface IGetBudgetsTask
{
    /// <summary>
    /// Budgets of the accounting unit matching the filter. Latest fiscal year first, within a fiscal year latest
    /// <see cref="Budget.ValidFrom"/> first and budgets without one last.
    /// </summary>
    Task<Result<Page<GetBudgetListDto>>> GetAll(string accountingUnitKey, GetBudgetsFilter filter,
        OffsetPagination pagination, CancellationToken ct);
}

public class GetBudgetsTask(
    EFinanzerDbContext context
    ) : IGetBudgetsTask
{
    internal const int MaxPageSize = 100;

    public async Task<Result<Page<GetBudgetListDto>>> GetAll(string accountingUnitKey, GetBudgetsFilter filter,
        OffsetPagination pagination, CancellationToken ct)
    {
        if (!pagination.IsValid(MaxPageSize))
            return new InvalidOffsetPaginationError(pagination, MaxPageSize);

        var budgets = context.Budgets.Where(x => x.AccountingUnitKey == accountingUnitKey);

        if (filter.FiscalYearKey is { } fiscalYearKey)
        {
            // Distinguishes an unknown fiscal year from one without matching budgets
            var fiscalYearExists = await context.FiscalYears
                .AnyAsync(x => x.AccountingUnitKey == accountingUnitKey && x.Key == fiscalYearKey, ct);
            if (!fiscalYearExists)
                return new NotFoundError(nameof(FiscalYear), $"{accountingUnitKey}/{fiscalYearKey}");

            budgets = budgets.Where(x => x.FiscalYearKey == fiscalYearKey);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = SearchPattern.Contains(filter.Search);
            budgets = budgets.Where(x => EF.Functions.ILike(x.Key, pattern, SearchPattern.EscapeCharacter) ||
                                         EF.Functions.ILike(x.Title!, pattern, SearchPattern.EscapeCharacter));
        }

        // Projected before ordering, so the totals are loaded with the page
        var page = await budgets
            .Select(x => new
            {
                Budget = x,
                FiscalYearStartDate = x.FiscalYear!.StartDate,
                TotalIncome = context.BudgetPotVersions
                    .Where(p => p.BudgetGroup!.BudgetId == x.Id && p.BudgetGroup.Type == BudgetPotType.Income)
                    .Sum(p => p.Amount),
                TotalExpenditure = context.BudgetPotVersions
                    .Where(p => p.BudgetGroup!.BudgetId == x.Id && p.BudgetGroup.Type == BudgetPotType.Expenditure)
                    .Sum(p => p.Amount),
            })
            .OrderByDescending(x => x.FiscalYearStartDate)
            .ThenBy(x => x.Budget.ValidFrom == null)
            .ThenByDescending(x => x.Budget.ValidFrom)
            .ThenByDescending(x => x.Budget.CreatedAt)
            .ThenBy(x => x.Budget.Key)
            .ToPage(pagination, ct);

        return page.Select(x => new GetBudgetListDto
            {
                Key = x.Budget.Key,
                AccountingUnitKey = x.Budget.AccountingUnitKey,
                FiscalYearKey = x.Budget.FiscalYearKey,
                Title = x.Budget.Title,
                Description = x.Budget.Description,
                CreatorId = x.Budget.CreatorId,
                CreatedAt = x.Budget.CreatedAt,
                SetApprovedBy = x.Budget.SetApprovedBy,
                ApprovedAt = x.Budget.ApprovedAt,
                ValidFrom = x.Budget.ValidFrom,
                TotalIncome = x.TotalIncome,
                TotalExpenditure = x.TotalExpenditure,
            });
    }
}
