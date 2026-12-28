using eFinanzer.Common.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Errors;

public record DocumentAlreadySignedError(ReceiptDocumentType DocumentType, string UserId)
    : Error($"User '{UserId}' has already signed the document '{DocumentType}'");
