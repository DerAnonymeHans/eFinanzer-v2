using System.ComponentModel.DataAnnotations;
using eFinanzer.Common.Models;

namespace eFinanzer.Common.Database.Models;

/// <summary>
/// Personal signature of a user on a document of a receipt, sealed with the key of eFinanzer. Revoked ones are kept.
/// </summary>
public record ReceiptSignature
{
    public int Id { get; init; }

    public required int ReceiptId { get; init; }
    public Receipt? Receipt { get; init; }

    public required ReceiptDocumentType DocumentType { get; init; }

    /// <summary>
    /// Slot of the document, see <see cref="ReceiptSignatureSlot"/>
    /// </summary>
    [MaxLength(50)]
    public required string SignatureType { get; init; }

    public required string UserId { get; init; }
    public required string UserName { get; init; }

    /// <summary>
    /// Roles the user had in the accounting unit of the receipt when signing
    /// </summary>
    public required string[] UserRoles { get; init; }

    public required DateTimeOffset SignedAt { get; init; }

    /// <summary>
    /// Hash of the signed receipt data
    /// </summary>
    [MaxLength(64)]
    public required string DataHash { get; init; }
    public required int HashVersion { get; init; }

    // Both are set by the ReceiptSigner
    public byte[] Signature { get; init; } = [];
    [MaxLength(64)]
    public string KeyId { get; init; } = "";

    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevokedBy { get; set; }
}
