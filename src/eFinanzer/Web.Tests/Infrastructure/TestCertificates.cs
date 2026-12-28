using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace eFinanzer.Tests.Infrastructure;

/// <summary>
/// Certificates generated for a single test run
/// </summary>
public static class TestCertificates
{
    public static X509Certificate2 CreateRoot(string name)
    {
        using var key = RSA.Create(2048);
        var request = CreateRequest(name, key);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow.AddDays(30));
    }

    public static X509Certificate2 CreateSelfSigned(string name, DateTimeOffset? notAfter = null)
    {
        using var key = RSA.Create(2048);
        var request = CreateRequest(name, key);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-20), notAfter ?? DateTimeOffset.UtcNow.AddDays(20));
    }

    /// <param name="revocationListUrl">Where the issuer publishes its revocation list</param>
    public static X509Certificate2 Create(string name, X509Certificate2 issuer, string revocationListUrl)
    {
        using var key = RSA.Create(2048);
        var request = CreateRequest(name, key);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, true));
        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(issuer, true, false));
        request.CertificateExtensions.Add(CertificateRevocationListBuilder.BuildCrlDistributionPointExtension([revocationListUrl]));
        using var certificate = request.Create(issuer, DateTimeOffset.UtcNow.AddDays(-20), DateTimeOffset.UtcNow.AddDays(20),
            [1, .. RandomNumberGenerator.GetBytes(8)]);
        return certificate.CopyWithPrivateKey(key);
    }

    /// <summary>
    /// PKCS#12 file as Base64, with the private key of the certificate only
    /// </summary>
    public static string ToPkcs12(X509Certificate2 certificate, params X509Certificate2[] chain)
    {
        var collection = new X509Certificate2Collection(certificate);
        foreach (var issuer in chain)
            collection.Add(X509CertificateLoader.LoadCertificate(issuer.RawData));
        return Convert.ToBase64String(collection.Export(X509ContentType.Pkcs12)!);
    }

    private static CertificateRequest CreateRequest(string name, RSA key)
    {
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        return request;
    }
}
