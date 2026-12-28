namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles.Models;

/// <param name="Content">Has to be disposed by the caller</param>
public record ReceiptFileContent(Stream Content, string ContentType);
