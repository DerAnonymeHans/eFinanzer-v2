using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Common.Database.Models;

/// <summary>
/// File attached to a receipt as a whole. Invoices of single positions are <see cref="ReceiptPositionFile"/>s.
/// </summary>
[Index(nameof(ReceiptId), nameof(FileName), IsUnique = true)]
public record ReceiptFile : IStoredFile
{
    public int Id { get; init; }

    public required int ReceiptId { get; init; }
    public Receipt? Receipt { get; init; }

    [MaxLength(200)]
    public required string FileName { get; set; }

    public required long SizeInBytes { get; set; }

    [MaxLength(64)]
    public required string Sha256 { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public required string CreatorId { get; set; }
}
