using eFinanzer.Features.ManageBudgets.Models;

namespace eFinanzer.Features.ManageBudgets.Tasks.CreateBudget.Models;

public record CreateBudgetCommand
{
    public required string AccountingUnitKey { get; init; }
    public required string FiscalYearKey { get; init; }
    /// <summary>
    /// Identifies the budget within its accounting unit and fiscal year
    /// </summary>
    public required string Key { get; init; }
    /// <summary>
    /// Keycloak username of the user creating the budget
    /// </summary>
    public required string CreatorId { get; init; }
    public string? Title { get; init; }
    public string? Description { get; init; }
    public DateOnly? ValidFrom { get; init; }
    /// <summary>
        /// Has to match the sum of the expenditures of all pots
        /// </summary>
        public decimal ExpectedAmount { get; init; }
    public required BudgetGroupInput[] Groups { get; init; }
}
