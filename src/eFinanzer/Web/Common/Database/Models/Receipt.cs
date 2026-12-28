using System.ComponentModel.DataAnnotations;
using eFinanzer.Common.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Common.Database.Models;

/// <summary>
/// Other party of a receipt: the receiver of the money for negative receipts (expenditure), the sender for positive
/// ones (income)
/// </summary>
public record ReceiptCorrespondent
{
    public required string Name { get; set; }
    public string? Iban { get; set; }
    public string? Bank { get; set; }
    public string? Addressline1 { get; set; }
    public string? Addressline2 { get; set; }
}

[Index(nameof(Number), nameof(AccountingUnitKey), nameof(FiscalYearKey), IsUnique = true)]
public record Receipt
{
    public int Id { get; init; }
    
    /// <summary>
    /// Identifies the receipt within its accounting unit and fiscal year, e.g. <c>A1B</c>. Used by the API instead of the id.
    /// </summary>
    [MaxLength(3)]
    public required string Number { get; init; }

    public DateOnly ReceiptAt { get; set; }
    public DateOnly? BookedAt { get; set; }

    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }

    public required string CreatorId { get; init; }

    public required string Purpose { get; set; }
    
    public string? Comment { get; set; }
    
    public PaymentType PaymentType { get; set; }

    public ReceiptType Type { get; set; } = ReceiptType.Standard;

    public ReceiptCorrespondent? Correspondent { get; set; }
    
    public string? ApprovalComment { get; set; }
    
    [MaxLength(5)]
    public required string BudgetPotKey { get; set; }
    public BudgetPot? BudgetPot { get; set; }

    [MaxLength(10)]
    public required string AccountingUnitKey { get; init; }
    public AccountingUnit? AccountingUnit { get; init; }

    [MaxLength(10)]
    public required string FiscalYearKey { get; init; }
    public FiscalYear? FiscalYear { get; init; }

    public List<ReceiptPosition>? Positions { get; init; }

    public List<ReceiptFile>? Files { get; init; }
}
