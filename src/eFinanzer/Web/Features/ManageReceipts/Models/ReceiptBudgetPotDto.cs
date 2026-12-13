namespace eFinanzer.Features.ManageReceipts.Models;

/// <summary>
/// Budget pot a receipt is booked on
/// </summary>
public record ReceiptBudgetPotDto
{
    public required string Key { get; init; }

    /// <summary>
    /// Name in the current budget, or else in the latest created budget containing the pot. Null if no budget
    /// contains the pot.
    /// </summary>
    public string? Name { get; init; }
}
