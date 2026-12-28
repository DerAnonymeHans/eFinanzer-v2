using System.Security.Cryptography;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace eFinanzer.Tests.Infrastructure;

public static class TestReceiptSigner
{
    /// <summary>
    /// Generated for each test run
    /// </summary>
    public static readonly string PrivateKey = GeneratePrivateKey();

    public static string GeneratePrivateKey()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        return Convert.ToBase64String(key.ExportPkcs8PrivateKey());
    }

    public static string GetPublicKey(string privateKey)
    {
        using var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(Convert.FromBase64String(privateKey), out _);
        return Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
    }

    public static ReceiptSigner Create() => Create(PrivateKey);

    public static ReceiptSigner Create(string? privateKey, params string[] publicKeys)
        => new(Options.Create(new ReceiptSigningOptions { PrivateKey = privateKey, PublicKeys = publicKeys }),
            NullLogger<ReceiptSigner>.Instance);
}
