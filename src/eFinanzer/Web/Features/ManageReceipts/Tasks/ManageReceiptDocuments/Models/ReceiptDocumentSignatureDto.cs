using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;

namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptDocuments.Models;

/// <summary>
/// An active, verified signature. With <see cref="ReceiptDocumentInput.ReceiptId"/> and
/// <see cref="ReceiptDocumentInput.DocumentType"/> it contains everything <see cref="ReceiptSigner"/> signed, so it can
/// be verified with the public key.
/// </summary>
public record ReceiptDocumentSignatureDto
{
    /// <summary>
    /// Slot of the document, e.g. <c>finance-officer</c>, see <see cref="ReceiptSignatureSlot"/>
    /// </summary>
    public required string SignatureType { get; init; }

    public required string UserId { get; init; }
    public required string UserName { get; init; }

    /// <summary>
    /// Roles in the accounting unit when signing, e.g. <c>FinanceOfficer</c>
    /// </summary>
    public required string[] UserRoles { get; init; }

    /// <summary>
    /// In UTC exactly as it was signed, e.g. <c>2026-10-19T12:00:00.123450Z</c>
    /// </summary>
    public required string SignedAt { get; init; }

    /// <summary>
    /// ECDSA P-384 signature, Base64
    /// </summary>
    public required string Signature { get; init; }

    /// <summary>
    /// SHA-256 hash of the public key, hexadecimal
    /// </summary>
    public required string KeyId { get; init; }

    /// <summary>
    /// SHA-256 hash of the receipt data, hexadecimal, see <see cref="ReceiptDataHash"/>
    /// </summary>
    public required string DataHash { get; init; }

    public required int HashVersion { get; init; }

    public static ReceiptDocumentSignatureDto FromEntity(ReceiptSignature signature) => new()
    {
        SignatureType = signature.SignatureType,
        UserId = signature.UserId,
        UserName = signature.UserName,
        UserRoles = signature.UserRoles,
        SignedAt = CanonicalText.Format(signature.SignedAt),
        Signature = Convert.ToBase64String(signature.Signature),
        KeyId = signature.KeyId,
        DataHash = signature.DataHash,
        HashVersion = signature.HashVersion,
    };
}
