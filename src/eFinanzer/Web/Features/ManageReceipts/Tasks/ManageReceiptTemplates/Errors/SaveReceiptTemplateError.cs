namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates.Errors;

public record SaveReceiptTemplateError(string Path, Error ParentError)
    : Error($"Could not save the receipt template '{Path}'", ParentError);
