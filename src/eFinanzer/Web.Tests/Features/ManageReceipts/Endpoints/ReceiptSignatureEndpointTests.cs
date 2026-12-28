using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using eFinanzer.Common.Integrations.Keycloak.Constants;
using eFinanzer.Common.Models;
using eFinanzer.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageReceipts.Endpoints;

/// <summary>
/// The tasks are covered by their own tests, these only cover authorization and the mapping to HTTP
/// </summary>
public class ReceiptSignatureEndpointTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string BaseUrl = "/api/manage-receipts";
    private const string Query = "accountingUnitKey=fsr&fiscalYearKey=2026&number=A1B";
    private const string ReceiptUpdatedAt = "2026-03-01T12:00:00+00:00";

    private static readonly string FsrOfficer = KeycloakGroups.GetAccountingUnitRoleGroup("fsr", AccountingUnitRole.FinanceOfficer);
    private static readonly string FsrTreasurer = KeycloakGroups.GetAccountingUnitRoleGroup("fsr", AccountingUnitRole.Treasurer);
    private static readonly string FsrAuthorizedUser = KeycloakGroups.GetAccountingUnitRoleGroup("fsr", AccountingUnitRole.FinanceAuthorizedUser);
    private static readonly string HeadFinanceOfficer = KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.HeadFinanceOfficer);

    private readonly EFinanzerApiFactory _factory = new(database);

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        var budgetPots = await SeedFiscalYears(Context, TestContext.Current.CancellationToken);
        Context.Receipts.Add(Receipt("A1B", budgetPots.Fsr2026));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public override async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await base.DisposeAsync();
    }

    private static Task<HttpResponseMessage> Sign(HttpClient client, string documentType = "Receipt",
        string signatureType = "finance-officer", string updatedAt = ReceiptUpdatedAt)
        => client.PostAsJsonAsync($"{BaseUrl}/sign-receipt?{Query}", new { documentType, signatureType, updatedAt },
            TestContext.Current.CancellationToken);

    private static Task<HttpResponseMessage> Withdraw(HttpClient client)
        => client.PostAsJsonAsync($"{BaseUrl}/withdraw-receipt-signature?{Query}", new { documentType = "Receipt", signatureType = "finance-officer" },
            TestContext.Current.CancellationToken);

    private static Task<HttpResponseMessage> List(HttpClient client)
        => client.GetAsync($"{BaseUrl}/list-receipt-signatures?{Query}", TestContext.Current.CancellationToken);

    private HttpClient CreateClient(string username, params string[] groups)
    {
        var client = _factory.CreateAuthorizedClient(groups);
        client.DefaultRequestHeaders.Add(TestAuthHandler.UsernameHeader, username);
        return client;
    }

    public static TheoryData<string, string, string, bool> RolesAndSlots
    {
        get
        {
            var groups = Enum.GetValues<AccountingUnitRole>()
                .SelectMany(x => new[] { KeycloakGroups.GetAccountingUnitRoleGroup("fsr", x), KeycloakGroups.GetAccountingUnitRoleGroup("stura", x) })
                .Concat(Enum.GetValues<AdministrationRole>().Select(KeycloakGroups.GetAdministrationRoleGroup));
            (string DocumentType, string SignatureType, string[] Groups)[] slots =
            [
                ("Receipt", "finance-officer", [FsrOfficer]),
                ("Receipt", "second-finance-authorized-user", [FsrOfficer, FsrTreasurer, FsrAuthorizedUser]),
                ("CashPaymentOrder", "finance-officer", [FsrOfficer]),
            ];
            return new TheoryData<string, string, string, bool>(
                from slot in slots
                from groupPath in groups
                select (slot.DocumentType, slot.SignatureType, groupPath, slot.Groups.Contains(groupPath)));
        }
    }

    [Theory]
    [MemberData(nameof(RolesAndSlots))]
    public async Task Sign_EveryRoleOnEverySlot_IsOnlyAllowedForItsRoles(string documentType, string signatureType,
        string groupPath, bool isAllowed)
    {
        // Act
        var response = await Sign(_factory.CreateAuthorizedClient(groupPath), documentType, signatureType);

        // Assert
        Assert.Equal(isAllowed ? HttpStatusCode.NoContent : HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(isAllowed ? 1 : 0, await Context.ReceiptSignatures.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Endpoints_Anonymous_ReturnUnauthorized()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act & Assert
        Assert.Equal(HttpStatusCode.Unauthorized, (await Sign(client)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Withdraw(client)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await List(client)).StatusCode);
    }

    [Fact]
    public async Task Sign_AdministratorWithRoleInAccountingUnit_StoresUserFromToken()
    {
        // Arrange
        var client = CreateClient("carol", HeadFinanceOfficer, FsrOfficer);
        client.DefaultRequestHeaders.Add(TestAuthHandler.NameHeader, "Carol Test");

        // Act
        var response = await Sign(client);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var stored = await Context.ReceiptSignatures.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(("carol", "Carol Test"), (stored.UserId, stored.UserName));
        Assert.Equal(["FinanceOfficer"], stored.UserRoles);
    }

    [Fact]
    public async Task SignListAndWithdraw_MapErrors()
    {
        // Arrange
        var carol = CreateClient("carol", FsrOfficer);
        var dave = CreateClient("dave", FsrOfficer);

        // Act
        var unknownSlot = await Sign(carol, "CashPaymentOrder", "second-finance-authorized-user");
        var changed = await Sign(carol, updatedAt: "2026-02-01T12:00:00+00:00");
        var signed = await Sign(carol);
        var signedTwice = await Sign(carol, signatureType: "second-finance-authorized-user");
        var slotTaken = await Sign(dave);
        var list = await List(CreateClient("erin", FsrAuthorizedUser));
        var othersWithdraw = await Withdraw(dave);
        var withdraw = await Withdraw(carol);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, unknownSlot.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, signed.StatusCode);
        foreach (var (response, type) in new[]
                 {
                     (changed, "ReceiptChangedError"), (signedTwice, "DocumentAlreadySignedError"), (slotTaken, "SignatureSlotTakenError"),
                 })
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var error = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
            Assert.Equal(type, error.GetProperty("type").GetString());
        }

        var signature = (await list.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken))
            .EnumerateArray().Single();
        // The username, as the token contains no name
        Assert.Equal("carol", signature.GetProperty("userName").GetString());
        Assert.Equal("Receipt", signature.GetProperty("documentType").GetString());
        Assert.True(signature.GetProperty("isValid").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, othersWithdraw.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, withdraw.StatusCode);
    }

    [Fact]
    public async Task Sign_NoKeyConfigured_OnlySigningFails()
    {
        // Arrange
        await using var factory = _factory.WithWebHostBuilder(x => x.UseSetting("ReceiptSigning:PrivateKey", ""));
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.GroupsHeader, FsrOfficer);

        // Act
        var sign = await Sign(client);
        var list = await List(client);

        // Assert
        Assert.Equal(HttpStatusCode.InternalServerError, sign.StatusCode);
        Assert.Contains("ReceiptSigningKeyError", await sign.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
    }

    [Fact]
    public async Task ListAndWithdraw_OtherAccountingUnit_ReturnForbidden()
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(KeycloakGroups.GetAccountingUnitRoleGroup("stura", AccountingUnitRole.FinanceOfficer));

        // Act & Assert
        Assert.Equal(HttpStatusCode.Forbidden, (await List(client)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Withdraw(client)).StatusCode);
    }
}
