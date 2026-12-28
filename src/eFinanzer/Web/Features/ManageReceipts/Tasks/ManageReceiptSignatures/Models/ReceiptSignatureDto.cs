using eFinanzer.Common.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Models;

public record ReceiptSignatureDto
{
    public required ReceiptDocumentType DocumentType { get; init; }
    public required string SignatureType { get; init; }
    public required string UserId { get; init; }
    public required string UserName { get; init; }
    public required DateTimeOffset SignedAt { get; init; }
    /// <summary>
    /// False if the signature or the receipt was altered outside of eFinanzer, or the signing key is unknown
    /// </summary>
    public required bool IsValid { get; init; }
}
