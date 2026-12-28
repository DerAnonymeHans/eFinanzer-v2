namespace eFinanzer.Common.Integrations.PdfSeal;

/// <summary>
/// Configuration section <c>PdfSeal</c>
/// </summary>
public class PdfSealOptions
{
    public const string SectionName = "PdfSeal";
    public const string CertificatePath = $"{SectionName}:{nameof(Certificate)}";

    /// <summary>
    /// PKCS#12 file without password, containing the seal certificate with its private key and the chain up to the
    /// root. Base64 without line breaks. A secret, without it PDFs can't be sealed.
    /// </summary>
    public string? Certificate { get; set; }

    /// <summary>
    /// Replaced certificates without private key (DER), Base64 without line breaks. PDFs sealed with them stay valid.
    /// </summary>
    public string[] FormerCertificates { get; set; } = [];
}
