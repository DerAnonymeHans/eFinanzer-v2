namespace eFinanzer.Features.ManageBudgets.Tasks.ApproveBudget.Models;

/// <summary>
/// Whether a budget can be approved, and if not, everything that prevents it
/// </summary>
public record BudgetValidationDto
{
    public bool IsValid => Problems.Length == 0;
    public required BudgetProblemDto[] Problems { get; init; }
}

public record BudgetProblemDto
{
    public required BudgetProblemType Type { get; init; }
    public required string Message { get; init; }
    /// <summary>
    /// Pots the problem refers to, empty if it does not refer to pots
    /// </summary>
    public string[] PotKeys { get; init; } = [];
}

public enum BudgetProblemType
{
    ValidFromMissing,
    ValidFromInPast,
    /// <summary>
    /// Pots of the budget have no name, which is only allowed while it is not approved
    /// </summary>
    PotsWithoutName,
    /// <summary>
    /// Pots of the fiscal year that have receipts are not part of the budget
    /// </summary>
    PotsWithReceiptsMissing,
    /// <summary>
    /// The sum of the pot expenditures does not match the expected amount of the budget
    /// </summary>
    ExpectedAmountMismatch,
}
