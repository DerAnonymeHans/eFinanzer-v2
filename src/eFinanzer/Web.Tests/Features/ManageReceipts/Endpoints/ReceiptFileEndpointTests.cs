using System.Net;
using System.Net.Http.Json;
using eFinanzer.Common.Integrations.Keycloak.Constants;
using eFinanzer.Common.Models;
using eFinanzer.Tests.Infrastructure;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageReceipts.Endpoints;

/// <summary>
/// The task is covered by its own tests, these only cover authorization and the mapping to HTTP
/// </summary>
public class ReceiptFileEndpointTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string BaseUrl = "/api/manage-receipts";
    private const string Query = "accountingUnitKey=fsr&fiscalYearKey=2026&number=A1B";
    private static readonly byte[] Pdf = "%PDF-1.7"u8.ToArray();

    private static readonly string FsrTreasurer = KeycloakGroups.GetAccountingUnitRoleGroup("fsr", AccountingUnitRole.Treasurer);
    private static readonly string FsrAuthorizedUser = KeycloakGroups.GetAccountingUnitRoleGroup("fsr", AccountingUnitRole.FinanceAuthorizedUser);
    private static readonly string StuRaFinanceOfficer = KeycloakGroups.GetAccountingUnitRoleGroup("stura", AccountingUnitRole.FinanceOfficer);

    private readonly EFinanzerApiFactory _factory = new(database);
    private BudgetPots _budgetPots = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _budgetPots = await SeedFiscalYears(Context, TestContext.Current.CancellationToken);
        await SeedCurrentBudgets(Context, _budgetPots, TestContext.Current.CancellationToken);
        Context.Receipts.Add(Receipt("A1B", _budgetPots.Fsr2026));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public override async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await base.DisposeAsync();
    }

    private MultipartFormDataContent UpdateForm(object[] files, string updatedAt = "2026-03-01T12:00:00+00:00",
        params (string Name, string FileName, byte[] Content)[] uploads) => JsonFormContent.Create(new
    {
        updatedAt,
        receiptAt = "2026-07-20",
        purpose = "Sommerfest",
        paymentType = "Bank",
        budgetPotKey = _budgetPots.Fsr2026,
        positions = Array.Empty<object>(),
        files,
    }, uploads);

    [Fact]
    public async Task UpdateAndGetFile_Treasurer_Succeed()
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(FsrTreasurer);

        // Act
        var updateResponse = await client.PutAsync($"{BaseUrl}/update-receipt?{Query}",
            UpdateForm([new { content = "file0" }], uploads: ("file0", "scan.pdf", Pdf)), TestContext.Current.CancellationToken);
        // Viewers may download the files too
        var getResponse = await _factory.CreateAuthorizedClient(FsrAuthorizedUser)
            .GetAsync($"{BaseUrl}/get-receipt-file?{Query}&fileName=scan.pdf", TestContext.Current.CancellationToken);
        // Outdated since the first one
        var secondUpdateResponse = await client.PutAsync($"{BaseUrl}/update-receipt?{Query}", UpdateForm([]), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, updateResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        Assert.Equal("application/pdf", getResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal("fsr_2026_A1B_scan.pdf", getResponse.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.Equal(Pdf, await getResponse.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        Assert.Equal(HttpStatusCode.Conflict, secondUpdateResponse.StatusCode);
    }

    [Fact]
    public async Task Update_InvalidForm_IsRejected()
    {
        // Arrange
        var client = _factory.CreateAuthorizedClient(FsrTreasurer);
        Task<HttpResponseMessage> Put(HttpContent content)
            => client.PutAsync($"{BaseUrl}/update-receipt?{Query}", content, TestContext.Current.CancellationToken);

        // Act
        var wrongExtension = await Put(UpdateForm([new { content = "file0" }], uploads: ("file0", "scan.exe", Pdf)));
        // Files must be given, so forgetting them does not delete the existing ones
        var missingProperties = await Put(JsonFormContent.Create(new { purpose = "Sommerfest" }));
        var missingData = await Put(new MultipartFormDataContent { { new StringContent("x"), "other" } });
        var json = await Put(JsonContent.Create(new { purpose = "Sommerfest" }));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, wrongExtension.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missingProperties.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missingData.StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, json.StatusCode);
    }

    [Fact]
    public async Task GetFile_UserWithoutRequiredRole_IsRejected()
    {
        // Arrange
        const string url = $"{BaseUrl}/get-receipt-file?{Query}&fileName=scan.pdf";

        // Act
        var anonymous = await _factory.CreateClient().GetAsync(url, TestContext.Current.CancellationToken);
        var otherUnit = await _factory.CreateAuthorizedClient(StuRaFinanceOfficer).GetAsync(url, TestContext.Current.CancellationToken);
        var viewer = await _factory.CreateAuthorizedClient(FsrAuthorizedUser).GetAsync(url, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, otherUnit.StatusCode);
        // Viewers may load files, this one does not exist
        Assert.Equal(HttpStatusCode.NotFound, viewer.StatusCode);
    }
}
