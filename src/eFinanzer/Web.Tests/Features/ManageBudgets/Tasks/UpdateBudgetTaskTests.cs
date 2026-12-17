using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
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
using static eFinanzer.Tests.Features.ManageBudgets.BudgetTestData;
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
        // Same group keys as before, so the old groups must be gone before the new ones are inserted
        IncomeGroups = [FixedIncomeGroup(carryOver: 300m, budgetInstallments: 500m)],
        ExpenditureGroups =
        [
            new BudgetGroupInput
            {
                Key = "G1",
                Name = "Feiern",
                Pots = [new BudgetPotInput { Key = "SOMM", Name = "Sommerfest", Amount = 800m }],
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
            IncomeGroups = [FixedIncomeGroup(carryOver: 200m, budgetInstallments: 500m)],
            ExpenditureGroups =
            [
                new BudgetGroupInput
                {
                    Key = "G1",
                    Name = "Veranstaltungen",
                    Pots =
                    [
                        new BudgetPotInput { Key = "SOMM", Name = "Sommerfest", Amount = 500m },
                        new BudgetPotInput { Key = "WEIH", Name = "Weihnachtsfeier", Amount = 200m },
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

    private static BudgetGroupInput Group(string key, params string[] potKeys) => new()
    {
        Key = key,
        Pots = potKeys.Select(potKey => new BudgetPotInput { Key = potKey }).ToArray(),
    };

    /// <summary>
    /// Second budget of the fiscal year with the given existing pot
    /// </summary>
    private static Budget OtherBudget(string potKey, BudgetPotType type = BudgetPotType.Expenditure) => new()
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
                Type = type,
                BudgetId = 0,
                PotVersions = [new BudgetPotVersion { BudgetPotKey = potKey, AccountingUnitKey = "fsr", FiscalYearKey = "2026", Name = "Anderer", BudgetGroupId = 0 }],
            },
        ],
    };

    private async Task<BudgetPotType> LoadPotType(string potKey) => await Context.BudgetPots
        .Where(x => x.AccountingUnitKey == "fsr" && x.FiscalYearKey == "2026" && x.Key == potKey)
        .Select(x => x.Type)
        .SingleAsync(TestContext.Current.CancellationToken);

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
        Assert.Equal("alice", budget.CreatorId);

        var incomeGroup = Assert.Single(budget.Groups!, x => x.Type == BudgetPotType.Income);
        Assert.Equal(300m, Assert.Single(incomeGroup.PotVersions!, x => x.BudgetPotKey == CarryOverKey).Amount);

        var groups = budget.Groups!.Where(x => x.Type == BudgetPotType.Expenditure).OrderBy(x => x.Key).ToList();
        Assert.Equal(["G1", "G3"], groups.Select(x => x.Key));
        Assert.Equal("Feiern", groups[0].Name);
        var sommerfest = Assert.Single(groups[0].PotVersions!);
        Assert.Equal("SOMM", sommerfest.BudgetPotKey);
        Assert.Equal(800m, sommerfest.Amount);
        Assert.Equal(["NEU"], groups[1].PotVersions!.Select(x => x.BudgetPotKey));
    }

    [Fact]
    public async Task Update_CappedPotsTwice_ReplacesCapping()
    {
        // Arrange
        // NEU caps WEIH first and is removed afterwards, so it is deleted as unused pot once nothing references it
        var capped = ValidCommand with
        {
            ExpenditureGroups =
            [
                new BudgetGroupInput
                {
                    Key = "G1",
                    Pots =
                    [
                        new BudgetPotInput { Key = "SOMM", CappedByKey = "WEIH" },
                        new BudgetPotInput { Key = "WEIH", CappedByKey = "NEU", DoReceiptsRequireApproval = true },
                    ],
                },
                new BudgetGroupInput { Key = "G3", Pots = [new BudgetPotInput { Key = "NEU" }] },
            ],
        };
        Assert.True((await MyTask.Update(capped, CancellationToken.None)).IsSuccess);

        // Act
        var result = await MyTask.Update(capped with
        {
            ExpenditureGroups =
            [
                new BudgetGroupInput
                {
                    Key = "G1",
                    Pots = [new BudgetPotInput { Key = "SOMM" }, new BudgetPotInput { Key = "WEIH", CappedByKey = "SOMM" }],
                },
            ],
        }, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var pots = (await LoadBudget()).Groups!.SelectMany(x => x.PotVersions!).ToDictionary(x => x.BudgetPotKey);
        Assert.Null(pots["SOMM"].CappedByBudgetPotKey);
        Assert.Equal("SOMM", pots["WEIH"].CappedByBudgetPotKey);
        Assert.False(pots["WEIH"].DoReceiptsRequireApproval);
        Assert.False(await Context.BudgetPots.AnyAsync(x => x.Key == "NEU", TestContext.Current.CancellationToken));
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
        Assert.Equal([BudgetInstallmentsKey, "NEU", "SOMM", CarryOverKey, "WEIH"], await LoadPotKeys());
    }

    [Fact]
    public async Task Update_PotUsedByOtherBudget_KeepsPot()
    {
        // Arrange
        Context.Budgets.Add(OtherBudget("WEIH"));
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
        Assert.Equal(["E1", "G1", "G2"], budget.Groups!.Select(x => x.Key).Order());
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
            ExpenditureGroups = [Group("G1", "SOMM"), Group("G2", "SOMM")],
        }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("ExpenditureGroups[1].Pots[0].Key", error.Field);
        Assert.Equal("Haushalt 2026", (await LoadBudget()).Title);
    }

    [Fact]
    public async Task Update_IncomeNotMatchingExpenditure_UpdatesBudget()
    {
        // Act
        var result = await MyTask.Update(ValidCommand with { IncomeGroups = [FixedIncomeGroup(carryOver: 1m)] },
            CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal("Haushalt 2026 v2", (await LoadBudget()).Title);
    }

    [Fact]
    public async Task Update_SameGroupKeyOnBothSides_StoresBothGroups()
    {
        // Act
        var result = await MyTask.Update(ValidCommand with
        {
            IncomeGroups = [FixedIncomeGroup() with { Key = "G1" }],
            ExpenditureGroups = [Group("G1", "SOMM")],
        }, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal([("G1", BudgetPotType.Income), ("G1", BudgetPotType.Expenditure)],
            (await LoadBudget()).Groups!.OrderBy(x => x.Type).Select(x => (x.Key, x.Type)));
    }

    public static TheoryData<string, UpdateBudgetCommand> InvalidCommands => new()
    {
        { "IncomeGroups", ValidCommand with { IncomeGroups = null! } },
        { "ExpenditureGroups", ValidCommand with { ExpenditureGroups = null! } },
        // Every budget needs both fixed income pots
        { "IncomeGroups", ValidCommand with { IncomeGroups = [] } },
        { "IncomeGroups", ValidCommand with { IncomeGroups = [Group("E1", CarryOverKey)] } },
        { "IncomeGroups", ValidCommand with { IncomeGroups = [Group("E1", BudgetInstallmentsKey)] } },
        // The fixed pots have to be income pots
        { "IncomeGroups", ValidCommand with { IncomeGroups = [Group("E1", BudgetInstallmentsKey)], ExpenditureGroups = [Group("G1", CarryOverKey)] } },
    };

    [Theory]
    [MemberData(nameof(InvalidCommands))]
    public async Task Update_InvalidCommand_ReturnsInvalidInputAndKeepsBudget(string field, UpdateBudgetCommand command)
    {
        // Act
        var result = await MyTask.Update(command, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal(field, error.Field);
        Assert.Equal("Haushalt 2026", (await LoadBudget()).Title);
    }

    [Fact]
    public async Task Update_PotMovedToOtherSideWithinOnlyBudgetUsingIt_ChangesTypeOfPot()
    {
        // Act
        // SOMM was an expenditure pot of the budget
        var result = await MyTask.Update(ValidCommand with
        {
            IncomeGroups = [FixedIncomeGroup(), Group("E2", "SOMM")],
            ExpenditureGroups = [],
        }, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(BudgetPotType.Income, await LoadPotType("SOMM"));
        var group = Assert.Single((await LoadBudget()).Groups!, x => x.Key == "E2");
        Assert.Equal(BudgetPotType.Income, group.Type);
    }

    [Fact]
    public async Task Update_PotOfOtherSideInOtherBudget_ReturnsInvalidInputAndKeepsBudget()
    {
        // Arrange
        Context.Budgets.Add(OtherBudget("SOMM"));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Update(ValidCommand with
        {
            IncomeGroups = [FixedIncomeGroup(), Group("E2", "SOMM")],
            ExpenditureGroups = [],
        }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("IncomeGroups", error.Field);
        Assert.Equal(BudgetPotType.Expenditure, await LoadPotType("SOMM"));
        var budget = await LoadBudget();
        Assert.Equal("Haushalt 2026", budget.Title);
        Assert.Equal(["E1", "G1", "G2"], budget.Groups!.Select(x => x.Key).Order());
    }

    [Fact]
    public async Task Update_IncomePotOfOtherBudgetAsExpenditure_ReturnsInvalidInput()
    {
        // Arrange
        Context.BudgetPots.Add(BudgetPot("fsr", "2026", "SPEND", BudgetPotType.Income));
        Context.Budgets.Add(OtherBudget("SPEND", BudgetPotType.Income));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Update(ValidCommand with { ExpenditureGroups = [Group("G1", "SPEND")] },
            CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("ExpenditureGroups", error.Field);
        Assert.Equal(BudgetPotType.Income, await LoadPotType("SPEND"));
    }

    [Fact]
    public async Task Update_PotOfOtherSideWithReceipts_ReturnsInvalidInputAndKeepsType()
    {
        // Arrange
        Context.Receipts.Add(Receipt("A1A", "SOMM"));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Update(ValidCommand with
        {
            IncomeGroups = [FixedIncomeGroup(), Group("E2", "SOMM")],
            ExpenditureGroups = [],
        }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("IncomeGroups", error.Field);
        Assert.Equal(BudgetPotType.Expenditure, await LoadPotType("SOMM"));
    }
}
