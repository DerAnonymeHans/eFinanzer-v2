using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using eFinanzer.Common.Integrations.Keycloak.Constants;
using eFinanzer.Common.Models;
using eFinanzer.Common.Pagination;
using eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt.Models;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipt.Models;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipts.Models;
using eFinanzer.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageReceipts.Endpoints;

/// <summary>
/// The tasks are covered by their own tests, these only cover what the endpoints add: authorization and the mapping
/// to HTTP
/// </summary>
public class ManageReceiptsEndpointTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string BaseUrl = "/api/manage-receipts";
    private const string ReceiptQuery = "accountingUnitKey=fsr&fiscalYearKey=2026&number=A1B";

    /// <summary>
    /// The API writes enums as strings
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static readonly string FinanceAdministrator = KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.FinanceAdministrator);

    private readonly EFinanzerApiFactory _factory = new(database);
    private BudgetPots _budgetPots = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _budgetPots = await SeedFiscalYears(Context, TestContext.Current.CancellationToken);
        await SeedCurrentBudgets(Context, _budgetPots, TestContext.Current.CancellationToken);
        Context.Receipts.Add(Receipt("A1B", _budgetPots.Fsr2026, positions: [Position("Bier", state: ReceiptPositionState.Payable)]));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public override async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await base.DisposeAsync();
    }

    private enum Access
    {
        View,
        Manage,
    }

    /// <summary>
    /// Every endpoint with the access it requires and the status code it returns for an authorized user
    /// </summary>
    private static readonly (string Method, string Url, Access Access, HttpStatusCode SuccessStatusCode)[] Endpoints =
    [
        ("POST", $"{BaseUrl}/create-receipt", Access.Manage, HttpStatusCode.Created),
        ("GET", $"{BaseUrl}/list-receipts?accountingUnitKey=fsr&fiscalYearKey=2026&pageSize=10", Access.View, HttpStatusCode.OK),
        ("GET", $"{BaseUrl}/get-receipt?{ReceiptQuery}", Access.View, HttpStatusCode.OK),
        ("GET", $"{BaseUrl}/list-receipt-correspondents?accountingUnitKey=fsr&pageSize=10&search=m", Access.View, HttpStatusCode.OK),
        ("PUT", $"{BaseUrl}/update-receipt?{ReceiptQuery}", Access.Manage, HttpStatusCode.NoContent),
        ("DELETE", $"{BaseUrl}/delete-receipt?{ReceiptQuery}", Access.Manage, HttpStatusCode.NoContent),
    ];

    public static TheoryData<string, string> AllEndpoints => new(Endpoints.Select(x => (x.Method, x.Url)));

    private HttpRequestMessage CreateRequest(string method, string url) => new(new HttpMethod(method), url)
    {
        // Valid body for the create and update endpoints, so the request reaches the authorization check
        Content = method switch
        {
            "POST" => JsonFormContent.Create(new
            {
                accountingUnitKey = "fsr",
                fiscalYearKey = "2026",
                receiptAt = "2026-07-20",
                bookedAt = "2026-07-22",
                purpose = "Sommerfest",
                paymentType = "Cash",
                budgetPotKey = _budgetPots.Fsr2026,
                positions = new[] { new { description = "Bier", amount = -15m, state = "Booked" } },
            }),
            "PUT" => JsonFormContent.Create(new
            {
                updatedAt = "2026-03-01T12:00:00+00:00",
                receiptAt = "2026-07-20",
                bookedAt = "2026-07-22",
                purpose = "Sommerfest",
                paymentType = "Bank",
                budgetPotKey = _budgetPots.Fsr2026,
                positions = Array.Empty<object>(),
                files = Array.Empty<object>(),
            }),
            _ => null,
        },
    };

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

    private static readonly string[] Viewers =
    [
        KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.FinanceReviewer),
        KeycloakGroups.GetAccountingUnitRoleGroup("fsr", AccountingUnitRole.FinanceAuthorizedUser),
    ];

    private static readonly string[] Managers =
    [
        KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.HeadFinanceOfficer),
        FinanceAdministrator,
        KeycloakGroups.GetAccountingUnitRoleGroup("fsr", AccountingUnitRole.FinanceOfficer),
        KeycloakGroups.GetAccountingUnitRoleGroup("fsr", AccountingUnitRole.Treasurer),
    ];

    private static readonly string[] Outsiders =
    [
        KeycloakGroups.GetAccountingUnitRoleGroup("stura", AccountingUnitRole.FinanceOfficer),
        KeycloakGroups.GetAccountingUnitRoleGroup("stura", AccountingUnitRole.Treasurer),
    ];

    public static TheoryData<string, string, string> ForbiddenRequests => new(
        (from endpoint in Endpoints
         from groupPath in Outsiders
         select (endpoint.Method, endpoint.Url, groupPath))
        .Concat(
            from endpoint in Endpoints.Where(x => x.Access == Access.Manage)
            from groupPath in Viewers
            select (endpoint.Method, endpoint.Url, groupPath)));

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

    public static TheoryData<string, string, HttpStatusCode, string> AllowedRequests => new(
        (from endpoint in Endpoints
         from groupPath in Managers
         select (endpoint.Method, endpoint.Url, endpoint.SuccessStatusCode, groupPath))
        .Concat(
            from endpoint in Endpoints.Where(x => x.Access == Access.View)
            from groupPath in Viewers
            select (endpoint.Method, endpoint.Url, endpoint.SuccessStatusCode, groupPath)));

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
    public async Task Create_ValidRequest_ReturnsNumberAndStoresCreator()
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(FinanceAdministrator);

        // Act
        var response = await client.SendAsync(CreateRequest("POST", $"{BaseUrl}/create-receipt"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<CreatedReceiptDto>(TestContext.Current.CancellationToken);
        var stored = await Context.Receipts.SingleAsync(x => x.Number == created!.Number, TestContext.Current.CancellationToken);
        Assert.Equal(TestAuthHandler.Username, stored.CreatorId);
    }

    [Fact]
    public async Task Create_TreasurerForOtherUnitInBody_ReturnsForbidden()
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(KeycloakGroups.GetAccountingUnitRoleGroup("fsr", AccountingUnitRole.Treasurer));

        // Act
        var response = await client.PostAsync($"{BaseUrl}/create-receipt", JsonFormContent.Create(new
        {
            accountingUnitKey = "stura",
            fiscalYearKey = "2026",
            receiptAt = "2026-07-20",
            bookedAt = "2026-07-22",
            purpose = "Sommerfest",
            paymentType = "Cash",
            budgetPotKey = _budgetPots.Stura2026,
            positions = Array.Empty<object>(),
        }), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(await Context.Receipts.AnyAsync(x => x.AccountingUnitKey == "stura", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Create_InvalidPosition_ReturnsBadRequest()
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(FinanceAdministrator);

        // Act
        var response = await client.PostAsync($"{BaseUrl}/create-receipt", JsonFormContent.Create(new
        {
            accountingUnitKey = "fsr",
            fiscalYearKey = "2026",
            receiptAt = "2026-07-20",
            bookedAt = "2026-07-22",
            purpose = "Sommerfest",
            paymentType = "Cash",
            budgetPotKey = _budgetPots.Fsr2026,
            positions = new[] { new { description = "", amount = 1m, state = "Planned" } },
        }), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Get_UnknownNumber_ReturnsNotFound()
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(FinanceAdministrator);

        // Act
        var response = await client.GetAsync($"{BaseUrl}/get-receipt?accountingUnitKey=fsr&fiscalYearKey=2026&number=Z9Z",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Get_ExistingReceipt_ReturnsPositions()
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(FinanceAdministrator);

        // Act
        var receipt = await client.GetFromJsonAsync<GetReceiptDto>($"{BaseUrl}/get-receipt?{ReceiptQuery}", JsonOptions,
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("A1B", receipt?.Number);
        Assert.Equal(["Bier"], receipt!.Positions.Select(x => x.Description));
    }

    [Fact]
    public async Task List_FiltersFromQuery_AreApplied()
    {
        // Arrange
        Context.Receipts.Add(Receipt("C2D", _budgetPots.Fsr2026, positions: [Position("Brot", state: ReceiptPositionState.Planned)]) with
        {
            PaymentType = PaymentType.Cash,
        });
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var client = _factory.CreateAuthorizedClient(FinanceAdministrator);

        // Act
        var page = await client.GetFromJsonAsync<Page<GetReceiptListDto>>(
            $"{BaseUrl}/list-receipts?accountingUnitKey=fsr&fiscalYearKey=2026&pageSize=10" +
            "&positionStates=Planned&positionStates=Booked&paymentType=Cash&search=bro&receiptAtFrom=2026-01-01",
            JsonOptions, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["C2D"], page!.Items.Select(x => x.Number));
    }

    [Fact]
    public async Task List_UnknownEnumValueInQuery_ReturnsBadRequest()
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(FinanceAdministrator);

        // Act
        var response = await client.GetAsync(
            $"{BaseUrl}/list-receipts?accountingUnitKey=fsr&fiscalYearKey=2026&pageSize=10&positionStates=42",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task List_MissingFiscalYear_ReturnsBadRequest()
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(FinanceAdministrator);

        // Act
        var response = await client.GetAsync($"{BaseUrl}/list-receipts?accountingUnitKey=fsr&pageSize=10",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
