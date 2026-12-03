namespace eFinanzer.Common.Database.Models;

public record ReceiptPosition
{
    public int Id { get; init; }

    public required int ReceiptId { get; init; }
    public Receipt? Receipt { get; init; }

    public decimal Amount { get; set; }

    public decimal DepositAmount { get; set; }

    public string Description { get; set; }
}
