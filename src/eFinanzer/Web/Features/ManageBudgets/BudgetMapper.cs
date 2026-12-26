using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Features.ManageBudgets.Models;

namespace eFinanzer.Features.ManageBudgets;

/// <summary>
/// Maps the groups and pots sent by the client to entities, shared by the create and update tasks
/// </summary>
public static class BudgetMapper
{
    /// <summary>
    /// Expects groups validated by <see cref="BudgetValidation.ValidateGroups"/>
    /// </summary>
    public static List<BudgetGroup> ToEntities(BudgetGroupInput[] incomeGroups, BudgetGroupInput[] expenditureGroups,
        string accountingUnitKey, string fiscalYearKey)
        =>
        [
            .. ToEntities(incomeGroups, BudgetPotType.Income, accountingUnitKey, fiscalYearKey),
            .. ToEntities(expenditureGroups, BudgetPotType.Expenditure, accountingUnitKey, fiscalYearKey),
        ];

    private static IEnumerable<BudgetGroup> ToEntities(BudgetGroupInput[] groups, BudgetPotType type,
        string accountingUnitKey, string fiscalYearKey)
        => groups
            .Select(group => new BudgetGroup
            {
                Key = group.Key,
                Name = group.Name,
                Description = group.Description,
                Type = type,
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
                        Amount = pot.Amount,
                        DoReceiptsRequireApproval = pot.DoReceiptsRequireApproval,
                        CappedByBudgetPotKey = pot.CappedByKey,
                        // Set by EF from the group it is added with
                        BudgetGroupId = 0,
                    })
                    .ToList(),
            });
}
