using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using eFinanzer.Common.Integrations.PdfSeal;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptDocuments;
using eFinanzer.Tests.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace eFinanzer.Tests.Features.ManageReceipts.Endpoints;

/// <summary>
/// The validation is covered by the tests of <see cref="PdfSealer"/>
/// </summary>
public class ValidateReceiptDocumentEndpointTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Url = "/api/manage-receipts/validate-receipt-document";

    private readonly EFinanzerApiFactory _factory = new(database);

    public override async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await base.DisposeAsync();
    }

    private static Task<HttpResponseMessage> Upload(HttpClient client, byte[]? content)
    {
        var form = new MultipartFormDataContent { { new StringContent(""), "other" } };
        if (content is not null)
            form.Add(new ByteArrayContent(content), "document", "receipt.pdf");
        return client.PostAsync(Url, form, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Validate_AnonymousUser_ReturnsUnauthorized()
        => Assert.Equal(HttpStatusCode.Unauthorized, (await Upload(_factory.CreateClient(), TestPdf.Empty)).StatusCode);

    [Fact]
    public async Task Validate_LoggedInUser_ReturnsOutcome()
    {
        // Arrange
        using var certificate = TestCertificates.CreateSelfSigned("Test eFinanzer");
        await using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.PostConfigure<PdfSealOptions>(x => x.Certificate = TestCertificates.ToPkcs12(certificate))));
        var client = factory.CreateClient();
        using var authorized = _factory.CreateAuthorizedClient();
        foreach (var header in authorized.DefaultRequestHeaders)
            client.DefaultRequestHeaders.Add(header.Key, header.Value);
        var pdf = (await factory.Services.GetRequiredService<IPdfSealer>().Seal(TestPdf.Empty, null, TestContext.Current.CancellationToken)).Value!;

        // Act
        var valid = await Upload(client, pdf);
        var altered = await Upload(client, [.. pdf, 0]);

        // Assert
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        var outcome = await valid.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.True(outcome.GetProperty("isValid").GetBoolean());
        Assert.Equal(JsonValueKind.Null, outcome.GetProperty("problem").ValueKind);
        Assert.Equal(DateTimeOffset.UtcNow, outcome.GetProperty("sealedAt").GetDateTimeOffset(), TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.OK, altered.StatusCode);
        Assert.Equal("""{"isValid":false,"problem":"Altered","sealedAt":null}""",
            await altered.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Validate_MissingEmptyOrTooLargeFile_ReturnsBadRequest()
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient();

        // Act & Assert
        foreach (var content in new[] { null, [], new byte[ManageReceiptDocumentsTask.MaxUploadSizeInBytes + 1] })
            Assert.Equal(HttpStatusCode.BadRequest, (await Upload(client, content)).StatusCode);
    }

    [Fact]
    public async Task Validate_NoCertificateConfigured_ReturnsServerError()
        => Assert.Equal(HttpStatusCode.InternalServerError, (await Upload(_factory.CreateAuthorizedClient(), TestPdf.Empty)).StatusCode);
}
