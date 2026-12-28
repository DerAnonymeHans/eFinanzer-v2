namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptDocuments.Models;

/// <param name="Content">The PDF</param>
/// <param name="FileName">Suggested download name, e.g. <c>fsr-2026-A1B-receipt.pdf</c></param>
/// <param name="TemplatePath">Template that was rendered, relative to the file storage</param>
public record RenderedReceiptDocument(byte[] Content, string FileName, string TemplatePath);
