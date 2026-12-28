namespace eFinanzer.Features.ManageReceipts.Models;

/// <summary>
/// Only an id keeps the file, an id with content replaces it and only a content adds a new file
/// </summary>
public record ReceiptFileInput
{
    public int? Id { get; init; }
    /// <summary>
    /// Name of the form field with the uploaded file
    /// </summary>
    public string? Content { get; init; }
}
