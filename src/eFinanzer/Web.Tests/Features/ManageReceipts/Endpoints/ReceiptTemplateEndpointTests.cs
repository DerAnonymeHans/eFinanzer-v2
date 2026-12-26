using System.Net;
using System.Net.Http.Headers;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Integrations.Keycloak.Constants;
using eFinanzer.Common.Models;
using eFinanzer.Tests.Infrastructure;

namespace eFinanzer.Tests.Features.ManageReceipts.Endpoints;

/// <summary>
/// The task is covered by its own tests, these only cover what the endpoints add: authorization, which differs between
/// default and accounting unit templates, and the mapping to HTTP
/// </summary>
public class ReceiptTemplateEndpointTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string BaseUrl = "/api/manage-receipts";
    private static readonly byte[] Template = "= Beleg"u8.ToArray();

    private static readonly string FinanceAdministrator = KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.FinanceAdministrator);
    private static readonly string HeadFinanceOfficer = KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.HeadFinanceOfficer);
    private static readonly string FinanceReviewer = KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.FinanceReviewer);
    private static readonly string FsrFinanceOfficer = KeycloakGroups.GetAccountingUnitRoleGroup("fsr", AccountingUnitRole.FinanceOfficer);
    private static readonly string FsrTreasurer = KeycloakGroups.GetAccountingUnitRoleGroup("fsr", AccountingUnitRole.Treasurer);
    private static readonly string FsrAuthorizedUser = KeycloakGroups.GetAccountingUnitRoleGroup("fsr", AccountingUnitRole.FinanceAuthorizedUser);
    private static readonly string StuRaFinanceOfficer = KeycloakGroups.GetAccountingUnitRoleGroup("stura", AccountingUnitRole.FinanceOfficer);

    private readonly EFinanzerApiFactory _factory = new(database);

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Context.AccountingUnits.AddRange(new AccountingUnit { Key = "fsr" }, new AccountingUnit { Key = "stura" });
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Every template the endpoints are called for exists, so delete and get can succeed
        SeedTemplate("defaults", "receipts", "receipt.typ");
        SeedTemplate("accounting-units", "fsr", "receipts", "receipt.income.typ");
    }

    public override async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await base.DisposeAsync();
    }

    private void SeedTemplate(params string[] pathParts)
    {
        var path = Path.Combine([_factory.FileStorage.Path, .. pathParts]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Template);
    }

    private static MultipartFormDataContent Form(byte[] template, string fileName = "template.typ")
    {
        var file = new ByteArrayContent(template);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return new MultipartFormDataContent { { file, "template", fileName } };
    }

    private static HttpRequestMessage CreateRequest(string method, string url) => new(new HttpMethod(method), url)
    {
        Content = method == "PUT" ? Form(Template) : null,
    };

    private const string DefaultQuery = "documentType=Receipt";
    private const string UnitQuery = "accountingUnitKey=fsr&documentType=Receipt&budgetPotType=Income";

    private static readonly (string Method, string Url, HttpStatusCode SuccessStatusCode)[] ManageDefaultEndpoints =
    [
        ("PUT", $"{BaseUrl}/upsert-receipt-template?{DefaultQuery}", HttpStatusCode.NoContent),
        ("DELETE", $"{BaseUrl}/delete-receipt-template?{DefaultQuery}", HttpStatusCode.NoContent),
    ];

    private static readonly (string Method, string Url, HttpStatusCode SuccessStatusCode)[] ManageUnitEndpoints =
    [
        ("PUT", $"{BaseUrl}/upsert-receipt-template?{UnitQuery}", HttpStatusCode.NoContent),
        ("DELETE", $"{BaseUrl}/delete-receipt-template?{UnitQuery}", HttpStatusCode.NoContent),
    ];

    private static readonly (string Method, string Url, HttpStatusCode SuccessStatusCode)[] ViewDefaultEndpoints =
    [
        ("GET", $"{BaseUrl}/get-receipt-template?{DefaultQuery}", HttpStatusCode.OK),
        ("GET", $"{BaseUrl}/list-receipt-templates?{DefaultQuery}", HttpStatusCode.OK),
    ];

    private static readonly (string Method, string Url, HttpStatusCode SuccessStatusCode)[] ViewUnitEndpoints =
    [
        ("GET", $"{BaseUrl}/get-receipt-template?{UnitQuery}", HttpStatusCode.OK),
        ("GET", $"{BaseUrl}/list-receipt-templates?accountingUnitKey=fsr", HttpStatusCode.OK),
    ];

    public static TheoryData<string, string> AllEndpoints => new(
        new[] { ManageDefaultEndpoints, ManageUnitEndpoints, ViewDefaultEndpoints, ViewUnitEndpoints }
            .SelectMany(x => x)
            .Select(x => (x.Method, x.Url)));

    [Theory]
    [MemberData(nameof(AllEndpoints))]
    public async Task Endpoint_AnonymousUser_ReturnsUnauthorized(string method, string url)
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await client.SendAsync(CreateRequest(method, url), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static IEnumerable<(string, string, string)> Combine(
        (string Method, string Url, HttpStatusCode SuccessStatusCode)[] endpoints, params string[] groupPaths)
        => from endpoint in endpoints from groupPath in groupPaths select (endpoint.Method, endpoint.Url, groupPath);

    public static TheoryData<string, string, string> ForbiddenRequests => new(
        Combine(ManageDefaultEndpoints, FsrFinanceOfficer, FinanceReviewer)
            .Concat(Combine(ManageUnitEndpoints, FsrTreasurer, FsrAuthorizedUser, StuRaFinanceOfficer, FinanceReviewer))
            .Concat(Combine(ViewUnitEndpoints, StuRaFinanceOfficer)));

    [Theory]
    [MemberData(nameof(ForbiddenRequests))]
    public async Task Endpoint_UserWithoutRequiredRole_ReturnsForbidden(string method, string url, string groupPath)
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(groupPath);

        // Act
        var response = await client.SendAsync(CreateRequest(method, url), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static IEnumerable<(string, string, HttpStatusCode, string)> CombineAllowed(
        (string Method, string Url, HttpStatusCode SuccessStatusCode)[] endpoints, params string[] groupPaths)
        => from endpoint in endpoints
           from groupPath in groupPaths
           select (endpoint.Method, endpoint.Url, endpoint.SuccessStatusCode, groupPath);

    public static TheoryData<string, string, HttpStatusCode, string> AllowedRequests => new(
        CombineAllowed(ManageDefaultEndpoints, FinanceAdministrator, HeadFinanceOfficer)
            .Concat(CombineAllowed(ManageUnitEndpoints, FinanceAdministrator, HeadFinanceOfficer, FsrFinanceOfficer))
            // Every logged-in user may view the default templates
            .Concat(CombineAllowed(ViewDefaultEndpoints, StuRaFinanceOfficer, FsrAuthorizedUser))
            .Concat(CombineAllowed(ViewUnitEndpoints, FinanceReviewer, FsrAuthorizedUser, FsrFinanceOfficer)));

    [Theory]
    [MemberData(nameof(AllowedRequests))]
    public async Task Endpoint_UserWithRequiredRole_Succeeds(string method, string url, HttpStatusCode expected, string groupPath)
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(groupPath);

        // Act
        var response = await client.SendAsync(CreateRequest(method, url), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task UpsertAndGet_ValidTemplate_ReturnsItAsDownload()
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(FsrFinanceOfficer);
        var template = "= Ausgabe"u8.ToArray();

        // Act
        var upsertResponse = await client.PutAsync($"{BaseUrl}/upsert-receipt-template?accountingUnitKey=fsr&documentType=CashPaymentOrder&budgetPotType=Expenditure",
            Form(template), TestContext.Current.CancellationToken);
        var getResponse = await client.GetAsync($"{BaseUrl}/get-receipt-template?accountingUnitKey=fsr&documentType=CashPaymentOrder&budgetPotType=Expenditure",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, upsertResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        Assert.Equal("text/plain", getResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal("cash-payment-order.expense.typ", getResponse.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.Equal(template, await getResponse.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("accountingUnitKey=fsr&documentType=Receipt&budgetPotType=42")]
    [InlineData("documentType=Receipt&budgetPotType=42")]
    [InlineData("documentType=42")]
    [InlineData("documentType=Unknown")]
    [InlineData("")]
    public async Task Upsert_MissingOrUndefinedType_ReturnsBadRequest(string query)
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(FinanceAdministrator);

        // Act
        var response = await client.PutAsync($"{BaseUrl}/upsert-receipt-template?{query}", Form(Template),
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Upsert_WrongExtension_ReturnsBadRequest()
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(FinanceAdministrator);

        // Act
        var response = await client.PutAsync($"{BaseUrl}/upsert-receipt-template?documentType=Receipt", Form(Template, "template.txt"),
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Get_NoTemplate_ReturnsNotFound()
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(FsrFinanceOfficer);

        // Act
        var response = await client.GetAsync($"{BaseUrl}/get-receipt-template?accountingUnitKey=fsr&documentType=Receipt",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
