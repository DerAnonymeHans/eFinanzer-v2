using eFinanzer.Common.Models;
using eFinanzer.Features.ManageReceipts.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt.Models;

/// <summary>
/// Replaces the changeable fields and the positions of a receipt. Positions with an id are updated, positions without
/// one are added and existing positions missing in <see cref="Positions"/> are deleted. The same applies to the files.
/// </summary>
public record UpdateReceiptCommand
{
    public required string AccountingUnitKey { get; init; }
    public required string FiscalYearKey { get; init; }
    public required string Number { get; init; }
    public required string UserId { get; init; }
    /// <summary>
    /// Value when the receipt was loaded, the update is rejected if it changed since then
    /// </summary>
    public required DateTimeOffset UpdatedAt { get; init; }
    public required DateOnly ReceiptAt { get; init; }
    /// <summary>
    /// Date the money was booked on the account or in the cash box, null while it is not booked yet
    /// </summary>
    public DateOnly? BookedAt { get; init; }
    /// <summary>
    /// Verwendungszweck, must not be empty
    /// </summary>
    public required string Purpose { get; init; }
    public string? Comment { get; init; }
    /// <summary>
    /// Comment of the approval, for pots whose receipts require an approval
    /// </summary>
    public string? ApprovalComment { get; init; }
    public required PaymentType PaymentType { get; init; }
    /// <summary>
    /// Standard if not given
    /// </summary>
    public ReceiptType Type { get; init; } = ReceiptType.Standard;
    public ReceiptCorrespondentDto? Correspondent { get; init; }
    /// <summary>
    /// Required for Standard receipts. Must be null for Carryover and BudgetInstallment receipts, which are booked on
    /// the fixed income pots.
    /// </summary>
    public string? BudgetPotKey { get; init; }
    public required UpdateReceiptPosition[] Positions { get; init; }
    /// <summary>
    /// Existing files missing here are deleted
    /// </summary>
    public required ReceiptFileInput[] Files { get; init; }
    public IFormFileCollection Uploads { get; init; } = new FormFileCollection();
}
