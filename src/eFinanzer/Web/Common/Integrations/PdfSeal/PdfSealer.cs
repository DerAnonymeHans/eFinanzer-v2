using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using eFinanzer.Common.Integrations.PdfSeal.Errors;
using Microsoft.Extensions.Options;
using SimpleSign.Core.Signing;
using SimpleSign.PAdES;
using SimpleSign.PAdES.Signing;

namespace eFinanzer.Common.Integrations.PdfSeal;

public interface IPdfSealer
{
    /// <summary>
    /// Whether a seal certificate is configured. It may still be unusable, <see cref="Seal"/> fails then.
    /// </summary>
    bool IsConfigured { get; }

    /// <summary>
    /// Adds an invisible PAdES B-B signature of eFinanzer to the PDF, with the time of the server
    /// </summary>
    /// <param name="reason">Shown by PDF viewers in the details of the seal</param>
    /// <returns>The sealed PDF, a <see cref="PdfSealConfigurationError"/> or a <see cref="PdfSealError"/></returns>
    Task<Result<byte[]>> Seal(byte[] pdf, string? reason, CancellationToken ct);

    /// <summary>
    /// Checks whether the file is exactly as eFinanzer sealed it, with the current or a former certificate
    /// </summary>
    /// <returns>The outcome or a <see cref="PdfSealConfigurationError"/> if no certificate is known</returns>
    Result<PdfSealValidation> Validate(byte[] pdf);
}


/// <summary>
/// Seals with SimpleSign. A singleton, so the certificate is only loaded once.
/// </summary>
public sealed class PdfSealer : IPdfSealer, IDisposable
{
    private const string SignerName = "eFinanzer";

    private readonly ILogger<PdfSealer> _logger;
    private readonly X509Certificate2Collection _certificates = [];
    private readonly X509Certificate2? _sealCertificate;
    private readonly HashSet<string> _knownThumbprints = [];
    private readonly string? _configurationProblem;

    public bool IsConfigured { get; }

    public PdfSealer(IOptions<PdfSealOptions> options, ILogger<PdfSealer> logger)
    {
        _logger = logger;
        foreach (var value in options.Value.FormerCertificates)
        {
            try
            {
                using var certificate = X509CertificateLoader.LoadCertificate(Convert.FromBase64String(value));
                _knownThumbprints.Add(GetThumbprint(certificate));
            }
            catch (Exception exception) when (exception is FormatException or CryptographicException)
            {
                logger.LogError("Ignoring the invalid former seal certificate {Certificate}", value);
            }
        }

        IsConfigured = !string.IsNullOrWhiteSpace(options.Value.Certificate);
        if (!IsConfigured)
        {
            _configurationProblem = $"'{PdfSealOptions.CertificatePath}' is not configured";
            return;
        }

        try
        {
            // macOS can't keep keys in memory only
            var flags = OperatingSystem.IsMacOS() ? X509KeyStorageFlags.DefaultKeySet : X509KeyStorageFlags.EphemeralKeySet;
            _certificates = X509CertificateLoader.LoadPkcs12Collection(
                Convert.FromBase64String(options.Value.Certificate!), "", flags);
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException)
        {
            _configurationProblem = $"'{PdfSealOptions.CertificatePath}' is not a Base64 encoded PKCS#12 file without password";
            return;
        }

        var withKey = _certificates.Where(x => x.HasPrivateKey).ToList();
        if (withKey.Count != 1)
        {
            _configurationProblem = $"'{PdfSealOptions.CertificatePath}' must contain exactly one certificate with a private key";
            return;
        }

        _sealCertificate = withKey[0];
        _knownThumbprints.Add(GetThumbprint(_sealCertificate));
    }

    public async Task<Result<byte[]>> Seal(byte[] pdf, string? reason, CancellationToken ct)
    {
        if (_configurationProblem is not null)
        {
            _logger.LogError("Sealing a PDF is not possible: {Reason}", _configurationProblem);
            return new PdfSealConfigurationError(_configurationProblem);
        }

        try
        {
            return await PadesSigner.Document(pdf)
                .WithCertificate(_sealCertificate!, _certificates.Where(x => x != _sealCertificate).ToList())
                .WithFieldOptions(new SignatureFieldOptions { SignerName = SignerName, Reason = reason })
                .WithPdfAPreservation()
                .WithLogger(_logger)
                .WithLevel(AdesBaselineProfile.Basic())
                .SignAsync(ct);
        }
        // Whatever the library throws, the PDF must not be returned without a seal
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(exception, "Sealing a PDF failed");
            return ToError(exception);
        }
    }

    public Result<PdfSealValidation> Validate(byte[] pdf)
    {
        if (_knownThumbprints.Count == 0)
        {
            _logger.LogError("Validating a PDF is not possible: {Reason}", _configurationProblem);
            return new PdfSealConfigurationError(_configurationProblem!);
        }

        return PdfSealReader.Validate(pdf, x => _knownThumbprints.Contains(GetThumbprint(x)));
    }

    private static string GetThumbprint(X509Certificate2 certificate) => certificate.GetCertHashString(HashAlgorithmName.SHA256);

    private static Error ToError(Exception exception) => exception is not SigningException signingException
        ? new PdfSealError(exception.Message)
        : signingException.Reason switch
        {
            SigningErrorReason.CertificateExpired or SigningErrorReason.CertificateNotCurrentlyValid
                or SigningErrorReason.ChainCertificateNotValid or SigningErrorReason.KeyUsageNotPermitted
                or SigningErrorReason.AlgorithmNotPermitted or SigningErrorReason.KeyTooWeak
                => new PdfSealConfigurationError(exception.Message),
            _ => new PdfSealError(exception.Message),
        };

    public void Dispose()
    {
        foreach (var certificate in _certificates)
            certificate.Dispose();
    }
}
