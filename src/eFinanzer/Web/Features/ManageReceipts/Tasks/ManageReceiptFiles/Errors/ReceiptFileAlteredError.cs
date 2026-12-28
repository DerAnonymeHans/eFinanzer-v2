namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles.Errors;

public record ReceiptFileAlteredError(string Path)
    : Error($"The stored receipt file '{Path}' differs from the uploaded one");
