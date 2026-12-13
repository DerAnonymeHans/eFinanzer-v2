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
    public required ReceiptType Type { get; init; }
    public ReceiptReceiverDto? Receiver { get; init; }
    /// <summary>
    /// Null for CarryOver and BudgetInstallment receipts
    /// </summary>
    public ReceiptBudgetPotDto? BudgetPot { get; init; }
    public required int PositionsCount { get; init; }
    /// <summary>
    /// Sum of the amounts of all positions
    /// </summary>
    public required decimal TotalAmount { get; init; }
    /// <summary>
    /// Sum of the deposit amounts of all positions
    /// </summary>
    public required decimal TotalDepositAmount { get; init; }
    
    /// <summary>
    /// Balance of the bank account after this receipt: the amounts of all bank receipts of the fiscal year up to this
    /// one, in the reverse order of the list. Counts the positions in <see cref="GetReceiptsFilter.RunningTotalStates"/>
    /// and ignores the other filters.
    /// </summary>
    public required decimal RunningBankAmount { get; init; }

    /// <summary>
    /// Like <see cref="RunningBankAmount"/>, for the cash receipts
    /// </summary>
    public required decimal RunningCashAmount { get; init; }

    /// <summary>
    /// Like <see cref="RunningBankAmount"/>, for the deposit amounts of all receipts
    /// </summary>
    public required decimal RunningDepositAmount { get; init; }
    
    /// <summary>
    /// Earliest state of the positions, null if the receipt has no positions
    /// </summary>
    public ReceiptPositionState? State { get; init; }
}
