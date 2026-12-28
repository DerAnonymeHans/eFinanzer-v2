namespace eFinanzer.Common.Models;

/// <summary>
/// Place for one signature on a document, with the roles in the accounting unit allowed to sign it
/// </summary>
public record ReceiptSignatureSlot(ReceiptDocumentType DocumentType, string SignatureType, AccountingUnitRole[] Roles)
{
    public const string FinanceOfficer = "finance-officer";
    public const string SecondFinanceAuthorizedUser = "second-finance-authorized-user";

    public static readonly IReadOnlyList<ReceiptSignatureSlot> All =
    [
        new(ReceiptDocumentType.Receipt, FinanceOfficer, [AccountingUnitRole.FinanceOfficer]),
        new(ReceiptDocumentType.Receipt, SecondFinanceAuthorizedUser,
            [AccountingUnitRole.FinanceOfficer, AccountingUnitRole.Treasurer, AccountingUnitRole.FinanceAuthorizedUser]),
        new(ReceiptDocumentType.CashPaymentOrder, FinanceOfficer, [AccountingUnitRole.FinanceOfficer]),
    ];

    /// <summary>
    /// Null if the document has no such slot
    /// </summary>
    public static ReceiptSignatureSlot? Find(ReceiptDocumentType documentType, string? signatureType)
        => All.FirstOrDefault(x => x.DocumentType == documentType && x.SignatureType == signatureType);

    /// <summary>
    /// Slots of the documents a receipt has. Only cash receipts have a cash payment order.
    /// </summary>
    public static IEnumerable<ReceiptSignatureSlot> GetFor(PaymentType paymentType)
        => All.Where(x => x.DocumentType != ReceiptDocumentType.CashPaymentOrder || paymentType == PaymentType.Cash);
}
