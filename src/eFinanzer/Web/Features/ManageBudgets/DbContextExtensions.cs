using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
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
    /// Adds the pots of the fiscal year that do not exist yet. Existing pots are continued by the budget and have to
    /// stay on their side, unless only the budget itself uses them.
    /// </summary>
    /// <param name="budgetId">Budget the groups belong to, null if it is being created</param>
    public static async Task<Result> AddMissingPots(this EFinanzerDbContext context, string accountingUnitKey,
        string fiscalYearKey, int? budgetId, BudgetGroupInput[] incomeGroups, BudgetGroupInput[] expenditureGroups,
        CancellationToken ct)
    {
        var potTypes = incomeGroups.SelectMany(x => x.Pots).Select(x => (x.Key, Type: BudgetPotType.Income))
            .Concat(expenditureGroups.SelectMany(x => x.Pots).Select(x => (x.Key, Type: BudgetPotType.Expenditure)))
            .ToDictionary(x => x.Key, x => x.Type);
        var potKeys = potTypes.Keys.ToList();

        var existingPots = await context.BudgetPots
            .AsTracking()
            .Where(x => x.AccountingUnitKey == accountingUnitKey &&
                        x.FiscalYearKey == fiscalYearKey &&
                        potKeys.Contains(x.Key))
            .Select(x => new
            {
                Pot = x,
                IsUsedElsewhere = x.Receipts!.Any() || x.Versions!.Any(v => v.BudgetGroup!.BudgetId != budgetId),
            })
            .ToListAsync(ct);

        foreach (var existing in existingPots)
        {
            var type = potTypes[existing.Pot.Key];
            if (existing.Pot.Type == type)
                continue;

            if (existing.IsUsedElsewhere)
                return new InvalidInputError(type == BudgetPotType.Income ? "IncomeGroups" : "ExpenditureGroups",
                    $"Pot '{existing.Pot.Key}' is an {existing.Pot.Type} pot in this fiscal year and can't be used as {type} pot");

            existing.Pot.Type = type;
        }

        context.BudgetPots.AddRange(potKeys
            .Except(existingPots.Select(x => x.Pot.Key))
            .Select(key => new BudgetPot
            {
                Key = key,
                AccountingUnitKey = accountingUnitKey,
                FiscalYearKey = fiscalYearKey,
                Type = potTypes[key],
            }));

        return Result.Ok();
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
    /// Names of the given pots of the fiscal year by key, see <see cref="GetBudgetPotDetails"/>
    /// </summary>
    public static async Task<Dictionary<string, string>> GetBudgetPotNames(this EFinanzerDbContext context,
        string accountingUnitKey, string fiscalYearKey, IReadOnlyCollection<string> potKeys, DateOnly today,
        CancellationToken ct)
        => (await context.GetBudgetPotDetails(accountingUnitKey, fiscalYearKey, potKeys, today, ct))
            .ToDictionary(x => x.Key, x => x.Value.Name);

    /// <param name="DoReceiptsRequireApproval">See <see cref="BudgetPotVersion.DoReceiptsRequireApproval"/></param>
    public record BudgetPotDetails(string Name, bool DoReceiptsRequireApproval);

    /// <summary>
    /// Details of the given pots of the fiscal year by key. A pot can differ in every budget containing it, so they
    /// are taken from the current budget, or else from the latest created budget containing the pot. Pots no budget
    /// contains are missing.
    /// </summary>
    public static async Task<Dictionary<string, BudgetPotDetails>> GetBudgetPotDetails(this EFinanzerDbContext context,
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
                x.DoReceiptsRequireApproval,
                x.Id,
                x.BudgetGroup!.BudgetId,
                BudgetCreatedAt = x.BudgetGroup.Budget!.CreatedAt,
            })
            .ToListAsync(ct);

        return versions
            .GroupBy(x => x.BudgetPotKey)
            .ToDictionary(g => g.Key, g =>
            {
                var version = g
                    .OrderByDescending(x => x.BudgetId == currentBudgetId)
                    .ThenByDescending(x => x.BudgetCreatedAt)
                    .ThenByDescending(x => x.Id)
                    .First();
                return new BudgetPotDetails(version.Name, version.DoReceiptsRequireApproval);
            });
    }
}
