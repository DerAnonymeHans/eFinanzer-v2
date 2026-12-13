using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Common.Database.Models;

public record BudgetPotVersion
{
    public int Id { get; init; }
    
    [MaxLength(5)]
    public required string BudgetPotKey { get; init; }
    
    [MaxLength(10)]
    public required string FiscalYearKey { get; init; }
    public FiscalYear? FiscalYear { get; init; }
    
    [MaxLength(10)]
    public required string AccountingUnitKey { get; init; }
    public AccountingUnit? AccountingUnit { get; init; }
    
    public BudgetPot? BudgetPot { get; init; }
    
    [Length(0, 150)]
    public required string Name { get; init; }
    
    public string? Description { get; init; }

    /// <summary>
    /// Planned income or expenditure, depending on the type of the pot. Counted
    /// positive on both sides.
    /// </summary>
    public decimal Amount { get; init; }

    public required int BudgetGroupId { get; init; }
    public BudgetGroup? BudgetGroup { get; init; }
}
