using System.Security.Cryptography.X509Certificates;
using System.Text;
using eFinanzer.Common.Integrations.PdfSeal;
using eFinanzer.Common.Integrations.PdfSeal.Errors;
using eFinanzer.Tests.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SimpleSign.Core.Validation;
using SimpleSign.PAdES.Validation;

namespace eFinanzer.Tests.Common.Integrations;

public sealed class PdfSealerTests : IDisposable
{
    private const string Reason = "Unterschrieben von Jürgen Łuk (juergen)";

    private readonly X509Certificate2 _selfSigned = TestCertificates.CreateSelfSigned("Test eFinanzer");

    public void Dispose() => _selfSigned.Dispose();

    private static PdfSealer CreateSealer(string? certificate, params string[] formerCertificates)
        => new(Options.Create(new PdfSealOptions { Certificate = certificate, FormerCertificates = formerCertificates }), NullLogger<PdfSealer>.Instance);

    private PdfSealer CreateSealer() => CreateSealer(TestCertificates.ToPkcs12(_selfSigned));

    private static Task<Result<byte[]>> Seal(PdfSealer sealer)
        => sealer.Seal(TestPdf.Empty, Reason, TestContext.Current.CancellationToken);

    /// <summary>
    /// Validates offline, only with what the PDF contains and the trusted root
    /// </summary>
    private static async Task<SignatureValidationResult> Validate(byte[] pdf, X509Certificate2 root)
    {
        var validator = new PdfSignatureValidator(new ValidationOptions
        {
            CheckRevocation = false,
            TrustSystemRoots = false,
            TrustedRoots = [root],
        });
        return Assert.Single(await validator.ValidateAsync(new MemoryStream(pdf), cancellationToken: TestContext.Current.CancellationToken));
    }

    private static async Task AssertValid(byte[] pdf, X509Certificate2 root)
    {
        var result = await Validate(pdf, root);
        Assert.True(result.IsIntegrityValid);
        Assert.True(result.IsSignatureValid);
        Assert.True(result.IsCertificateChainValid);
    }

