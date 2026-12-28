namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles.Errors;

public record DeleteReceiptFileError(string Path, Error ParentError)
    : Error($"Could not delete the receipt file '{Path}'", ParentError);
