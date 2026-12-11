using eFinanzer.Common.Database.Models;

namespace eFinanzer.Features.ManageReceipts.Models;

/// <summary>
/// Who receives or pays the money of a receipt
/// </summary>
public record ReceiptReceiverDto
{
    public required string Name { get; init; }
    public string? Iban { get; init; }
    public string? Addressline1 { get; init; }
    public string? Addressline2 { get; init; }

    public static ReceiptReceiverDto? FromEntity(ReceiptReceiver? receiver) => receiver is null
        ? null
        : new ReceiptReceiverDto
        {
            Name = receiver.Name,
            Iban = receiver.Iban,
            Addressline1 = receiver.Addressline1,
            Addressline2 = receiver.Addressline2,
        };

    /// <summary>
    /// Trims the fields and stores the IBAN without spaces, so searches and comparisons do not depend on the formatting
    /// </summary>
    public ReceiptReceiver ToEntity() => new()
    {
        Name = Name.Trim(),
        Iban = ReceiptValidation.NormalizeIban(Iban),
        Addressline1 = string.IsNullOrWhiteSpace(Addressline1) ? null : Addressline1.Trim(),
        Addressline2 = string.IsNullOrWhiteSpace(Addressline2) ? null : Addressline2.Trim(),
    };
}
