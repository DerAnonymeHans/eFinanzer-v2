using eFinanzer.Common.Models;
using eFinanzer.Features.ManageReceipts.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.GetReceipts.Models;

public record GetReceiptListDto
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
    public ReceiptReceiverDto? Receiver { get; init; }
    public required int BudgetPotId { get; init; }
    public required int PositionsCount { get; init; }
    /// <summary>
    /// Sum of the amounts of all positions
    /// </summary>
    public required decimal TotalAmount { get; init; }
    /// <summary>
    /// Sum of the deposit amounts of all positions
    /// </summary>
    public required decimal TotalDepositAmount { get; init; }
}
