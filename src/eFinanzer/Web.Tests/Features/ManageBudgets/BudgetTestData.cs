using eFinanzer.Common.Database.Models;
using eFinanzer.Features.ManageBudgets.Models;

namespace eFinanzer.Tests.Features.ManageBudgets;

public static class BudgetTestData
{
    /// <summary>
    /// Income group with the pots every budget has to contain
    /// </summary>
    public static BudgetGroupInput FixedIncomeGroup(decimal carryOver = 0m, decimal budgetInstallments = 0m) => new()
    {
        Key = "E1",
        Name = "Einnahmen",
        Pots =
        [
            new BudgetPotInput { Key = BudgetPot.CarryOverKey, Name = "Übertrag", Amount = carryOver },
            new BudgetPotInput { Key = BudgetPot.BudgetInstallmentsKey, Name = "Haushaltsraten", Amount = budgetInstallments },
        ],
    };
}
