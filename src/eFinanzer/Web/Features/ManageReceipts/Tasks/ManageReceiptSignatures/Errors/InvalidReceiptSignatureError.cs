using eFinanzer.Common.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Errors;

/// <summary>
/// The signature or the receipt was altered outside of eFinanzer, or the signing key is unknown
/// </summary>
public record InvalidReceiptSignatureError(ReceiptDocumentType DocumentType, string SignatureType, string UserId)
    : Error($"The signature '{SignatureType}' of user '{UserId}' on the document '{DocumentType}' is invalid");
