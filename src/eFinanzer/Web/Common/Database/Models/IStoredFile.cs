namespace eFinanzer.Common.Database.Models;

public interface IStoredFile
{
    int Id { get; }

    /// <summary>
    /// Unique among all files of the receipt, including the ones of its positions
    /// </summary>
    string FileName { get; set; }

    long SizeInBytes { get; set; }

    DateTimeOffset CreatedAt { get; set; }

    string CreatorId { get; set; }
}
