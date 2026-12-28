using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;

namespace eFinanzer.Common.Integrations.PdfSeal;

/// <summary>
/// Validates the last signature of a PDF. It has to cover the whole file, so the structure of the PDF doesn't matter
/// and can't be used to hide a change.
/// </summary>
public static partial class PdfSealReader
{
    [GeneratedRegex(@"^/ByteRange\s*\[\s*0\s+(\d{1,9})\s+(\d{1,9})\s+(\d{1,9})\s*\]")]
    private static partial Regex ByteRangeRegex { get; }

    [GeneratedRegex(@"/M\s*\(D:(\d{14})\+00'00'\)")]
    private static partial Regex SealedAtRegex { get; }

    public static PdfSealValidation Validate(byte[] pdf, Func<X509Certificate2, bool> isKnown)
    {
        var byteRangeStart = pdf.AsSpan().LastIndexOf("/ByteRange"u8);
        if (!pdf.AsSpan().StartsWith("%PDF-"u8) || byteRangeStart < 0)
            return new PdfSealValidation(PdfSealProblem.NotSealed, null);

        var altered = new PdfSealValidation(PdfSealProblem.Altered, null);
        var match = ByteRangeRegex.Match(GetText(pdf, byteRangeStart, 100));
        if (!match.Success)
            return altered;

        // The signature is in between, as hexadecimal text in angle brackets
        var start = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var end = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        var length = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
        if (end + length != pdf.Length || start <= byteRangeStart || end - start < 2 || pdf[start] != '<' || pdf[end - 1] != '>')
            return altered;

        try
        {
            var encoded = Convert.FromHexString(Encoding.Latin1.GetString(pdf, start + 1, end - start - 2));
            // Filled up with zeros
            AsnDecoder.ReadEncodedValue(encoded, AsnEncodingRules.BER, out _, out _, out var encodedLength);
            var signature = new SignedCms(new ContentInfo([.. pdf.AsSpan(0, start), .. pdf.AsSpan(end)]), detached: true);
            signature.Decode(encoded.AsSpan(0, encodedLength));
            if (signature.SignerInfos.Count != 1)
                return altered;

            if (signature.SignerInfos[0].Certificate is not { } certificate || !isKnown(certificate))
                return new PdfSealValidation(PdfSealProblem.UnknownCertificate, null);

            // Whether the certificate is trusted was decided above
            signature.CheckSignature(verifySignatureOnly: true);
        }
        catch (Exception exception) when (exception is FormatException or AsnContentException or CryptographicException)
        {
            return altered;
        }

        var sealedAt = SealedAtRegex.Match(GetText(pdf, end, 5000));
        return new PdfSealValidation(null, sealedAt.Success
            ? DateTimeOffset.ParseExact(sealedAt.Groups[1].Value, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal)
            : null);
    }

    private static string GetText(byte[] pdf, int start, int maxLength)
        => Encoding.Latin1.GetString(pdf, start, Math.Min(maxLength, pdf.Length - start));
}
