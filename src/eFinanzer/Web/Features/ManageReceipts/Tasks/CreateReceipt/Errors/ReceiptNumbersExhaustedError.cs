namespace eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt.Errors;

public record ReceiptNumbersExhaustedError(string AccountingUnitKey, string FiscalYearKey)
    : Error($"No free receipt number was found in fiscal year '{FiscalYearKey}' of accounting unit '{AccountingUnitKey}'");
