namespace eFinanzer.Features.ManageBudgets.Tasks.ApproveBudget.Errors;

public record BudgetNotApprovedError(string Key, string AccountingUnitKey, string FiscalYearKey)
    : Error($"Budget '{Key}' of fiscal year '{FiscalYearKey}' of accounting unit '{AccountingUnitKey}' is not approved");
