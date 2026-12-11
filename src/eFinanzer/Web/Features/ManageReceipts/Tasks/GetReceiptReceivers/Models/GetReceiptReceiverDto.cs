namespace eFinanzer.Features.ManageReceipts.Tasks.GetReceiptReceivers.Models;

/// <summary>
/// A receiver as used on receipts. Receipts with the same name, IBAN and address lines share one receiver.
/// </summary>
public record GetReceiptReceiverDto
{
    public required string Name { get; init; }
    public string? Iban { get; init; }
    public string? Addressline1 { get; init; }
    public string? Addressline2 { get; init; }
    /// <summary>
    /// Date of the most recent receipt with this receiver
    /// </summary>
    public required DateOnly LastReceiptAt { get; init; }
    public required int ReceiptsCount { get; init; }
}
