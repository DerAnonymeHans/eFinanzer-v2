using System.ComponentModel.DataAnnotations;
using eFinanzer.Common.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Common.Database.Models;

public record BudgetPot
{
    /// <summary>
    /// Key of the income pot the Carryover receipts are booked on. Every budget has to contain it.
    /// </summary>
    public const string CarryOverKey = "Ueber";

    /// <summary>
    /// Key of the income pot the BudgetInstallment receipts are booked on. Every budget has to contain it.
    /// </summary>
    public const string BudgetInstallmentsKey = "HRate";

    [MaxLength(5)]
    public required string Key { get; init; }
    
    [MaxLength(10)]
    public required string FiscalYearKey { get; init; }
    public FiscalYear? FiscalYear { get; init; }
    
    [MaxLength(10)]
    public required string AccountingUnitKey { get; init; }
    public AccountingUnit? AccountingUnit { get; init; }

    /// <summary>
    /// The same for the whole fiscal year, so a pot is on the same side in every budget containing it
    /// </summary>
    public required BudgetPotType Type { get; set; }

    public List<BudgetPotVersion>? Versions { get; init; }
    public List<Receipt>? Receipts { get; init; }
}
