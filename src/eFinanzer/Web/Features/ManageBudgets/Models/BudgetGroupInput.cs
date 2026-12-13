namespace eFinanzer.Features.ManageBudgets.Models;

/// <summary>
/// Group of a budget as sent by the client when creating or updating a budget
/// </summary>
public record BudgetGroupInput
{
    /// <summary>
    /// Identifies the group within its budget
    /// </summary>
    public required string Key { get; init; }
    public string? Name { get; init; }
    public string? Description { get; init; }
    public required BudgetPotInput[] Pots { get; init; }
}

/// <summary>
/// Pot of a budget group as sent by the client when creating or updating a budget
/// </summary>
public record BudgetPotInput
{
    /// <summary>
    /// Identifies the pot within its fiscal year. Reusing the key of a pot of another budget of the same fiscal year
    /// continues that pot, so its receipts stay linked to it.
    /// </summary>
    public required string Key { get; init; }
    /// <summary>
    /// May be empty while the budget is not approved
    /// </summary>
    public string? Name { get; init; }
    public string? Description { get; init; }
    public decimal Expenditure { get; init; }
    /// <summary>
    /// Marks the default pot of the budget. At most one pot of a budget may be the default.
    /// </summary>
    public bool IsDefault { get; init; }
}
