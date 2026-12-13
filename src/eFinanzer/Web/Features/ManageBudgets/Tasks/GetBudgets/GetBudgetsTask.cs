using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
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

        var page = await budgets
            .OrderByDescending(x => x.FiscalYear!.StartDate)
            .ThenBy(x => x.ValidFrom == null)
            .ThenByDescending(x => x.ValidFrom)
            .ThenByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Key)
            .ToPage(pagination, ct);

        return page.Select(x => new GetBudgetListDto
            {
                Key = x.Key,
                AccountingUnitKey = x.AccountingUnitKey,
                FiscalYearKey = x.FiscalYearKey,
                Title = x.Title,
                Description = x.Description,
                CreatorId = x.CreatorId,
                CreatedAt = x.CreatedAt,
                SetApprovedBy = x.SetApprovedBy,
                ApprovedAt = x.ApprovedAt,
                ValidFrom = x.ValidFrom,
                ExpectedAmount = x.ExpectedAmount,
            });
    }
}
