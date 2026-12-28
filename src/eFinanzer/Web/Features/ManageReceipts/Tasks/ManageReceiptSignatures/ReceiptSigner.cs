using System.Security.Cryptography;
using eFinanzer.Common.Database.Models;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Errors;
using Microsoft.Extensions.Options;

namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;

public interface IReceiptSigner
{
    /// <summary>
    /// Returns the signature with <see cref="ReceiptSignature.Signature"/> and <see cref="ReceiptSignature.KeyId"/>
    /// set, or a <see cref="ReceiptSigningKeyError"/> if no usable key is configured
    /// </summary>
    Result<ReceiptSignature> Sign(ReceiptSignature signature);

    /// <summary>
    /// Whether the signature was made by eFinanzer and not altered since. Does not check the receipt data.
    /// </summary>
    bool Verify(ReceiptSignature signature);
}

/// <summary>
/// Signs with ECDSA P-384 and SHA-384
/// </summary>
public class ReceiptSigner : IReceiptSigner
{
    private const int KeySize = 384;

    private readonly byte[]? _privateKey;
    private readonly string? _keyId;
    private readonly string _keyProblem = "";
    private readonly Dictionary<string, byte[]> _publicKeys = [];

    public ReceiptSigner(IOptions<ReceiptSigningOptions> options, ILogger<ReceiptSigner> logger)
    {
        foreach (var value in options.Value.PublicKeys)
        {
            using var key = ImportKey(value, isPrivate: false);
            if (key is null)
            {
                logger.LogError("Ignoring the invalid receipt signing public key {PublicKey}", value);
                continue;
            }

            var publicKey = key.ExportSubjectPublicKeyInfo();
            _publicKeys[GetKeyId(publicKey)] = publicKey;
        }

        if (string.IsNullOrWhiteSpace(options.Value.PrivateKey))
        {
            _keyProblem = $"'{ReceiptSigningOptions.PrivateKeyPath}' is not configured";
            return;
        }

        using var privateKey = ImportKey(options.Value.PrivateKey, isPrivate: true);
        if (privateKey is null)
        {
            _keyProblem = $"'{ReceiptSigningOptions.PrivateKeyPath}' is not a Base64 encoded PKCS#8 key for ECDSA P-384";
            return;
        }

        _privateKey = privateKey.ExportPkcs8PrivateKey();
        var ownPublicKey = privateKey.ExportSubjectPublicKeyInfo();
        _keyId = GetKeyId(ownPublicKey);
        if (_publicKeys.TryAdd(_keyId, ownPublicKey))
        {
            logger.LogWarning("The public key {PublicKey} of the receipt signing key is missing in '{Setting}'. Its " +
                              "signatures become invalid once the key is replaced.", Convert.ToBase64String(ownPublicKey),
                $"{ReceiptSigningOptions.SectionName}:{nameof(ReceiptSigningOptions.PublicKeys)}");
        }
    }

    public Result<ReceiptSignature> Sign(ReceiptSignature signature)
    {
        if (_privateKey is null)
            return new ReceiptSigningKeyError(_keyProblem);

        // PostgreSQL stores no more than microseconds
        var signedAt = signature.SignedAt.AddTicks(-(signature.SignedAt.Ticks % TimeSpan.TicksPerMicrosecond));
        var unsigned = signature with { SignedAt = signedAt, KeyId = _keyId! };

        // Not shared, as ECDsa is not thread safe
        using var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(_privateKey, out _);
        return unsigned with { Signature = key.SignData(GetSignedContent(unsigned), HashAlgorithmName.SHA384) };
    }

    public bool Verify(ReceiptSignature signature)
    {
        if (!_publicKeys.TryGetValue(signature.KeyId, out var publicKey))
            return false;

        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(publicKey, out _);
        return key.VerifyData(GetSignedContent(signature), signature.Signature, HashAlgorithmName.SHA384);
    }

    /// <summary>
    /// Changing this makes all existing signatures invalid
    /// </summary>
    private static byte[] GetSignedContent(ReceiptSignature signature)
    {
        var text = new CanonicalText()
            .Add("ReceiptId", signature.ReceiptId)
            .Add("DocumentType", signature.DocumentType.ToString())
            .Add("SignatureType", signature.SignatureType)
            .Add("UserId", signature.UserId)
            .Add("UserName", signature.UserName)
            .Add("UserRoles", signature.UserRoles.Length);
        foreach (var role in signature.UserRoles)
            text.Add("UserRole", role);
        return text
            .Add("SignedAt", signature.SignedAt)
            .Add("DataHash", signature.DataHash)
            .Add("HashVersion", signature.HashVersion)
            .Add("KeyId", signature.KeyId)
            .ToBytes();
    }

    private static string GetKeyId(byte[] publicKey) => Convert.ToHexStringLower(SHA256.HashData(publicKey));

    /// <summary>
    /// Null if the value is not a valid key
    /// </summary>
    private static ECDsa? ImportKey(string value, bool isPrivate)
    {
        var key = ECDsa.Create();
        try
        {
            var content = Convert.FromBase64String(value);
            if (isPrivate)
                key.ImportPkcs8PrivateKey(content, out _);
            else
                key.ImportSubjectPublicKeyInfo(content, out _);
            if (key.KeySize == KeySize)
                return key;
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException)
        {
            // Reported by the caller
        }

        key.Dispose();
        return null;
    }
}
