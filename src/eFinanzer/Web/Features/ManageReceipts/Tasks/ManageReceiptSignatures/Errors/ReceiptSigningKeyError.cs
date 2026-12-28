namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Errors;

public record ReceiptSigningKeyError(string Reason) : Error($"Receipts can't be signed: {Reason}");
