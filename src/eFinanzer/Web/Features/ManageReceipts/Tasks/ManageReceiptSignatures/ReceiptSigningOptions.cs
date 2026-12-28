namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;

/// <summary>
/// Configuration section <c>ReceiptSigning</c>. All keys are Base64 without line breaks.
/// </summary>
public class ReceiptSigningOptions
{
    public const string SectionName = "ReceiptSigning";
    public const string PrivateKeyPath = $"{SectionName}:{nameof(PrivateKey)}";

    /// <summary>
    /// ECDSA P-384 key as PKCS#8. A secret, without it receipts can't be signed.
    /// </summary>
    public string? PrivateKey { get; set; }

    /// <summary>
    /// Current and all former public keys (SubjectPublicKeyInfo). Never remove one, its signatures become invalid.
    /// </summary>
    public string[] PublicKeys { get; set; } = [];
}
