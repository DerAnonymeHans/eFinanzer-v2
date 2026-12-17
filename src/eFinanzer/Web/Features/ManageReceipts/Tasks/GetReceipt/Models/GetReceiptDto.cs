using eFinanzer.Common.Models;
using eFinanzer.Features.ManageReceipts.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.GetReceipt.Models;

public record GetReceiptDto
{
    public required string Number { get; init; }
    public required string AccountingUnitKey { get; init; }
    public required string FiscalYearKey { get; init; }
    public required DateOnly ReceiptAt { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; init; }
    public required string CreatorId { get; init; }
    /// <summary>
    /// Date the money was booked on the account or in the cash box, null while it is not booked yet
    /// </summary>
    public DateOnly? BookedAt { get; init; }
    /// <summary>
    /// Verwendungszweck
    /// </summary>
    public required string Purpose { get; init; }
    public string? Comment { get; init; }
    public required PaymentType PaymentType { get; init; }
    public required ReceiptType Type { get; init; }
    public ReceiptCorrespondentDto? Correspondent { get; init; }
    /// <summary>
    /// Comment of the approval, for pots whose receipts require an approval
    /// </summary>
    public string? ApprovalComment { get; init; }
    /// <summary>
    /// Whether receipts of the budget pot require an approval ("Sperrvermerk"), taken from the current budget, or else
    /// from the latest created budget containing the pot. False if no budget contains it.
    /// </summary>
    public required bool NeedsApproval { get; init; }
    public required ReceiptBudgetPotDto BudgetPot { get; init; }
    public required ReceiptPositionDto[] Positions { get; init; }
}
