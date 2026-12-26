namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates.Errors;

public record LoadReceiptTemplateError(string Path, Error ParentError)
    : Error($"Could not load the receipt template '{Path}'", ParentError);
