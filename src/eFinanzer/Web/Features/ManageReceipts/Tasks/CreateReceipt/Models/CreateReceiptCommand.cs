using eFinanzer.Common.Models;
using eFinanzer.Features.ManageReceipts.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt.Models;

public record CreateReceiptCommand
{
    public required string AccountingUnitKey { get; init; }
    public required string FiscalYearKey { get; init; }
    /// <summary>
    /// Keycloak username of the user creating the receipt
    /// </summary>
    public required string CreatorId { get; init; }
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
    public required CreateReceiptPosition[] Positions { get; init; }
}
