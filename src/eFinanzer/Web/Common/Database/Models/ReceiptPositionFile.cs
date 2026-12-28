using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Common.Database.Models;

/// <summary>
/// Invoice of a receipt position
/// </summary>
[Index(nameof(ReceiptPositionId), nameof(FileName), IsUnique = true)]
public record ReceiptPositionFile : IStoredFile
{
    public int Id { get; init; }

    public required int ReceiptPositionId { get; init; }
    public ReceiptPosition? ReceiptPosition { get; init; }

    [MaxLength(200)]
    public required string FileName { get; set; }

    public required long SizeInBytes { get; set; }

    [MaxLength(64)]
    public required string Sha256 { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public required string CreatorId { get; set; }
}
