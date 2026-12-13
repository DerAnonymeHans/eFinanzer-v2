using eFinanzer.Common.Database.Models;
using eFinanzer.Features.ManageBudgets.Models;

namespace eFinanzer.Features.ManageBudgets.Tasks.UpdateBudget.Models;

public record UpdateBudgetCommand
{
    public required string AccountingUnitKey { get; init; }
    public required string FiscalYearKey { get; init; }
    public required string Key { get; init; }
    public string? Title { get; init; }
    public string? Description { get; init; }
    public DateOnly? ValidFrom { get; init; }
    /// <summary>
    /// Replaces all income groups and pots of the budget. Has to contain the pots
    /// <see cref="BudgetPot.CarryOverKey"/> and <see cref="BudgetPot.BudgetInstallmentsKey"/>.
    /// </summary>
    public required BudgetGroupInput[] IncomeGroups { get; init; }
    /// <summary>
    /// Replaces all expenditure groups and pots of the budget
    /// </summary>
    public required BudgetGroupInput[] ExpenditureGroups { get; init; }
}
