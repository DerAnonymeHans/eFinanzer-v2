using eFinanzer.Common.Integrations.Typst;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;

namespace eFinanzer.Tests.Common.Integrations;

public class TypstRenderClientTests
{
    [Fact]
    public void ReceiptSigningKeySetting_MatchesOptions()
        => Assert.Equal(ReceiptSigningOptions.PrivateKeyPath, TypstRenderClient.ReceiptSigningKeySetting);

    [Theory]
    [InlineData("ReceiptSigning__PrivateKey")]
    [InlineData("RECEIPTSIGNING__PRIVATEKEY")]
    [InlineData("ReceiptSigning:PrivateKey")]
    public void RemoveSigningKey_KeyInEnvironment_RemovesOnlyIt(string name)
    {
        // Arrange
        var environment = new Dictionary<string, string?> { ["PATH"] = "/bin", [name] = "secret" };

        // Act
        TypstRenderClient.RemoveSigningKey(environment);

        // Assert
        Assert.Equal(["PATH"], environment.Keys);
    }
}
