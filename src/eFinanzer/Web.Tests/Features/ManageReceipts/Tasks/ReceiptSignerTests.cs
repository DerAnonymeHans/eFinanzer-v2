using System.Security.Cryptography;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Errors;
using eFinanzer.Tests.Infrastructure;

namespace eFinanzer.Tests.Features.ManageReceipts.Tasks;

public class ReceiptSignerTests
{
    private static readonly ReceiptSignature Unsigned = new()
    {
        ReceiptId = 1,
        DocumentType = ReceiptDocumentType.Receipt,
        SignatureType = "finance-officer",
        UserId = "carol",
        UserName = "Carol",
        UserRoles = ["FinanceOfficer", "Treasurer"],
        SignedAt = FixedTimeProvider.DefaultNow.AddTicks(1234567),
        DataHash = new string('a', 64),
        HashVersion = 1,
    };

    [Fact]
    public void Sign_ValidKey_IsValidAndRoundedToMicroseconds()
    {
        // Act
        var signed = TestReceiptSigner.Create().Sign(Unsigned).Value!;

        // Assert
        Assert.True(TestReceiptSigner.Create().Verify(signed));
        Assert.Equal(FixedTimeProvider.DefaultNow.AddTicks(1234560), signed.SignedAt);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(
            Convert.FromBase64String(TestReceiptSigner.GetPublicKey(TestReceiptSigner.PrivateKey)))), signed.KeyId);
    }

    private static readonly Dictionary<string, Func<ReceiptSignature, ReceiptSignature>> Alterations = new()
    {
        ["ReceiptId"] = x => x with { ReceiptId = 2 },
        ["DocumentType"] = x => x with { DocumentType = ReceiptDocumentType.CashPaymentOrder },
        ["SignatureType"] = x => x with { SignatureType = "second-finance-authorized-user" },
        ["UserId"] = x => x with { UserId = "mallory" },
        ["UserName"] = x => x with { UserName = "Mallory" },
        ["UserRoles"] = x => x with { UserRoles = ["FinanceOfficer"] },
        ["SignedAt"] = x => x with { SignedAt = x.SignedAt.AddMicroseconds(1) },
        ["DataHash"] = x => x with { DataHash = new string('b', 64) },
        ["HashVersion"] = x => x with { HashVersion = 2 },
        ["Signature"] = x => x with { Signature = [.. x.Signature[..^1], (byte)(x.Signature[^1] ^ 1)] },
        ["EmptySignature"] = x => x with { Signature = [] },
        ["UnknownKeyId"] = x => x with { KeyId = new string('0', 64) },
    };

    public static TheoryData<string> AlterationNames => new(Alterations.Keys);

    [Theory]
    [MemberData(nameof(AlterationNames))]
    public void Verify_AlteredSignature_IsInvalid(string alteration)
    {
        // Arrange
        var signer = TestReceiptSigner.Create();
        var signed = signer.Sign(Unsigned).Value!;

        // Act & Assert
        Assert.False(signer.Verify(Alterations[alteration](signed)));
    }

    [Fact]
    public void Verify_OtherIdAndRevocation_StaysValid()
    {
        // Arrange
        var signer = TestReceiptSigner.Create();
        var signed = signer.Sign(Unsigned).Value!;

        // Act & Assert
        Assert.True(signer.Verify(signed with { Id = 7, RevokedAt = DateTimeOffset.UnixEpoch, RevokedBy = "dave" }));
    }

    [Fact]
    public void Verify_AfterKeyReplacement_NeedsOldPublicKey()
    {
        // Arrange
        var signed = TestReceiptSigner.Create().Sign(Unsigned).Value!;
        var oldPublicKey = TestReceiptSigner.GetPublicKey(TestReceiptSigner.PrivateKey);
        var newKey = TestReceiptSigner.GeneratePrivateKey();

        // Act & Assert
        Assert.True(TestReceiptSigner.Create(newKey, oldPublicKey).Verify(signed));
        Assert.True(TestReceiptSigner.Create(null, "invalid", oldPublicKey).Verify(signed));
        Assert.False(TestReceiptSigner.Create(newKey).Verify(signed));
    }

    public static TheoryData<string?> UnusableKeys
    {
        get
        {
            using var p256 = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
            return
            [
                null!, "", "not base64!", Convert.ToBase64String([1, 2, 3]),
                Convert.ToBase64String(p256.ExportPkcs8PrivateKey()),
                // Not PKCS#8
                Convert.ToBase64String(p384.ExportECPrivateKey()),
            ];
        }
    }

    [Theory]
    [MemberData(nameof(UnusableKeys), DisableDiscoveryEnumeration = true)]
    public void Sign_WithoutUsableKey_ReturnsError(string? privateKey)
    {
        // Act
        var result = TestReceiptSigner.Create(privateKey).Sign(Unsigned);

        // Assert
        var error = Assert.IsType<ReceiptSigningKeyError>(result.Error);
        Assert.Contains(ReceiptSigningOptions.PrivateKeyPath, error.Message);
    }
}
