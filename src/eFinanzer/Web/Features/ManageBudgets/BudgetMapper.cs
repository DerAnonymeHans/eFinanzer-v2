using eFinanzer.Common.Database.Models;
using eFinanzer.Features.ManageBudgets.Models;

namespace eFinanzer.Features.ManageBudgets;

/// <summary>
/// Maps the groups and pots sent by the client to entities, shared by the create and update tasks
/// </summary>
public static class BudgetMapper
{
    public static List<BudgetGroup> ToEntities(BudgetGroupInput[] groups, string accountingUnitKey, string fiscalYearKey)
        => groups
            .Select(group => new BudgetGroup
            {
                Key = group.Key,
                Name = group.Name,
                Description = group.Description,
                // Set by EF from the budget it is added with
                BudgetId = 0,
                PotVersions = group.Pots
                    .Select(pot => new BudgetPotVersion
                    {
                        BudgetPotKey = pot.Key,
                        AccountingUnitKey = accountingUnitKey,
                        FiscalYearKey = fiscalYearKey,
                        Name = pot.Name ?? "",
                        Description = pot.Description,
                        ExpenditureAmount = pot.Expenditure,
                        IsDefault = pot.IsDefault,
                        // Set by EF from the group it is added with
                        BudgetGroupId = 0,
                    })
                    .ToList(),
            })
            .ToList();
}
