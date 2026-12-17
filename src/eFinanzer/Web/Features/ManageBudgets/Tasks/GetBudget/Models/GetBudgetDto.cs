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
    /// <summary>
    /// Comment given when the budget was approved, e.g. the resolution it was approved by
    /// </summary>
    public string? ApprovalComment { get; init; }
    public DateOnly? ValidFrom { get; init; }
    public required GroupDto[] IncomeGroups { get; init; }
    public required GroupDto[] ExpenditureGroups { get; init; }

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
        /// <summary>
        /// Planned income or expenditure, depending on the side of the budget the pot is on
        /// </summary>
        public required decimal Amount { get; init; }
        /// <summary>
        /// Whether every receipt for this pot requires an approval ("Sperrvermerk")
        /// </summary>
        public required bool DoReceiptsRequireApproval { get; init; }
        /// <summary>
        /// Key of the pot of the same budget capping this pot ("gedeckelt durch"), see
        /// <see cref="PlannedBalanceWithCapping"/>
        /// </summary>
        public string? CappedByKey { get; init; }

        /// <summary>
        /// Sum of the position amounts of all receipts of the pot.
        /// </summary>
        public required decimal PlannedBalanceWithoutCapping { get; init; }
        /// <summary>
        /// Sum of the position amounts of all receipts of the pot, that are payable or booked
        /// </summary>
        public required decimal PayableBalanceWithoutCapping { get; init; }
        /// <summary>
        /// Sum of the position amounts of all receipts of the pot that are booked
        /// </summary>
        public required decimal BookedBalanceWithoutCapping { get; init; }

        /// <summary>
        /// <see cref="PlannedBalanceWithoutCapping"/> including the overspend of the pots capped by this pot. A capped
        /// pot never exceeds its amount, its overspend is moved to the capping pot instead. A pot that is not capped
        /// keeps its overspend. Equals the balance without capping for income pots.
        /// </summary>
        public required decimal PlannedBalanceWithCapping { get; init; }
        /// <summary>
        /// <see cref="PayableBalanceWithoutCapping"/> with capping, see <see cref="PlannedBalanceWithCapping"/>
        /// </summary>
        public required decimal PayableBalanceWithCapping { get; init; }
        /// <summary>
        /// <see cref="BookedBalanceWithoutCapping"/> with capping, see <see cref="PlannedBalanceWithCapping"/>
        /// </summary>
        public required decimal BookedBalanceWithCapping { get; init; }
    }
}
