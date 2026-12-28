namespace eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt.Errors;

public record ReceiptChangedError(string AccountingUnitKey, string FiscalYearKey, string Number)
    : Error($"Receipt '{Number}' in fiscal year '{FiscalYearKey}' of accounting unit '{AccountingUnitKey}' was changed since it was loaded");
