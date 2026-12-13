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
        /// Has to match the sum of the expenditures of all pots
        /// </summary>
        public decimal ExpectedAmount { get; init; }
    /// <summary>
    /// Replaces all groups and pots of the budget
    /// </summary>
    public required BudgetGroupInput[] Groups { get; init; }
}
