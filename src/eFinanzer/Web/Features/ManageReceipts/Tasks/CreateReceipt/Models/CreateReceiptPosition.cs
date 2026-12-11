using eFinanzer.Common.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt.Models;

public record CreateReceiptPosition
{
    public required string Description { get; init; }
    public string? Comment { get; init; }
    public required decimal Amount { get; init; }
    public decimal DepositAmount { get; init; }
    public required ReceiptPositionState State { get; init; }
}
