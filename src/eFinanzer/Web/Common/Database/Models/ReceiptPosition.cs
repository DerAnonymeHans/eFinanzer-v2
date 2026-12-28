using eFinanzer.Common.Models;

namespace eFinanzer.Common.Database.Models;

public record ReceiptPosition
{
    public int Id { get; init; }

    public required int ReceiptId { get; init; }
    public Receipt? Receipt { get; init; }
    
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }

    public decimal Amount { get; set; }

    public decimal DepositAmount { get; set; }

    public required string Description { get; set; }
    public string? Comment { get; set; }
    
    public required ReceiptPositionState State { get; set; }

    public List<ReceiptPositionFile>? Files { get; init; }
}


