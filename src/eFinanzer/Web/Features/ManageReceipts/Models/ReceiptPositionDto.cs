using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;

namespace eFinanzer.Features.ManageReceipts.Models;

public record ReceiptPositionDto
{
    /// <summary>
    /// Identifies the position when updating its receipt
    /// </summary>
    public required int Id { get; init; }
    public required string Description { get; init; }
    public string? Comment { get; init; }
    public required decimal Amount { get; init; }
    public required decimal DepositAmount { get; init; }
    public required ReceiptPositionState State { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; init; }

    public required ReceiptFileDto[] Files { get; init; }

    public static ReceiptPositionDto FromEntity(ReceiptPosition position) => new()
    {
        Id = position.Id,
        Description = position.Description,
        Comment = position.Comment,
        Amount = position.Amount,
        DepositAmount = position.DepositAmount,
        State = position.State,
        CreatedAt = position.CreatedAt,
        UpdatedAt = position.UpdatedAt,
        Files = position.Files!
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Select(ReceiptFileDto.FromEntity)
            .ToArray(),
    };
}
