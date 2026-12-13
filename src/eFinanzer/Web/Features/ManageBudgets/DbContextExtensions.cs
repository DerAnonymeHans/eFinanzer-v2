using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Features.ManageBudgets.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageBudgets;

public static class DbContextExtensions
{
    /// <summary>
    /// Budgets of the fiscal year that may be current, the current one first. A budget may be current if it is
    /// approved and has started, or starts with its fiscal year, so fiscal years that have not started yet have a
    /// current budget too.
    /// </summary>
    public static IOrderedQueryable<Budget> GetCurrentBudgets(this EFinanzerDbContext context,
        string accountingUnitKey, string fiscalYearKey, DateOnly today)
        => context.Budgets
            .Where(x => x.AccountingUnitKey == accountingUnitKey &&
                        x.FiscalYearKey == fiscalYearKey &&
                        x.ApprovedAt != null &&
                        x.ValidFrom != null &&
                        (x.ValidFrom <= today || x.ValidFrom == x.FiscalYear!.StartDate))
            .OrderByDescending(x => x.ValidFrom)
            .ThenByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Key);

    /// <summary>
    /// Adds the pots of the fiscal year that do not exist yet. Existing pots are continued by the budget.
    /// </summary>
    public static async Task AddMissingPots(this EFinanzerDbContext context, string accountingUnitKey,
        string fiscalYearKey, BudgetGroupInput[] groups, CancellationToken ct)
    {
        var potKeys = groups.SelectMany(x => x.Pots).Select(x => x.Key).ToList();
        var existingPotKeys = await context.BudgetPots
            .Where(x => x.AccountingUnitKey == accountingUnitKey &&
                        x.FiscalYearKey == fiscalYearKey &&
                        potKeys.Contains(x.Key))
            .Select(x => x.Key)
            .ToListAsync(ct);

        context.BudgetPots.AddRange(potKeys
            .Except(existingPotKeys)
            .Select(key => new BudgetPot
            {
                Key = key,
                AccountingUnitKey = accountingUnitKey,
                FiscalYearKey = fiscalYearKey,
            }));
    }

    /// <summary>
    /// Deletes the given pots of the fiscal year if no budget and no receipt uses them anymore. Otherwise pots a
    /// budget introduced and no longer contains would stay selectable for receipts.
    /// </summary>
    public static async Task RemoveUnusedPots(this EFinanzerDbContext context, string accountingUnitKey,
        string fiscalYearKey, IReadOnlyCollection<string> potKeys, CancellationToken ct)
    {
        if (potKeys.Count == 0)
            return;

        await context.BudgetPots
            .Where(x => x.AccountingUnitKey == accountingUnitKey &&
                        x.FiscalYearKey == fiscalYearKey &&
                        potKeys.Contains(x.Key) &&
                        !x.Versions!.Any() &&
                        !x.Receipts!.Any())
            .ExecuteDeleteAsync(ct);
    }

    /// <summary>
    /// Names of the given pots of the fiscal year by key. A pot is named in every budget containing it, so the name
    /// is taken from the current budget, or else from the latest created budget containing the pot. Pots no budget
    /// contains are missing.
    /// </summary>
    public static async Task<Dictionary<string, string>> GetBudgetPotNames(this EFinanzerDbContext context,
        string accountingUnitKey, string fiscalYearKey, IReadOnlyCollection<string> potKeys, DateOnly today,
        CancellationToken ct)
    {
        if (potKeys.Count == 0)
            return [];

        var currentBudgetId = await context.GetCurrentBudgets(accountingUnitKey, fiscalYearKey, today)
            .Select(x => (int?)x.Id)
            .FirstOrDefaultAsync(ct);

        var versions = await context.BudgetPotVersions
            .Where(x => x.AccountingUnitKey == accountingUnitKey &&
                        x.FiscalYearKey == fiscalYearKey &&
                        potKeys.Contains(x.BudgetPotKey))
            .Select(x => new
            {
                x.BudgetPotKey,
                x.Name,
                x.Id,
                x.BudgetGroup!.BudgetId,
                BudgetCreatedAt = x.BudgetGroup.Budget!.CreatedAt,
            })
            .ToListAsync(ct);

        return versions
            .GroupBy(x => x.BudgetPotKey)
            .ToDictionary(g => g.Key, g => g
                .OrderByDescending(x => x.BudgetId == currentBudgetId)
                .ThenByDescending(x => x.BudgetCreatedAt)
                .ThenByDescending(x => x.Id)
                .First()
                .Name);
    }
}
