using System.Net;
using System.Net.Http.Json;
using eFinanzer.Common.Integrations.Keycloak.Constants;
using eFinanzer.Common.Integrations.Typst;
using eFinanzer.Common.Integrations.Typst.Errors;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptDocuments.Models;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates;
using eFinanzer.Tests.Infrastructure;
using NSubstitute;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageReceipts.Endpoints;

/// <summary>
/// The task is covered by its own tests, these only cover what the endpoint adds: authorization, the user passed to
/// the template and the mapping to HTTP
/// </summary>
public class RenderReceiptDocumentEndpointTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Url = "/api/manage-receipts/render-receipt-document";
    private const string Query = "accountingUnitKey=fsr&fiscalYearKey=2026&number=A1B";
    private static readonly byte[] Pdf = "%PDF-1.7"u8.ToArray();

    private static readonly string FinanceReviewer = KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.FinanceReviewer);
    private static readonly string FsrAuthorizedUser = KeycloakGroups.GetAccountingUnitRoleGroup("fsr", AccountingUnitRole.FinanceAuthorizedUser);
    private static readonly string StuRaFinanceOfficer = KeycloakGroups.GetAccountingUnitRoleGroup("stura", AccountingUnitRole.FinanceOfficer);

    private readonly EFinanzerApiFactory _factory = new(database);

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        var budgetPots = await SeedFiscalYears(Context, TestContext.Current.CancellationToken);
        Context.Receipts.Add(Receipt("A1B", budgetPots.Fsr2026));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        SeedTemplate(ReceiptDocumentType.Receipt);
        SeedTemplate(ReceiptDocumentType.CashPaymentOrder);
        ReturnFromTypst(Pdf);
    }

    public override async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await base.DisposeAsync();
    }

    private void SeedTemplate(ReceiptDocumentType documentType)
    {
        var path = Path.Combine(_factory.FileStorage.Path,
            ManageReceiptTemplatesTask.GetTemplatePath(null, documentType, null));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "= Beleg");
    }

    private void ReturnFromTypst(Result<byte[]> result)
        => _factory.TypstRenderClient
            .CompilePdf(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<ReceiptDocumentInput>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(result));

    [Fact]
    public async Task Render_AnonymousUser_ReturnsUnauthorized()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await client.GetAsync($"{Url}?{Query}&documentType=Receipt", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Render_UserOfOtherAccountingUnit_ReturnsForbidden()
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(StuRaFinanceOfficer);

        // Act
        var response = await client.GetAsync($"{Url}?{Query}&documentType=Receipt", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    public static TheoryData<string, string, string> AllowedRequests => new()
    {
        { FsrAuthorizedUser, "Receipt", "fsr-2026-A1B-receipt.pdf" },
        { FinanceReviewer, "CashPaymentOrder", "fsr-2026-A1B-cash-payment-order.pdf" },
    };

    [Theory]
    [MemberData(nameof(AllowedRequests))]
    public async Task Render_UserWhoMayViewReceipts_ReturnsPdf(string groupPath, string documentType, string fileName)
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(groupPath);

        // Act
        var response = await client.GetAsync($"{Url}?{Query}&documentType={documentType}",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(fileName, response.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.Equal(Pdf, await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Render_ValidRequest_PassesRequestingUserToTemplate()
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(FsrAuthorizedUser);

        // Act
        await client.GetAsync($"{Url}?{Query}&documentType=Receipt", TestContext.Current.CancellationToken);

        // Assert
        await _factory.TypstRenderClient.Received(1).CompilePdf(Arg.Any<string>(), Arg.Any<string>(),
            Arg.Is<ReceiptDocumentInput>(x => x.User.Username == TestAuthHandler.Username && x.Receipt.Number == "A1B"),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("")]
    [InlineData("&documentType=42")]
    [InlineData("&documentType=Unknown")]
    public async Task Render_MissingOrUndefinedDocumentType_ReturnsBadRequest(string documentTypeQuery)
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(FsrAuthorizedUser);

        // Act
        var response = await client.GetAsync($"{Url}?{Query}{documentTypeQuery}", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("accountingUnitKey=fsr&fiscalYearKey=2026&number=ZZZ")]
    [InlineData("accountingUnitKey=fsr&fiscalYearKey=2027&number=A1B")]
    public async Task Render_UnknownReceipt_ReturnsNotFound(string query)
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(FsrAuthorizedUser);

        // Act
        var response = await client.GetAsync($"{Url}?{query}&documentType=Receipt", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Render_NoTemplate_ReturnsNotFound()
    {
        // Arrange
        File.Delete(Path.Combine(_factory.FileStorage.Path,
            ManageReceiptTemplatesTask.GetTemplatePath(null, ReceiptDocumentType.CashPaymentOrder, null)));
        var client = _factory.CreateAuthorizedClient(FsrAuthorizedUser);

        // Act
        var response = await client.GetAsync($"{Url}?{Query}&documentType=CashPaymentOrder",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    public static TheoryData<string, HttpStatusCode> TypstErrors => new()
    {
        { "compilation", HttpStatusCode.UnprocessableEntity },
        { "timeout", HttpStatusCode.InternalServerError },
    };

    [Theory]
    [MemberData(nameof(TypstErrors))]
    public async Task Render_TypstFails_MapsError(string error, HttpStatusCode expected)
    {
        // Arrange
        ReturnFromTypst(error == "compilation"
            ? new TypstCompilationError("receipt.typ", "error: unknown variable")
            : new TypstTimeoutError("receipt.typ", TimeSpan.FromSeconds(30)));
        var client = _factory.CreateAuthorizedClient(FsrAuthorizedUser);

        // Act
        var response = await client.GetAsync($"{Url}?{Query}&documentType=Receipt", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, response.StatusCode);
    }

    /// <summary>
    /// The app runs without a seal certificate, but a signed document is never returned unsealed
    /// </summary>
    [Fact]
    public async Task Render_SignedDocumentWithoutSealCertificate_ReturnsServerError()
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(KeycloakGroups.GetAccountingUnitRoleGroup("fsr", AccountingUnitRole.FinanceOfficer));
        var signResponse = await client.PostAsJsonAsync($"/api/manage-receipts/sign-receipt?{Query}",
            new { documentType = "Receipt", signatureType = "finance-officer", updatedAt = "2026-03-01T12:00:00+00:00" },
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, signResponse.StatusCode);

        // Act
        var signed = await client.GetAsync($"{Url}?{Query}&documentType=Receipt", TestContext.Current.CancellationToken);
        var unsigned = await client.GetAsync($"{Url}?{Query}&documentType=CashPaymentOrder", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.InternalServerError, signed.StatusCode);
        Assert.Contains("PdfSeal:Certificate", await signed.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(HttpStatusCode.OK, unsigned.StatusCode);
    }
}
