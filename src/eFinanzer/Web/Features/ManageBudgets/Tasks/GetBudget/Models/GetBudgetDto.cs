namespace eFinanzer.Features.ManageBudgets.Tasks.GetBudget.Models;

public record GetBudgetDto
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
    public required decimal ExpectedAmount { get; init; }
    public required GroupDto[] Groups { get; init; }

    public record GroupDto
    {
        public required string Key { get; init; }
        public string? Name { get; init; }
        public string? Description { get; init; }
        public required PotDto[] Pots { get; init; }
    }

    public record PotDto
    {
        public required string Key { get; init; }
        public required string Name { get; init; }
        public string? Description { get; init; }
        public required decimal ExpenditureAmount { get; init; }
        public required bool IsDefault { get; init; }
        /// <summary>
        /// Sum of the position amounts of all receipts of the pot.
        /// </summary>
        public required decimal PlannedBalance { get; init; }
        /// <summary>
        /// Sum of the position amounts of all receipts of the pot, that are payable or completed
        /// </summary>
        public required decimal PayableBalance { get; init; }
        /// <summary>
        /// Sum of the position amounts of all receipts of the pot that are completed
        /// </summary>
        public required decimal CompletedBalance { get; init; }
    }
}
