using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Models;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget.Models;
using eFinanzer.Features.ManageBudgets.Tasks.DeleteBudget;
using eFinanzer.Features.ManageBudgets.Tasks.UpdateBudget.Errors;
using eFinanzer.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static eFinanzer.Tests.Features.ManageBudgets.BudgetTestData;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageBudgets.Tasks;

public class DeleteBudgetTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private DeleteBudgetTask MyTask => new(Database.CreateContext(), NullLogger<DeleteBudgetTask>.Instance);

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await SeedFiscalYears(Context, TestContext.Current.CancellationToken);

        // SOMM, WEIH and the fixed income pots are introduced by the budget, P26 already existed
        var created = await new CreateBudgetTask(Database.CreateContext(), new FixedTimeProvider(),
            NullLogger<CreateBudgetTask>.Instance).Create(new CreateBudgetCommand
        {
            AccountingUnitKey = "fsr",
            FiscalYearKey = "2026",
            Key = "HH26",
            CreatorId = "alice",
            IncomeGroups = [FixedIncomeGroup(carryOver: 200m, budgetInstallments: 500m)],
            ExpenditureGroups =
            [
                new BudgetGroupInput
                {
                    Key = "G1",
                    Pots =
                    [
                        new BudgetPotInput { Key = "SOMM", Amount = 500m },
                        new BudgetPotInput { Key = "WEIH", Amount = 200m },
                    ],
                },
                new BudgetGroupInput { Key = "G2", Pots = [new BudgetPotInput { Key = "P26" }] },
            ],
        }, TestContext.Current.CancellationToken);
        Assert.True(created.IsSuccess);
    }

    private async Task<List<string>> LoadPotKeys() => await Context.BudgetPots
        .Where(x => x.AccountingUnitKey == "fsr" && x.FiscalYearKey == "2026")
        .OrderBy(x => x.Key)
        .Select(x => x.Key)
        .ToListAsync(TestContext.Current.CancellationToken);

    [Fact]
    public async Task Delete_UnapprovedBudget_DeletesBudgetGroupsAndUnusedPots()
    {
        // Act
        var result = await MyTask.Delete("fsr", "2026", "HH26", CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.False(await Context.Budgets.AnyAsync(TestContext.Current.CancellationToken));
        Assert.False(await Context.BudgetGroups.AnyAsync(TestContext.Current.CancellationToken));
        Assert.False(await Context.BudgetPotVersions.AnyAsync(TestContext.Current.CancellationToken));
        Assert.Empty(await LoadPotKeys());
    }

    [Fact]
    public async Task Delete_PotsWithReceiptsOrOtherBudgets_KeepsThesePots()
    {
        // Arrange
        Context.Receipts.Add(Receipt("A1A", "WEIH"));
        Context.Budgets.Add(new Budget
        {
            Key = "OTHER",
            AccountingUnitKey = "fsr",
            FiscalYearKey = "2026",
            CreatorId = "bob",
            Groups =
            [
                new BudgetGroup
                {
                    Key = "G1",
                    Type = BudgetPotType.Expenditure,
                    BudgetId = 0,
                    PotVersions = [new BudgetPotVersion { BudgetPotKey = "SOMM", AccountingUnitKey = "fsr", FiscalYearKey = "2026", Name = "Sommer", BudgetGroupId = 0 }],
                },
            ],
        });
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Delete("fsr", "2026", "HH26", CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(["SOMM", "WEIH"], await LoadPotKeys());
        Assert.Equal(["OTHER"], await Context.Budgets.Select(x => x.Key).ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Delete_ApprovedBudget_ReturnsConflictAndKeepsBudget()
    {
        // Arrange
        await Context.Budgets
            .Where(x => x.Key == "HH26")
            .ExecuteUpdateAsync(x => x.SetProperty(b => b.ApprovedAt, new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero)),
                TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Delete("fsr", "2026", "HH26", CancellationToken.None);

        // Assert
        Assert.Equal(new BudgetAlreadyApprovedError("HH26", "fsr", "2026"), result.Error);
        Assert.True(await Context.Budgets.AnyAsync(TestContext.Current.CancellationToken));
        Assert.Equal([BudgetInstallmentsKey, "P26", "SOMM", CarryOverKey, "WEIH"], await LoadPotKeys());
    }

    [Fact]
    public async Task Delete_UnknownBudget_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.Delete("fsr", "2027", "HH26", CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(Budget), "fsr/2027/HH26"), result.Error);
        Assert.True(await Context.Budgets.AnyAsync(TestContext.Current.CancellationToken));
    }
}
