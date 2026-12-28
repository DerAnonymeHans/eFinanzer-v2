using eFinanzer.Common.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Models;

public record WithdrawReceiptSignatureCommand
{
    public required string AccountingUnitKey { get; init; }
    public required string FiscalYearKey { get; init; }
    public required string Number { get; init; }
    public required ReceiptDocumentType DocumentType { get; init; }
    /// <inheritdoc cref="SignReceiptCommand.SignatureType"/>
    public required string SignatureType { get; init; }
    public required string UserId { get; init; }
}
