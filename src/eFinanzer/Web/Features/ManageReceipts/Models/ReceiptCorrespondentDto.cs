using eFinanzer.Common.Database.Models;

namespace eFinanzer.Features.ManageReceipts.Models;

/// <summary>
/// Other party of a receipt: the receiver of the money for negative receipts, the sender for positive ones
/// </summary>
public record ReceiptCorrespondentDto
{
    public required string Name { get; init; }
    public string? Iban { get; init; }
    public string? Bank { get; init; }
    public string? Addressline1 { get; init; }
    public string? Addressline2 { get; init; }

    public static ReceiptCorrespondentDto? FromEntity(ReceiptCorrespondent? correspondent) => correspondent is null
        ? null
        : new ReceiptCorrespondentDto
        {
            Name = correspondent.Name,
            Iban = correspondent.Iban,
            Bank = correspondent.Bank,
            Addressline1 = correspondent.Addressline1,
            Addressline2 = correspondent.Addressline2,
        };

    /// <summary>
    /// Trims the fields and stores the IBAN without spaces, so searches and comparisons do not depend on the formatting
    /// </summary>
    public ReceiptCorrespondent ToEntity() => new()
    {
        Name = Name.Trim(),
        Iban = ReceiptValidation.NormalizeIban(Iban),
        Bank = string.IsNullOrWhiteSpace(Bank) ? null : Bank.Trim(),
        Addressline1 = string.IsNullOrWhiteSpace(Addressline1) ? null : Addressline1.Trim(),
        Addressline2 = string.IsNullOrWhiteSpace(Addressline2) ? null : Addressline2.Trim(),
    };
}
