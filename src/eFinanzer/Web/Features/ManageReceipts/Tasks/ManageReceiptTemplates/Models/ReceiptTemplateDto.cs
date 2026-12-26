using eFinanzer.Common.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates.Models;

public record ReceiptTemplateDto
{
    /// <summary>
    /// Null for a default template, which applies to all accounting units
    /// </summary>
    public required string? AccountingUnitKey { get; init; }

    public required ReceiptDocumentType DocumentType { get; init; }

    /// <summary>
    /// The receipts the template is for, or null if it is for income and expenditure receipts
    /// </summary>
    public required BudgetPotType? BudgetPotType { get; init; }

    /// <summary>
    /// Stored file name, e.g. <c>cash-payment-order.income.typ</c>
    /// </summary>
    public required string FileName { get; init; }

    public required long SizeInBytes { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }
}
