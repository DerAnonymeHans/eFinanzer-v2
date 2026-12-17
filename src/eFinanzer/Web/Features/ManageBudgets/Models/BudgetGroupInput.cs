namespace eFinanzer.Features.ManageBudgets.Models;

/// <summary>
/// Group of a budget as sent by the client when creating or updating a budget
/// </summary>
public record BudgetGroupInput
{
    /// <summary>
    /// Identifies the group within its side of the budget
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
    /// continues that pot, so its receipts stay linked to it. A pot stays on the same side in all of them.
    /// </summary>
    public required string Key { get; init; }
    /// <summary>
    /// May be empty while the budget is not approved
    /// </summary>
    public string? Name { get; init; }
    public string? Description { get; init; }
    /// <summary>
    /// Planned income or expenditure, depending on the side of the budget the pot is on.
    /// </summary>
    public decimal Amount { get; init; }
    /// <summary>
    /// Whether every receipt for this pot requires an approval ("Sperrvermerk")
    /// </summary>
    public bool DoReceiptsRequireApproval { get; init; }
    /// <summary>
    /// Key of the pot of the same budget that caps this pot ("gedeckelt durch"). This pot may then spend more than its
    /// amount, the overspend is taken from the capping pot. Only allowed between expenditure pots, may cross groups
    /// and must not be cyclic.
    /// </summary>
    public string? CappedByKey { get; init; }
}
