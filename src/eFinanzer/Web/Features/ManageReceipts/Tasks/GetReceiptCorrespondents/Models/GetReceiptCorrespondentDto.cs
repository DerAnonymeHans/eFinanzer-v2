namespace eFinanzer.Features.ManageReceipts.Tasks.GetReceiptCorrespondents.Models;

/// <summary>
/// A correspondent as used on receipts. Receipts with the same name, IBAN, bank and address lines share one correspondent.
/// </summary>
public record GetReceiptCorrespondentDto
{
    public required string Name { get; init; }
    public string? Iban { get; init; }
    public string? Bank { get; init; }
    public string? Addressline1 { get; init; }
    public string? Addressline2 { get; init; }
    /// <summary>
    /// Date of the most recent receipt with this correspondent
    /// </summary>
    public required DateOnly LastReceiptAt { get; init; }
    public required int ReceiptsCount { get; init; }
}
