using eFinanzer.Common.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Models;

public record SignReceiptCommand
{
    public required string AccountingUnitKey { get; init; }
    public required string FiscalYearKey { get; init; }
    public required string Number { get; init; }
    public required ReceiptDocumentType DocumentType { get; init; }
    /// <summary>
    /// Slot of the document, see <see cref="ReceiptSignatureSlot"/>
    /// </summary>
    public required string SignatureType { get; init; }
    /// <summary>
    /// Value when the receipt was loaded, signing is rejected if it changed since then
    /// </summary>
    public required DateTimeOffset UpdatedAt { get; init; }
    public required string UserId { get; init; }
    public required string UserName { get; init; }
    /// <summary>
    /// Roles of the user in the accounting unit
    /// </summary>
    public required AccountingUnitRole[] UserRoles { get; init; }
}
