using eFinanzer.Common.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Errors;

public record SignatureSlotTakenError(ReceiptDocumentType DocumentType, string SignatureType)
    : Error($"The signature '{SignatureType}' of the document '{DocumentType}' exists already");
