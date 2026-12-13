namespace eFinanzer.Features.ManageBudgets.Tasks.GetBudgets.Models;

/// <summary>
/// Optional filters, a budget has to match all given ones
/// </summary>
public record GetBudgetsFilter
{
    /// <summary>
    /// Only budgets of this fiscal year, budgets of all fiscal years if not given
    /// </summary>
    public string? FiscalYearKey { get; init; }

    /// <summary>
    /// Searches the key and the title of the budget, case-insensitive and matching parts of the text
    /// </summary>
    public string? Search { get; init; }
}
