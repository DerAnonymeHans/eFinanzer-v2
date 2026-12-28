using eFinanzer.Common.Database.Models;

namespace eFinanzer.Features.ManageReceipts.Models;

public record ReceiptFileDto
{
    public required int Id { get; init; }
    public required string FileName { get; init; }
    public required long SizeInBytes { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required string CreatorId { get; init; }

    public static ReceiptFileDto FromEntity(IStoredFile file) => new()
    {
        Id = file.Id,
        FileName = file.FileName,
        SizeInBytes = file.SizeInBytes,
        CreatedAt = file.CreatedAt,
        CreatorId = file.CreatorId,
    };
}
