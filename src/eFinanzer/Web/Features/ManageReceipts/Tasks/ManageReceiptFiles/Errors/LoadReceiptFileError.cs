namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles.Errors;

public record LoadReceiptFileError(string Path, Error ParentError)
    : Error($"Could not load the receipt file '{Path}'", ParentError);
