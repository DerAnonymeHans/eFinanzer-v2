using eFinanzer.Common.Models;
using eFinanzer.Features.ManageBudgets.Models;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget.Models;
using eFinanzer.Features.ManageBudgets.Tasks.GetBudget;
using eFinanzer.Tests.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageBudgets.Tasks;

public class GetBudgetTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private GetBudgetTask MyTask => new(Database.CreateContext(), new FixedTimeProvider());

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await SeedFiscalYears(Context, TestContext.Current.CancellationToken);

        var created = await new CreateBudgetTask(Database.CreateContext(), new FixedTimeProvider(),
            NullLogger<CreateBudgetTask>.Instance).Create(new CreateBudgetCommand
        {
            AccountingUnitKey = "fsr",
            FiscalYearKey = "2026",
            Key = "HH26",
            CreatorId = "alice",
            ExpectedAmount = 700m,
            Groups =
            [
                new BudgetGroupInput
                {
                    Key = "G1",
                    Pots =
                    [
                        new BudgetPotInput { Key = "SOMM", Name = "Sommerfest", Expenditure = 500m, IsDefault = true },
                        new BudgetPotInput { Key = "P26", Name = "Büro", Expenditure = 200m },
                    ],
                },
            ],
        }, TestContext.Current.CancellationToken);
        Assert.True(created.IsSuccess);
    }

    [Fact]
    public async Task Get_PotsWithReceipts_ReturnsBalancesByState()
    {
        // Arrange
        Context.Receipts.AddRange(
            Receipt("A1A", "SOMM", positions:
            [
                Position("Getränke", -100m, ReceiptPositionState.Planned),
                Position("Essen", -40m, ReceiptPositionState.Payable),
                Position("Deko", -15m, ReceiptPositionState.Completed) with { DepositAmount = -50m },
            ]),
            Receipt("A1B", "SOMM", positions: [Position("Musik", -5m, ReceiptPositionState.Completed)]),
            // Same pot key in another fiscal year does not count
            Receipt("A1C", "SOMM", "fsr", "2027", Position("Andere", -999m)) with
            {
                BudgetPot = BudgetPot("fsr", "2027", "SOMM"),
            });
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Get("fsr", "2026", "HH26", CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var pots = Assert.Single(result.Value.Groups).Pots;
        var sommerfest = Assert.Single(pots, x => x.Key == "SOMM");
        Assert.Equal(-160m, sommerfest.PlannedBalance);
        Assert.Equal(-60m, sommerfest.PayableBalance);
        Assert.Equal(-20m, sommerfest.CompletedBalance);
        Assert.True(sommerfest.IsDefault);

        var buero = Assert.Single(pots, x => x.Key == "P26");
        Assert.Equal(0m, buero.PlannedBalance);
        Assert.Equal(0m, buero.PayableBalance);
        Assert.Equal(0m, buero.CompletedBalance);
        Assert.Equal(700m, result.Value.ExpectedAmount);
    }
}
