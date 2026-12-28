using System.Security.Cryptography;
using eFinanzer.Common.Database.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;

/// <summary>
/// Hash of the receipt data a signature covers. Booking dates, position states, file names and metadata are left out,
/// so they can change without revoking signatures.
/// </summary>
public static class ReceiptDataHash
{
    /// <summary>
    /// Increase it when changing the format and keep the old one, so existing signatures stay verifiable
    /// </summary>
    public const int CurrentVersion = 1;

    /// <param name="receipt">With its files, its positions and their files loaded</param>
    /// <param name="version">Null is returned for unknown ones</param>
    public static string? Compute(Receipt receipt, int version) => version switch
    {
        1 => ComputeVersion1(receipt),
        _ => null,
    };

    public static string Compute(Receipt receipt) => Compute(receipt, CurrentVersion)!;

    private static string ComputeVersion1(Receipt receipt)
    {
        var text = new CanonicalText()
            .Add("Number", receipt.Number)
            .Add("AccountingUnitKey", receipt.AccountingUnitKey)
            .Add("FiscalYearKey", receipt.FiscalYearKey)
            .Add("ReceiptAt", receipt.ReceiptAt)
            .Add("Purpose", receipt.Purpose)
            .Add("Comment", EmptyToNull(receipt.Comment))
            .Add("Type", receipt.Type.ToString())
            .Add("PaymentType", receipt.PaymentType.ToString())
            .Add("BudgetPotKey", receipt.BudgetPotKey)
            .Add("CorrespondentName", EmptyToNull(receipt.Correspondent?.Name))
            .Add("CorrespondentIban", EmptyToNull(receipt.Correspondent?.Iban))
            .Add("CorrespondentBank", EmptyToNull(receipt.Correspondent?.Bank))
            .Add("CorrespondentAddressline1", EmptyToNull(receipt.Correspondent?.Addressline1))
            .Add("CorrespondentAddressline2", EmptyToNull(receipt.Correspondent?.Addressline2))
            .Add("ApprovalComment", EmptyToNull(receipt.ApprovalComment));
        AddFiles(receipt.Files!);

        text.Add("Positions", receipt.Positions!.Count);
        // Same order as in GetReceiptDto
        foreach (var position in receipt.Positions.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id))
        {
            text.Add("Description", position.Description)
                .Add("Comment", EmptyToNull(position.Comment))
                .Add("Amount", position.Amount)
                .Add("DepositAmount", position.DepositAmount);
            AddFiles(position.Files!);
        }

        return Convert.ToHexStringLower(SHA256.HashData(text.ToBytes()));

        void AddFiles(IReadOnlyCollection<IStoredFile> files)
        {
            text.Add("Files", files.Count);
            foreach (var hash in files.Select(x => x.Sha256).Order(StringComparer.Ordinal))
                text.Add("File", hash);
        }
    }

    /// <summary>
    /// Clients may send either for an empty field
    /// </summary>
    private static string? EmptyToNull(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
