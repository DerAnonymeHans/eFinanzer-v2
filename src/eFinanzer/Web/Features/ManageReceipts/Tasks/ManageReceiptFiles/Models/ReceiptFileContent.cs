namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles.Models;

/// <param name="Content">Has to be disposed by the caller</param>
/// <param name="FileName">Name for the download</param>
public record ReceiptFileContent(Stream Content, string ContentType, string FileName);
