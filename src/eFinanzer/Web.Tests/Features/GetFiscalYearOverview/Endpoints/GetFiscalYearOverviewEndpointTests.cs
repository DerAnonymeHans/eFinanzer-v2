using System.Net;
using eFinanzer.Common.Integrations.Keycloak.Constants;
using eFinanzer.Common.Models;
using eFinanzer.Tests.Infrastructure;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.GetFiscalYearOverview.Endpoints;

/// <summary>
/// The tasks are covered by their own tests, these only cover what the endpoints add: authorization and the mapping
/// to HTTP
/// </summary>
public class GetFiscalYearOverviewEndpointTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string TotalAmountsUrl = "/api/get-fiscal-year-overview/get-total-amounts";

    private readonly EFinanzerApiFactory _factory = new(database);

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await SeedFiscalYears(Context, TestContext.Current.CancellationToken);
    }

    public override async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await base.DisposeAsync();
    }

    [Fact]
    public async Task GetTotalAmounts_AnonymousUser_ReturnsUnauthorized()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await client.GetAsync($"{TotalAmountsUrl}?accountingUnitKey=fsr&fiscalYearKey=2026",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    public static TheoryData<string> Viewers =>
    [
        KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.FinanceReviewer),
        KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.FinanceAdministrator),
        KeycloakGroups.GetAccountingUnitRoleGroup("fsr", AccountingUnitRole.FinanceAuthorizedUser),
        KeycloakGroups.GetAccountingUnitRoleGroup("fsr", AccountingUnitRole.Treasurer),
    ];

    [Theory]
    [MemberData(nameof(Viewers))]
    public async Task GetTotalAmounts_Viewer_ReturnsOk(string groupPath)
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(groupPath);

        // Act
        var response = await client.GetAsync($"{TotalAmountsUrl}?accountingUnitKey=fsr&fiscalYearKey=2026",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetTotalAmounts_UserOfOtherAccountingUnit_ReturnsForbidden()
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(KeycloakGroups.GetAccountingUnitRoleGroup("stura", AccountingUnitRole.Treasurer));

        // Act
        var response = await client.GetAsync($"{TotalAmountsUrl}?accountingUnitKey=fsr&fiscalYearKey=2026",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetTotalAmounts_UnknownFiscalYear_ReturnsNotFound()
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.FinanceAdministrator));

        // Act
        var response = await client.GetAsync($"{TotalAmountsUrl}?accountingUnitKey=fsr&fiscalYearKey=1999",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
