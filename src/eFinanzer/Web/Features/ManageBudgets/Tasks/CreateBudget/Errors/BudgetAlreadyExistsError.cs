namespace eFinanzer.Features.ManageBudgets.Tasks.CreateBudget.Errors;

public record BudgetAlreadyExistsError(string Key, string AccountingUnitKey, string FiscalYearKey)
    : Error($"A budget with the key '{Key}' already exists in fiscal year '{FiscalYearKey}' of accounting unit '{AccountingUnitKey}'");
