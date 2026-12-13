using eFinanzer.Features.ManageBudgets.Tasks.ApproveBudget.Models;

namespace eFinanzer.Features.ManageBudgets.Tasks.ApproveBudget.Errors;

public record BudgetNotApprovableError(string Key, string AccountingUnitKey, string FiscalYearKey, BudgetProblemDto[] Problems)
    : Error($"Budget '{Key}' of fiscal year '{FiscalYearKey}' of accounting unit '{AccountingUnitKey}' is not valid and cannot be approved");
