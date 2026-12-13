using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Models;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget.Models;
using eFinanzer.Features.ManageBudgets.Tasks.UpdateBudget;
using eFinanzer.Features.ManageBudgets.Tasks.UpdateBudget.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.UpdateBudget.Models;
using eFinanzer.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageBudgets.Tasks;

public class UpdateBudgetTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private UpdateBudgetTask MyTask => new(Database.CreateContext(), NullLogger<UpdateBudgetTask>.Instance);

    private static UpdateBudgetCommand ValidCommand => new()
    {
        AccountingUnitKey = "fsr",
        FiscalYearKey = "2026",
        Key = "HH26",
        Title = "Haushalt 2026 v2",
        Description = "Zweiter Entwurf",
        ValidFrom = new DateOnly(2026, 2, 1),
        ExpectedAmount = 800m,
        Groups =
        [
            // Same group key as before, so the old group must be gone before the new one is inserted
            new BudgetGroupInput
            {
                Key = "G1",
                Name = "Feiern",
                Pots = [new BudgetPotInput { Key = "SOMM", Name = "Sommerfest", Expenditure = 800m }],
            },
            new BudgetGroupInput { Key = "G3", Name = "Neu", Pots = [new BudgetPotInput { Key = "NEU", Name = "Neuer Topf" }] },
        ],
    };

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
            Title = "Haushalt 2026",
            ExpectedAmount = 700m,
            Groups =
            [
                new BudgetGroupInput
                {
                    Key = "G1",
                    Name = "Veranstaltungen",
                    Pots =
                    [
                        new BudgetPotInput { Key = "SOMM", Name = "Sommerfest", Expenditure = 500m },
                        new BudgetPotInput { Key = "WEIH", Name = "Weihnachtsfeier", Expenditure = 200m },
                    ],
                },
                new BudgetGroupInput { Key = "G2", Name = "Verwaltung", Pots = [new BudgetPotInput { Key = "P26", Name = "Büro" }] },
            ],
        }, TestContext.Current.CancellationToken);
        Assert.True(created.IsSuccess);
    }

    private async Task<Budget> LoadBudget() => await Context.Budgets
        .Include(x => x.Groups!).ThenInclude(x => x.PotVersions)
        .SingleAsync(x => x.Key == "HH26", TestContext.Current.CancellationToken);

    private async Task<List<string>> LoadPotKeys() => await Context.BudgetPots
        .Where(x => x.AccountingUnitKey == "fsr" && x.FiscalYearKey == "2026")
        .OrderBy(x => x.Key)
        .Select(x => x.Key)
        .ToListAsync(TestContext.Current.CancellationToken);

    [Fact]
    public async Task Update_ValidCommand_ReplacesFieldsGroupsAndPots()
    {
        // Act
        var result = await MyTask.Update(ValidCommand, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var budget = await LoadBudget();
        Assert.Equal("Haushalt 2026 v2", budget.Title);
        Assert.Equal("Zweiter Entwurf", budget.Description);
        Assert.Equal(new DateOnly(2026, 2, 1), budget.ValidFrom);
        Assert.Equal(800m, budget.ExpectedAmount);
        Assert.Equal("alice", budget.CreatorId);

        var groups = budget.Groups!.OrderBy(x => x.Key).ToList();
        Assert.Equal(["G1", "G3"], groups.Select(x => x.Key));
        Assert.Equal("Feiern", groups[0].Name);
        var sommerfest = Assert.Single(groups[0].PotVersions!);
        Assert.Equal("SOMM", sommerfest.BudgetPotKey);
        Assert.Equal(800m, sommerfest.ExpenditureAmount);
        Assert.Equal(["NEU"], groups[1].PotVersions!.Select(x => x.BudgetPotKey));
    }

    [Fact]
    public async Task Update_RemovedPots_DeletesOnlyUnusedPots()
    {
        // Arrange
        // The update drops WEIH and P26 from the budget. WEIH has a receipt, P26 has neither receipts nor other budgets.
        Context.Receipts.Add(Receipt("A1A", "WEIH"));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Update(ValidCommand, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(["NEU", "SOMM", "WEIH"], await LoadPotKeys());
    }

    [Fact]
    public async Task Update_PotUsedByOtherBudget_KeepsPot()
    {
        // Arrange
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
                    BudgetId = 0,
                    PotVersions = [new BudgetPotVersion { BudgetPotKey = "WEIH", AccountingUnitKey = "fsr", FiscalYearKey = "2026", Name = "Weihnachten", BudgetGroupId = 0 }],
                },
            ],
        });
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Update(ValidCommand, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Contains("WEIH", await LoadPotKeys());
    }

    [Fact]
    public async Task Update_ApprovedBudget_ReturnsConflictAndKeepsBudget()
    {
        // Arrange
        await Context.Budgets
            .Where(x => x.Key == "HH26")
            .ExecuteUpdateAsync(x => x.SetProperty(b => b.ApprovedAt, new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero)),
                TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Update(ValidCommand, CancellationToken.None);

        // Assert
        Assert.Equal(new BudgetAlreadyApprovedError("HH26", "fsr", "2026"), result.Error);
        var budget = await LoadBudget();
        Assert.Equal("Haushalt 2026", budget.Title);
        Assert.Equal(["G1", "G2"], budget.Groups!.Select(x => x.Key).Order());
    }

    [Fact]
    public async Task Update_UnknownBudget_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.Update(ValidCommand with { Key = "NOPE" }, CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(Budget), "fsr/2026/NOPE"), result.Error);
    }

    [Fact]
    public async Task Update_BudgetOfOtherFiscalYear_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.Update(ValidCommand with { FiscalYearKey = "2027" }, CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(Budget), "fsr/2027/HH26"), result.Error);
    }

    [Fact]
    public async Task Update_DuplicatePotKey_ReturnsInvalidInputAndKeepsBudget()
    {
        // Act
        var result = await MyTask.Update(ValidCommand with
        {
            Groups =
            [
                new BudgetGroupInput { Key = "G1", Pots = [new BudgetPotInput { Key = "SOMM" }] },
                new BudgetGroupInput { Key = "G2", Pots = [new BudgetPotInput { Key = "SOMM" }] },
            ],
        }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("Groups[1].Pots[0].Key", error.Field);
        Assert.Equal("Haushalt 2026", (await LoadBudget()).Title);
    }

    [Fact]
    public async Task Update_ExpectedAmountNotMatchingPots_ReturnsInvalidInputAndKeepsBudget()
    {
        // Act
        var result = await MyTask.Update(ValidCommand with { ExpectedAmount = 900m }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("ExpectedAmount", error.Field);
        Assert.Equal("Haushalt 2026", (await LoadBudget()).Title);
    }
}
