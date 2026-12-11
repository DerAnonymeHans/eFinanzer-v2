namespace eFinanzer.Features.GetFiscalYearOverview.Tasks.GetFiscalYearTotalAmounts.Models;

/// <summary>
/// Sums of the positions of all receipts of a fiscal year
/// </summary>
public record GetFiscalYearTotalAmountsDto
{
    /// <summary>
    /// Amounts of the positions of the cash receipts
    /// </summary>
    public required TotalAmountsByStateDto TotalCashAmount { get; init; }

    /// <summary>
    /// Amounts of the positions of the bank receipts
    /// </summary>
    public required TotalAmountsByStateDto TotalBankAmount { get; init; }

    /// <summary>
    /// Deposit amounts of the positions of all receipts
    /// </summary>
    public required TotalAmountsByStateDto TotalDepositAmount { get; init; }
}

/// <summary>
/// A total by the state of the individual positions, not the state of the whole receipt. Each total includes the
/// positions of the later states.
/// </summary>
public record TotalAmountsByStateDto
{
    /// <summary>
    /// Sum of all positions
    /// </summary>
    public required decimal Planned { get; init; }

    /// <summary>
    /// Sum of the payable and completed positions
    /// </summary>
    public required decimal Payable { get; init; }

    /// <summary>
    /// Sum of the completed positions
    /// </summary>
    public required decimal Completed { get; init; }
}
