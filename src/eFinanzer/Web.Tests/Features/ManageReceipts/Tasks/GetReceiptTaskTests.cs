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

    private GetReceiptTask MyTask => new(Database.CreateContext(), new FixedTimeProvider());

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _budgetPots = await SeedFiscalYears(Context, TestContext.Current.CancellationToken);
        Context.Receipts.AddRange(
            Receipt("A1B", _budgetPots.Fsr2026, positions: [Position("Bier", -15m), Position("Pfand", 4m, ReceiptPositionState.Planned)]) with
            {
                Purpose = "Sommerfest",
                Comment = "Rechnung folgt",
                ApprovalComment = "Freigegeben",
                BookedAt = new DateOnly(2026, 3, 4),
                Type = ReceiptType.Carryover,
                Correspondent = new ReceiptCorrespondent { Name = "Müller", Iban = "DE89370400440532013000", Bank = "Sparkasse" },
            },
            Receipt("A1B", _budgetPots.Fsr2027, fiscalYearKey: "2027") with { Purpose = "Anderes Jahr" });
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private Budget BudgetWithPot(string key, string potName, DateOnly validFrom, bool approved, int createdDaysAgo,
        bool doReceiptsRequireApproval = false) => new()
    {
        Key = key,
        AccountingUnitKey = "fsr",
        FiscalYearKey = "2026",
        CreatorId = "alice",
        CreatedAt = FixedTimeProvider.DefaultNow.AddDays(-createdDaysAgo),
        ValidFrom = validFrom,
        ApprovedAt = approved ? FixedTimeProvider.DefaultNow : null,
        Groups =
        [
            new BudgetGroup
            {
                Key = "G1",
                Type = BudgetPotType.Expenditure,
                BudgetId = 0,
                PotVersions =
                [
                    new BudgetPotVersion
                    {
                        BudgetPotKey = _budgetPots.Fsr2026, AccountingUnitKey = "fsr", FiscalYearKey = "2026",
                        Name = potName, BudgetGroupId = 0, DoReceiptsRequireApproval = doReceiptsRequireApproval,
                    },
                ],
            },
        ],
    };

    [Fact]
    public async Task Get_PotInCurrentAndNewerDraftBudget_ReturnsNameOfCurrentBudget()
    {
        // Arrange
        Context.Budgets.AddRange(
            BudgetWithPot("HH26", "Büro", new DateOnly(2026, 1, 1), approved: true, createdDaysAgo: 30),
            BudgetWithPot("DRAFT", "Büromaterial", new DateOnly(2026, 11, 1), approved: false, createdDaysAgo: 1));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Get("fsr", "2026", "A1B", CancellationToken.None);

        // Assert
        Assert.Equal(new ReceiptBudgetPotDto { Key = _budgetPots.Fsr2026, Name = "Büro" }, result.Value.BudgetPot);
    }

    [Fact]
    public async Task Get_PotOnlyInDraftBudgets_ReturnsNameOfLatestCreatedBudget()
    {
        // Arrange
        Context.Budgets.AddRange(
            BudgetWithPot("OLD", "Alt", new DateOnly(2026, 1, 1), approved: false, createdDaysAgo: 30),
            BudgetWithPot("NEW", "Neu", new DateOnly(2026, 1, 1), approved: false, createdDaysAgo: 1));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Get("fsr", "2026", "A1B", CancellationToken.None);

        // Assert
        Assert.Equal("Neu", result.Value.BudgetPot.Name);
    }

    [Fact]
    public async Task Get_PotRequiringApprovalOnlyInNewerDraft_UsesCurrentBudget()
    {
        // Arrange
        Context.Budgets.AddRange(
            BudgetWithPot("HH26", "Büro", new DateOnly(2026, 1, 1), approved: true, createdDaysAgo: 30,
                doReceiptsRequireApproval: true),
            BudgetWithPot("DRAFT", "Büro", new DateOnly(2026, 11, 1), approved: false, createdDaysAgo: 1));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Get("fsr", "2026", "A1B", CancellationToken.None);

        // Assert
        Assert.True(result.Value.NeedsApproval);
    }

    [Fact]
    public async Task Get_PotNotRequiringApprovalInCurrentBudget_DoesNotNeedApproval()
    {
        // Arrange
        Context.Budgets.AddRange(
            BudgetWithPot("HH26", "Büro", new DateOnly(2026, 1, 1), approved: true, createdDaysAgo: 30),
            // Only the newer draft requires an approval
            BudgetWithPot("DRAFT", "Büro", new DateOnly(2026, 11, 1), approved: false, createdDaysAgo: 1,
                doReceiptsRequireApproval: true));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Get("fsr", "2026", "A1B", CancellationToken.None);

        // Assert
        Assert.False(result.Value.NeedsApproval);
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
        Assert.Equal("Sommerfest", receipt.Purpose);
        Assert.Equal("Rechnung folgt", receipt.Comment);
        Assert.Equal("Freigegeben", receipt.ApprovalComment);
        Assert.Equal(new DateOnly(2026, 3, 4), receipt.BookedAt);
        Assert.Equal(ReceiptType.Carryover, receipt.Type);
        Assert.Equal("alice", receipt.CreatorId);
        Assert.Equal(_budgetPots.Fsr2026, receipt.BudgetPot.Key);
        // No budget contains the pot
        Assert.Null(receipt.BudgetPot.Name);
        Assert.False(receipt.NeedsApproval);
        Assert.Equal(new ReceiptCorrespondentDto { Name = "Müller", Iban = "DE89370400440532013000", Bank = "Sparkasse" }, receipt.Correspondent);
        Assert.Equal(["Bier", "Pfand"], receipt.Positions.Select(x => x.Description));
        Assert.Equal([-15m, 4m], receipt.Positions.Select(x => x.Amount));
    }

    [Fact]
    public async Task Get_LowerCaseNumber_ReturnsReceipt()
    {
        // Act
        var result = await MyTask.Get("fsr", "2027", "a1b", CancellationToken.None);

        // Assert
        Assert.Equal("Anderes Jahr", result.Value?.Purpose);
        // Not booked yet
        Assert.Null(result.Value?.BookedAt);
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
