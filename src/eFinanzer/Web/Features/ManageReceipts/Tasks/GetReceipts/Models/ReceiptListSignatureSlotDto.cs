using eFinanzer.Common.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.GetReceipts.Models;

public record ReceiptListSignatureSlotDto
{
    public required ReceiptDocumentType DocumentType { get; init; }
    public required string SignatureType { get; init; }
    /// <summary>
    /// Whether the slot has an active signature. It is not verified here, only when loading the signatures of a receipt.
    /// </summary>
    public required bool IsSigned { get; init; }
}
