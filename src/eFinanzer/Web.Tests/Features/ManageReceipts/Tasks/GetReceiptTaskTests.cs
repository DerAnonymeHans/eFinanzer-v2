using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Models;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipt;
using eFinanzer.Tests.Infrastructure;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageReceipts.Tasks;

public class GetReceiptTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private BudgetPots _budgetPots = null!;

    private GetReceiptTask MyTask => new(Database.CreateContext());

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _budgetPots = await SeedFiscalYears(Context, TestContext.Current.CancellationToken);
        Context.Receipts.AddRange(
            Receipt("A1B", _budgetPots.Fsr2026, positions: [Position("Bier", -15m), Position("Pfand", 4m, ReceiptPositionState.Planned)]) with
            {
                Description = "Sommerfest",
                Type = ReceiptType.Carryover,
                Receiver = new ReceiptReceiver { Name = "Müller", Iban = "DE89370400440532013000" },
            },
            Receipt("A1B", _budgetPots.Fsr2027, fiscalYearKey: "2027") with { Description = "Anderes Jahr" });
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Get_ExistingReceipt_ReturnsReceiptWithPositions()
    {
        // Act
        var result = await MyTask.Get("fsr", "2026", "A1B", CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var receipt = result.Value;
        Assert.Equal("A1B", receipt.Number);
        Assert.Equal("Sommerfest", receipt.Description);
        Assert.Equal(ReceiptType.Carryover, receipt.Type);
        Assert.Equal("alice", receipt.CreatorId);
        Assert.Equal(_budgetPots.Fsr2026, receipt.BudgetPotKey);
        Assert.Equal(new ReceiptReceiverDto { Name = "Müller", Iban = "DE89370400440532013000" }, receipt.Receiver);
        Assert.Equal(["Bier", "Pfand"], receipt.Positions.Select(x => x.Description));
        Assert.Equal([-15m, 4m], receipt.Positions.Select(x => x.Amount));
    }

    [Fact]
    public async Task Get_LowerCaseNumber_ReturnsReceipt()
    {
        // Act
        var result = await MyTask.Get("fsr", "2027", "a1b", CancellationToken.None);

        // Assert
        Assert.Equal("Anderes Jahr", result.Value?.Description);
    }

    [Theory]
    [InlineData("fsr", "2026", "Z9Z")]
    [InlineData("stura", "2026", "A1B")]
    [InlineData("fsr", "2030", "A1B")]
    public async Task Get_UnknownReceipt_ReturnsNotFound(string accountingUnitKey, string fiscalYearKey, string number)
    {
        // Act
        var result = await MyTask.Get(accountingUnitKey, fiscalYearKey, number, CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(Receipt), $"{accountingUnitKey}/{fiscalYearKey}/{number}"), result.Error);
    }
}
