namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates.Errors;

public record DeleteReceiptTemplateError(string Path, Error ParentError)
    : Error($"Could not delete the receipt template '{Path}'", ParentError);
