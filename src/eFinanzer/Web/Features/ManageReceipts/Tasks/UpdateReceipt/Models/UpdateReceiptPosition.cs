using eFinanzer.Common.Models;
using eFinanzer.Features.ManageReceipts.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt.Models;

/// <summary>
/// Position of an updated receipt. Positions with an id are updated, positions without one are added.
/// </summary>
public record UpdateReceiptPosition
{
    /// <summary>
    /// Id of the existing position to update, null for a new position
    /// </summary>
    public int? Id { get; init; }
    public required string Description { get; init; }
    public string? Comment { get; init; }
    public required decimal Amount { get; init; }
    public decimal DepositAmount { get; init; }
    public required ReceiptPositionState State { get; init; }
    /// <summary>
    /// Existing files missing here are deleted
    /// </summary>
    public required ReceiptFileInput[] Files { get; init; }
}
