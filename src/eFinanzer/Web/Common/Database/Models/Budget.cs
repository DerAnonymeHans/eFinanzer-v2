using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Common.Database.Models;

[Index(nameof(Key), nameof(AccountingUnitKey), nameof(FiscalYearKey), IsUnique = true)]
public record Budget
{
    public int Id { get; init; }
    
    [MaxLength(10)]
    public required string Key { get; init; }
    
    public decimal ExpectedAmount { get; set; }
    
    [Length(0, 50)]
    public string? Title { get; set; }
    public string? Description { get; set; }
    
    public required string CreatorId { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    
    public string? ApprovalComment { get; set; }
    public string? SetApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    
    public DateOnly? ValidFrom { get; set; }

    [MaxLength(10)]
    public required string AccountingUnitKey { get; init; }
    public AccountingUnit? AccountingUnit { get; init; }

    [MaxLength(10)]
    public required string FiscalYearKey { get; init; }
    public FiscalYear? FiscalYear { get; init; }

    public List<BudgetGroup>? Groups { get; init; }
};
