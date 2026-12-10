using eFinanzer.Common.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.GetReceipts.Models;

/// <summary>
/// Optional filters, a receipt has to match all given ones. Searches are case-insensitive and match parts of the text.
/// </summary>
public record GetReceiptsFilter
{
    public PaymentType? PaymentType { get; init; }

    /// <summary>
    /// Receipts with at least one position in one of the states
    /// </summary>
    public ReceiptPositionState[]? PositionStates { get; init; }

    /// <summary>
    /// Inclusive
    /// </summary>
    public DateOnly? ReceiptAtFrom { get; init; }

    /// <summary>
    /// Inclusive
    /// </summary>
    public DateOnly? ReceiptAtTo { get; init; }

    /// <summary>
    /// Inclusive
    /// </summary>
    public DateTimeOffset? CreatedAtFrom { get; init; }

    /// <summary>
    /// Inclusive
    /// </summary>
    public DateTimeOffset? CreatedAtTo { get; init; }

    public int? BudgetPotId { get; init; }

    /// <summary>
    /// Exact username of the creator
    /// </summary>
    public string? CreatorId { get; init; }

    /// <summary>
    /// Searches the description of the receipt
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Searches the descriptions of the positions
    /// </summary>
    public string? PositionDescription { get; init; }

    /// <summary>
    /// Searches the name and IBAN of the receiver
    /// </summary>
    public string? Receiver { get; init; }

    /// <summary>
    /// Searches the description, the position descriptions and the receiver at once
    /// </summary>
    public string? Search { get; init; }
}
