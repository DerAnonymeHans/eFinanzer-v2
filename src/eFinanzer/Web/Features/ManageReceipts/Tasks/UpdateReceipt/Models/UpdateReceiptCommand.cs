using eFinanzer.Common.Models;
using eFinanzer.Features.ManageReceipts.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt.Models;

/// <summary>
/// Replaces the changeable fields and the positions of a receipt. Positions with an id are updated, positions without
/// one are added and existing positions missing in <see cref="Positions"/> are deleted.
/// </summary>
public record UpdateReceiptCommand
{
    public required string AccountingUnitKey { get; init; }
    public required string FiscalYearKey { get; init; }
    public required string Number { get; init; }
    public required DateOnly ReceiptAt { get; init; }
    public string? Description { get; init; }
    public required PaymentType PaymentType { get; init; }
    /// <summary>
    /// Standard if not given
    /// </summary>
    public ReceiptType Type { get; init; } = ReceiptType.Standard;
    public ReceiptReceiverDto? Receiver { get; init; }
    /// <summary>
    /// Required for Standard receipts. Must be null for Carryover and BudgetInstallment receipts, which are booked on
    /// the fixed income pots.
    /// </summary>
    public string? BudgetPotKey { get; init; }
    public required UpdateReceiptPosition[] Positions { get; init; }
}
