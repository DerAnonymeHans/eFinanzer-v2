namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles.Errors;

public record SaveReceiptFileError(string Path, Error ParentError)
    : Error($"Could not save the receipt file '{Path}'", ParentError);
