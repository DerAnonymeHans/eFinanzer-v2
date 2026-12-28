using System.Text;
using eFinanzer.Common.Integrations.Typst;
using eFinanzer.Common.Integrations.Typst.Errors;
using eFinanzer.Tests.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace eFinanzer.Tests.Common.Integrations;

public class TypstRenderClientTests
{
    [Fact]
    public void RestrictEnvironment_SecretsInEnvironment_KeepsOnlyWhatTypstNeeds()
    {
        // Arrange
        var environment = new Dictionary<string, string?>
        {
            ["HOME"] = "/root",
            ["temp"] = "/tmp",
            ["ReceiptSigning__PrivateKey"] = "secret",
            ["PdfSeal__Certificate"] = "secret",
            ["ConnectionStrings__Database"] = "secret",
            ["KeycloakAdmin__ClientSecret"] = "secret",
        };

        // Act
        TypstRenderClient.RestrictEnvironment(environment);

        // Assert
        Assert.Equal(["HOME", "temp"], environment.Keys.Order());
    }

    /// <summary>
    /// Needs the Typst CLI on the PATH or at TYPST_PATH, skipped otherwise
    /// </summary>
    private static async Task<Result<byte[]>> Compile(string document)
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "receipt.typ");
        await File.WriteAllTextAsync(path, document, TestContext.Current.CancellationToken);
        using var client = new TypstRenderClient(
            Options.Create(new TypstOptions { ExecutablePath = Environment.GetEnvironmentVariable("TYPST_PATH") ?? "typst" }),
            new FixedTimeProvider(), NullLogger<TypstRenderClient>.Instance);
        try
        {
            return await client.CompilePdf(path, directory.Path, new { Name = "Müller" }, TestContext.Current.CancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            Assert.Skip(exception.Message);
            throw;
        }
    }

    [Fact]
    public async Task CompilePdf_DocumentWithoutDate_IsPdfAWithCurrentDate()
    {
        // Act
        var result = await Compile("""
            #let data = json(bytes(sys.inputs.jsonInput))
            #set document(title: data.name, date: none)
            #assert.eq(data.name, "Müller")
            = Beleg
            """);

        // Assert
        Assert.True(result.IsSuccess, result.Error?.Message);
        var pdf = Encoding.Latin1.GetString(result.Value);
        Assert.Contains("<pdfaid:part>2</pdfaid:part>", pdf);
        Assert.Contains("/CreationDate(D:20261019120000", pdf);
    }

    [Fact]
    public async Task CompilePdf_InvalidDocument_ReturnsDiagnostics()
        => Assert.IsType<TypstCompilationError>((await Compile("#unknown")).Error);
}
