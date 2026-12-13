using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Features.ManageBudgets.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageBudgets;

public static class DbContextExtensions
{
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
}
