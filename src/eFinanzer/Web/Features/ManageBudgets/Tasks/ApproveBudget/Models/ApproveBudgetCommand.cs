namespace eFinanzer.Features.ManageBudgets.Tasks.ApproveBudget.Models;

public record ApproveBudgetCommand
{
    public required string AccountingUnitKey { get; init; }
    public required string FiscalYearKey { get; init; }
    public required string Key { get; init; }
    /// <summary>
    /// Keycloak username of the user approving the budget
    /// </summary>
    public required string ApproverId { get; init; }
    public string? ApprovalComment { get; init; }
}