    [Fact]
    public async Task Seal_SelfSignedCertificate_IsValid()
    {
        // Arrange
        using var sealer = CreateSealer();

        // Act
        var result = await Seal(sealer);

        // Assert
        Assert.True(result.IsSuccess, result.Error?.Message);
        await AssertValid(result.Value, _selfSigned);
        // Appended, the rendered PDF stays as it is
        Assert.Equal(TestPdf.Empty, result.Value[..TestPdf.Empty.Length]);
        Assert.Contains(Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(Reason)), Encoding.Latin1.GetString(result.Value),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Seal_CertificateOfPrivateCa_IsValidWithoutReachingIt()
    {
        // Arrange
        using var root = TestCertificates.CreateRoot("Test CA");
        using var certificate = TestCertificates.Create("Test eFinanzer", root, "http://localhost:9/seal.crl");
        using var sealer = CreateSealer(TestCertificates.ToPkcs12(certificate, root));

        // Act
        var result = await Seal(sealer);

        // Assert
        Assert.True(result.IsSuccess, result.Error?.Message);
        await AssertValid(result.Value, root);
    }

    [Theory]
    [InlineData("595")]
    [InlineData("(eFinanzer)")]
    public async Task Seal_AnyLaterChange_IsDetected(string changed)
    {
        // Arrange
        using var sealer = CreateSealer();
        var pdf = (await Seal(sealer)).Value!;
        var offset = Encoding.Latin1.GetString(pdf).IndexOf(changed, StringComparison.Ordinal);
        Assert.True(offset > 0);

        // Act
        pdf[offset + 1] ^= 1;

        // Assert
        var result = await Validate(pdf, _selfSigned);
        Assert.False(result.IsIntegrityValid && result.IsSignatureValid);
    }

    [Fact]
    public async Task Seal_Concurrently_AllAreValid()
    {
        // Arrange
        using var sealer = CreateSealer();

        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => Seal(sealer))));

        // Assert
        foreach (var result in results)
            await AssertValid(result.Value!, _selfSigned);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("no base64", true)]
    [InlineData("AAAA", true)]
    public async Task Seal_MissingOrInvalidCertificate_Fails(string? certificate, bool isConfigured)
    {
        // Arrange
        using var sealer = CreateSealer(certificate);

        // Act & Assert
        Assert.Equal(isConfigured, sealer.IsConfigured);
        Assert.IsType<PdfSealConfigurationError>((await Seal(sealer)).Error);
    }

    [Fact]
    public async Task Seal_CertificateWithoutPrivateKey_Fails()
    {
        // Arrange
        using var publicOnly = X509CertificateLoader.LoadCertificate(_selfSigned.RawData);
        using var sealer = CreateSealer(TestCertificates.ToPkcs12(publicOnly));

        // Act & Assert
        Assert.IsType<PdfSealConfigurationError>((await Seal(sealer)).Error);
    }

    [Fact]
    public async Task Seal_ExpiredCertificate_Fails()
    {
        // Arrange
        using var expired = TestCertificates.CreateSelfSigned("Expired", DateTimeOffset.UtcNow.AddDays(-1));
        using var sealer = CreateSealer(TestCertificates.ToPkcs12(expired));

        // Act & Assert
        Assert.IsType<PdfSealConfigurationError>((await Seal(sealer)).Error);
    }

    [Fact]
    public async Task Seal_InvalidPdf_Fails()
    {
        // Arrange
        using var sealer = CreateSealer();

        // Act & Assert
        Assert.IsType<PdfSealError>((await sealer.Seal("no PDF"u8.ToArray(), null, TestContext.Current.CancellationToken)).Error);
    }

    private static PdfSealProblem? GetProblem(PdfSealer sealer, byte[] pdf)
    {
        var validation = sealer.Validate(pdf).Value!;
        Assert.Equal(validation.Problem is null, validation.SealedAt is not null);
        return validation.Problem;
    }

    [Fact]
    public async Task Validate_SealedPdf_IsValid()
    {
        // Arrange
        using var sealer = CreateSealer();
        var pdf = (await Seal(sealer)).Value!;

        // Act
        var result = sealer.Validate(pdf).Value!;

        // Assert
        Assert.Null(result.Problem);
        Assert.Equal(DateTimeOffset.UtcNow, result.SealedAt!.Value, TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task Validate_AnyByteChanged_IsInvalid()
    {
        // Arrange
        using var sealer = CreateSealer();
        var pdf = (await Seal(sealer)).Value!;
        // The signature can't sign itself, a few of its labels may be changed without any effect
        var signatureStart = pdf.AsSpan().LastIndexOf("/Contents <"u8) + "/Contents <".Length;
        var signatureEnd = signatureStart + pdf.AsSpan(signatureStart).IndexOf((byte)'>');
        var signatureValue = pdf.AsSpan(0, signatureEnd).LastIndexOfAnyExcept((byte)'0') - 50;

        // Act & Assert
        foreach (var i in Enumerable.Range(0, signatureStart).Append(signatureValue).Concat(Enumerable.Range(signatureEnd, pdf.Length - signatureEnd)))
        {
            pdf[i] ^= 1;
            Assert.True(GetProblem(sealer, pdf) is not null, $"Changing byte {i} is not detected");
            pdf[i] ^= 1;
        }
        Assert.Null(GetProblem(sealer, pdf));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\n3 0 obj\n<< /Type /Page >>\nendobj\n%%EOF\n")]
    [InlineData("/ByteRange [0 1 2 3]")]
    [InlineData("/ByteRange [0 999999999 999999999 999999999]")]
    [InlineData("/ByteRange [0 9999999999 1 1]")]
    public async Task Validate_ContentAppended_IsAltered(string appended)
    {
        // Arrange
        using var sealer = CreateSealer();
        var pdf = (await Seal(sealer)).Value!;

        // Act & Assert
        Assert.Equal(PdfSealProblem.Altered, GetProblem(sealer, [.. pdf, .. Encoding.ASCII.GetBytes(appended)]));
        Assert.Equal(PdfSealProblem.Altered, GetProblem(sealer, pdf[..^1]));
    }

    [Fact]
    public async Task Validate_CertificateOfOthersWithSameName_IsUnknown()
    {
        // Arrange
        using var other = TestCertificates.CreateSelfSigned("Test eFinanzer");
        using var otherSealer = CreateSealer(TestCertificates.ToPkcs12(other));
        using var sealer = CreateSealer();
        var sealedByOther = (await Seal(otherSealer)).Value!;
        var sealedAgain = (await otherSealer.Seal((await Seal(sealer)).Value!, null, TestContext.Current.CancellationToken)).Value!;

        // Act & Assert
        Assert.Equal(PdfSealProblem.UnknownCertificate, GetProblem(sealer, sealedByOther));
        Assert.Equal(PdfSealProblem.UnknownCertificate, GetProblem(sealer, sealedAgain));
    }

    [Theory]
    [InlineData("")]
    [InlineData("no PDF")]
    [InlineData("/ByteRange [0 1 2 3]")]
    public void Validate_NoSealedPdf_IsNotSealed(string content)
    {
        // Arrange
        using var sealer = CreateSealer();

        // Act & Assert
        Assert.Equal(PdfSealProblem.NotSealed, GetProblem(sealer, Encoding.ASCII.GetBytes(content)));
        Assert.Equal(PdfSealProblem.NotSealed, GetProblem(sealer, TestPdf.Empty));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Validate_FormerCertificate_IsValid(bool hasCurrentCertificate)
    {
        // Arrange
        using var former = TestCertificates.CreateSelfSigned("Test eFinanzer");
        using var formerSealer = CreateSealer(TestCertificates.ToPkcs12(former));
        var pdf = (await Seal(formerSealer)).Value!;
        using var sealer = CreateSealer(hasCurrentCertificate ? TestCertificates.ToPkcs12(_selfSigned) : null,
            "no certificate", Convert.ToBase64String(former.RawData));

        // Act & Assert
        Assert.Null(GetProblem(sealer, pdf));
    }

    [Fact]
    public void Validate_NoCertificate_Fails()
    {
        // Arrange
        using var sealer = CreateSealer(null);

        // Act & Assert
        Assert.IsType<PdfSealConfigurationError>(sealer.Validate(TestPdf.Empty).Error);
    }
}
