namespace eFinanzer.Common.Models;

/// <summary>
/// The kinds of PDF documents generated for a receipt, each with its own templates
/// </summary>
public enum ReceiptDocumentType
{
    /// <summary>
    /// Beleg
    /// </summary>
    Receipt,

    /// <summary>
    /// Kassenanordnung
    /// </summary>
    CashPaymentOrder
}
