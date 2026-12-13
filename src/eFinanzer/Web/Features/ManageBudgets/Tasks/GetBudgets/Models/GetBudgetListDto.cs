namespace eFinanzer.Features.ManageBudgets.Tasks.GetBudgets.Models;

public record GetBudgetListDto
{
    public required string Key { get; init; }
    public required string AccountingUnitKey { get; init; }
    public required string FiscalYearKey { get; init; }
    public string? Title { get; init; }
    public string? Description { get; init; }
    public required string CreatorId { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public string? SetApprovedBy { get; init; }
    public DateTimeOffset? ApprovedAt { get; init; }
    public DateOnly? ValidFrom { get; init; }
    /// <summary>
    /// Sum of the amounts of all income pots
    /// </summary>
    public required decimal TotalIncome { get; init; }
    /// <summary>
    /// Sum of the amounts of all expenditure pots
    /// </summary>
    public required decimal TotalExpenditure { get; init; }
}
