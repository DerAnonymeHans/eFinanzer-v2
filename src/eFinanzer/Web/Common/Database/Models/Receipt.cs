using System.ComponentModel.DataAnnotations;

namespace eFinanzer.Common.Database.Models;

public record ReceiptReceiver
{
    public string Name { get; set; }
    public string? IBAN { get; set; }
    public string? Addressline1 { get; set; }
    public string? Addressline2 { get; set; }
}

public record Receipt
{
    public int Id { get; init; }

    public DateOnly ReceiptAt { get; set; }

    public DateOnly ReceiptCreated { get; init; }

    public string CreatorEmail { get; init; }

    public string Description { get; set; }

    public ReceiptReceiver? Receiver { get; set; }

    public required int BudgetPotId { get; set; }
    public BudgetPot? BudgetPot { get; set; }

    [MaxLength(10)]
    public required string AccountingUnitKey { get; init; }
    public AccountingUnit? AccountingUnit { get; init; }

    [MaxLength(10)]
    public required string FiscalYearKey { get; init; }
    public FiscalYear? FiscalYear { get; init; }
}
