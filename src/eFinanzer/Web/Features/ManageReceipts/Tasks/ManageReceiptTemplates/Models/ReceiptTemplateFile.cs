namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates.Models;

/// <param name="Content">The Typst source. The receiver has to dispose it.</param>
/// <param name="FileName">Stored file name, e.g. <c>receipt.income.typ</c></param>
public record ReceiptTemplateFile(Stream Content, string FileName);
