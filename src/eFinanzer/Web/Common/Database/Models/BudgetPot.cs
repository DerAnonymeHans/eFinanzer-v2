using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Common.Database.Models;

public record BudgetPot
{
    [MaxLength(5)]
    public required string Key { get; init; }
    
    [MaxLength(10)]
    public required string FiscalYearKey { get; init; }
    public FiscalYear? FiscalYear { get; init; }
    
    [MaxLength(10)]
    public required string AccountingUnitKey { get; init; }
    public AccountingUnit? AccountingUnit { get; init; }

    public List<BudgetPotVersion>? Versions { get; init; }
    public List<Receipt>? Receipts { get; init; }
}
