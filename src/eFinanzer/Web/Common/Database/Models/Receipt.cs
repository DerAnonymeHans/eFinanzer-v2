using System.ComponentModel.DataAnnotations;
using eFinanzer.Common.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Common.Database.Models;

public record ReceiptReceiver
{
    public required string Name { get; set; }
    public string? Iban { get; set; }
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

    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }

    public required string CreatorId { get; init; }

    public string? Description { get; set; }
    
    public PaymentType PaymentType { get; set; }

    public ReceiptType Type { get; set; } = ReceiptType.Standard;

    public ReceiptReceiver? Receiver { get; set; }

    /// <summary>
    /// Null for CarryOver and BudgetInstallment receipts
    /// </summary>
    [MaxLength(5)]
    public string? BudgetPotKey { get; set; }
    public BudgetPot? BudgetPot { get; set; }

    [MaxLength(10)]
    public required string AccountingUnitKey { get; init; }
    public AccountingUnit? AccountingUnit { get; init; }

    [MaxLength(10)]
    public required string FiscalYearKey { get; init; }
    public FiscalYear? FiscalYear { get; init; }

    public List<ReceiptPosition>? Positions { get; init; }
}
