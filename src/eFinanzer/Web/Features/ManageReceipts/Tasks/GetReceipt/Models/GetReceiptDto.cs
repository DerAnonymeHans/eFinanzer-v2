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
    public string? Description { get; init; }
    public required PaymentType PaymentType { get; init; }
    public required ReceiptType Type { get; init; }
    public ReceiptReceiverDto? Receiver { get; init; }
    /// <summary>
    /// Null for CarryOver and BudgetInstallment receipts
    /// </summary>
    public ReceiptBudgetPotDto? BudgetPot { get; init; }
    public required ReceiptPositionDto[] Positions { get; init; }
}
