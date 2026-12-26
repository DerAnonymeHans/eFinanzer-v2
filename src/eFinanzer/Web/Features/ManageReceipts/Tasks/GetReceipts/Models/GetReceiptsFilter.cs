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
    /// Receipts in one of the states. The state of a receipt is the earliest state of its positions,
    /// receipts without positions have none.
    /// </summary>
    public ReceiptPositionState[]? States { get; init; }

    /// <summary>
    /// Not a filter: only positions in these states count for the running totals, all states if not given
    /// </summary>
    public ReceiptPositionState[]? RunningTotalStates { get; init; }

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

    public string? BudgetPotKey { get; init; }

    /// <summary>
    /// True: receipts with a deposit amount in at least one position, false: receipts without any
    /// </summary>
    public bool? HasDepositAmount { get; init; }

    /// <summary>
    /// Exact username of the creator
    /// </summary>
    public string? CreatorId { get; init; }

    /// <summary>
    /// Searches the purpose of the receipt
    /// </summary>
    public string? Purpose { get; init; }

    /// <summary>
    /// Searches the descriptions of the positions
    /// </summary>
    public string? PositionDescription { get; init; }

    /// <summary>
    /// Searches the name and IBAN of the correspondent
    /// </summary>
    public string? Correspondent { get; init; }

    /// <summary>
    /// Searches the receipt number, the purpose, the position descriptions and the correspondent at once
    /// </summary>
    public string? Search { get; init; }
}
