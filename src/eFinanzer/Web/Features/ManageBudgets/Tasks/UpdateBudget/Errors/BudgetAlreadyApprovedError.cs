namespace eFinanzer.Features.ManageBudgets.Tasks.UpdateBudget.Errors;

public record BudgetAlreadyApprovedError(string Key, string AccountingUnitKey, string FiscalYearKey)
    : Error($"Budget '{Key}' of fiscal year '{FiscalYearKey}' of accounting unit '{AccountingUnitKey}' is approved and can no longer be changed");
