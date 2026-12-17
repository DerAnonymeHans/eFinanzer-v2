using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Models;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget.Models;
using eFinanzer.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static eFinanzer.Tests.Features.ManageBudgets.BudgetTestData;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageBudgets.Tasks;

public class CreateBudgetTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private CreateBudgetTask MyTask => new(
        Database.CreateContext(),
        new FixedTimeProvider(),
        NullLogger<CreateBudgetTask>.Instance);

    private static CreateBudgetCommand ValidCommand => new()
    {
        AccountingUnitKey = "fsr",
        FiscalYearKey = "2026",
        Key = "HH26",
        CreatorId = "alice",
        Title = "Haushalt 2026",
        Description = "Erster Entwurf",
        ValidFrom = new DateOnly(2026, 1, 1),
        IncomeGroups = [FixedIncomeGroup(carryOver: 200m, budgetInstallments: 500m)],
        ExpenditureGroups =
        [
            new BudgetGroupInput
            {
                Key = "G1",
                Name = "Veranstaltungen",
                Pots =
                [
                    new BudgetPotInput { Key = "SOMM", Name = "Sommerfest", Description = "Getränke", Amount = 500m },
                    new BudgetPotInput { Key = "WEIH", Name = "Weihnachtsfeier", Amount = 200m, CappedByKey = "BUERO", DoReceiptsRequireApproval = true },
                ],
            },
            new BudgetGroupInput { Key = "G2", Name = "Verwaltung", Pots = [new BudgetPotInput { Key = "BUERO", Name = "Büro" }] },
        ],
    };

    private static BudgetGroupInput Group(string key, params string[] potKeys) => new()
    {
        Key = key,
        Pots = potKeys.Select(potKey => new BudgetPotInput { Key = potKey }).ToArray(),
    };

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await SeedFiscalYears(Context, TestContext.Current.CancellationToken);
    }

    private async Task<Dictionary<string, BudgetPotType>> LoadPotTypes() => await Context.BudgetPots
        .Where(x => x.AccountingUnitKey == "fsr" && x.FiscalYearKey == "2026")
        .ToDictionaryAsync(x => x.Key, x => x.Type, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Create_ValidCommand_StoresBudgetWithGroupsAndPots()
    {
        // Act
        var result = await MyTask.Create(ValidCommand, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var budget = await Context.Budgets
            .Include(x => x.Groups!).ThenInclude(x => x.PotVersions)
            .SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal("HH26", budget.Key);
        Assert.Equal("alice", budget.CreatorId);
        Assert.Equal(FixedTimeProvider.DefaultNow, budget.CreatedAt);
        Assert.Equal("Haushalt 2026", budget.Title);
        Assert.Equal(new DateOnly(2026, 1, 1), budget.ValidFrom);
        Assert.Null(budget.ApprovedAt);

        var incomeGroup = Assert.Single(budget.Groups!, x => x.Type == BudgetPotType.Income);
        Assert.Equal("E1", incomeGroup.Key);
        Assert.Equal(500m, Assert.Single(incomeGroup.PotVersions!, x => x.BudgetPotKey == BudgetInstallmentsKey).Amount);
        Assert.Equal(200m, Assert.Single(incomeGroup.PotVersions!, x => x.BudgetPotKey == CarryOverKey).Amount);

        var expenditureGroups = budget.Groups!.Where(x => x.Type == BudgetPotType.Expenditure).OrderBy(x => x.Key).ToList();
        Assert.Equal(["G1", "G2"], expenditureGroups.Select(x => x.Key));
        var sommerfest = Assert.Single(expenditureGroups[0].PotVersions!, x => x.BudgetPotKey == "SOMM");
        Assert.Equal("Sommerfest", sommerfest.Name);
        Assert.Equal("Getränke", sommerfest.Description);
        Assert.Equal(500m, sommerfest.Amount);
        Assert.False(sommerfest.DoReceiptsRequireApproval);
        Assert.Null(sommerfest.CappedByBudgetPotKey);

        var weihnachtsfeier = Assert.Single(expenditureGroups[0].PotVersions!, x => x.BudgetPotKey == "WEIH");
        Assert.True(weihnachtsfeier.DoReceiptsRequireApproval);
        Assert.Equal("BUERO", weihnachtsfeier.CappedByBudgetPotKey);

        // P26 already existed and is not part of the budget
        Assert.Equal(new Dictionary<string, BudgetPotType>
        {
            [CarryOverKey] = BudgetPotType.Income,
            [BudgetInstallmentsKey] = BudgetPotType.Income,
            ["SOMM"] = BudgetPotType.Expenditure,
            ["WEIH"] = BudgetPotType.Expenditure,
            ["BUERO"] = BudgetPotType.Expenditure,
            ["P26"] = BudgetPotType.Expenditure,
        }, await LoadPotTypes());
    }

    [Fact]
    public async Task Create_IncompleteBudget_IsStored()
    {
        // Act
        var result = await MyTask.Create(ValidCommand with
        {
            Title = null,
            ValidFrom = null,
            IncomeGroups = [Group("E1", CarryOverKey, BudgetInstallmentsKey)],
            ExpenditureGroups = [Group("G1", "SOMM")],
        }, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var pots = await Context.BudgetPotVersions.ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(3, pots.Count);
        Assert.All(pots, x => Assert.Equal("", x.Name));
    }

    [Fact]
    public async Task Create_IncomeNotMatchingExpenditure_IsStored()
    {
        // Act
        var result = await MyTask.Create(ValidCommand with { IncomeGroups = [FixedIncomeGroup(carryOver: 1m)] },
            CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.True(await Context.Budgets.AnyAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Create_SameGroupKeyOnBothSides_StoresBothGroups()
    {
        // Act
        var result = await MyTask.Create(ValidCommand with
        {
            IncomeGroups = [FixedIncomeGroup() with { Key = "G1" }],
            ExpenditureGroups = [Group("G1", "SOMM")],
        }, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var groups = await Context.BudgetGroups.ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal([("G1", BudgetPotType.Income), ("G1", BudgetPotType.Expenditure)],
            groups.OrderBy(x => x.Type).Select(x => (x.Key, x.Type)));
    }

    [Fact]
    public async Task Create_ExistingPotKey_ContinuesPot()
    {
        // Act
        var result = await MyTask.Create(ValidCommand with
        {
            ExpenditureGroups = [new BudgetGroupInput { Key = "G1", Pots = [new BudgetPotInput { Key = "P26", Name = "Bestehend" }] }],
        }, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(1, await Context.BudgetPots.CountAsync(x => x.AccountingUnitKey == "fsr" && x.FiscalYearKey == "2026" && x.Key == "P26",
            TestContext.Current.CancellationToken));
        var version = await Context.BudgetPotVersions.SingleAsync(x => x.BudgetPotKey == "P26", TestContext.Current.CancellationToken);
        Assert.Equal("Bestehend", version.Name);
    }

    [Fact]
    public async Task Create_UnusedPotOfOtherSide_ChangesTypeOfPot()
    {
        // Act
        // P26 is an expenditure pot without budgets and receipts
        var result = await MyTask.Create(ValidCommand with
        {
            IncomeGroups = [FixedIncomeGroup(), Group("E2", "P26")],
        }, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(BudgetPotType.Income, (await LoadPotTypes())["P26"]);
    }

    [Fact]
    public async Task Create_PotOfOtherSideWithReceipts_ReturnsInvalidInputAndKeepsType()
    {
        // Arrange
        Context.Receipts.Add(Receipt("A1A", "P26"));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Create(ValidCommand with
        {
            IncomeGroups = [FixedIncomeGroup(), Group("E2", "P26")],
        }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("IncomeGroups", error.Field);
        Assert.False(await Context.Budgets.AnyAsync(TestContext.Current.CancellationToken));
        Assert.Equal(BudgetPotType.Expenditure, (await LoadPotTypes())["P26"]);
    }

    public static TheoryData<string, CreateBudgetCommand> PotTypeConflicts => new()
    {
        // SOMM is an expenditure pot of the first budget
        { "IncomeGroups", ValidCommand with { IncomeGroups = [FixedIncomeGroup(), Group("E2", "SOMM")], ExpenditureGroups = [] } },
        // SPEND is an income pot of the first budget
        { "ExpenditureGroups", ValidCommand with { ExpenditureGroups = [Group("G1", "SPEND")] } },
    };

    [Theory]
    [MemberData(nameof(PotTypeConflicts))]
    public async Task Create_PotOfOtherSideInOtherBudget_ReturnsInvalidInputAndKeepsType(string field, CreateBudgetCommand command)
    {
        // Arrange
        Assert.True((await MyTask.Create(ValidCommand with
        {
            IncomeGroups = [FixedIncomeGroup(), Group("E2", "SPEND")],
        }, CancellationToken.None)).IsSuccess);
        var potTypes = await LoadPotTypes();

        // Act
        var result = await MyTask.Create(command with { Key = "NT26" }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal(field, error.Field);
        Assert.Equal(["HH26"], await Context.Budgets.Select(x => x.Key).ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(potTypes, await LoadPotTypes());
    }

    [Fact]
    public async Task Create_KeyAlreadyExists_ReturnsConflict()
    {
        // Arrange
        Assert.True((await MyTask.Create(ValidCommand, CancellationToken.None)).IsSuccess);

        // Act
        var result = await MyTask.Create(ValidCommand, CancellationToken.None);

        // Assert
        Assert.Equal(new BudgetAlreadyExistsError("HH26", "fsr", "2026"), result.Error);
    }

    [Fact]
    public async Task Create_SameKeyInOtherFiscalYear_Succeeds()
    {
        // Arrange
        Assert.True((await MyTask.Create(ValidCommand, CancellationToken.None)).IsSuccess);

        // Act
        var result = await MyTask.Create(ValidCommand with { FiscalYearKey = "2027" }, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Create_UnknownFiscalYear_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.Create(ValidCommand with { FiscalYearKey = "2030" }, CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(FiscalYear), "fsr/2030"), result.Error);
    }

    public static TheoryData<string, CreateBudgetCommand> InvalidCommands => new()
    {
        { "Key", ValidCommand with { Key = "" } },
        { "Key", ValidCommand with { Key = "ABCDEFGHIJK" } },
        { "Key", ValidCommand with { Key = "HH 26" } },
        { "Title", ValidCommand with { Title = new string('x', 51) } },
        { "IncomeGroups", ValidCommand with { IncomeGroups = null! } },
        { "ExpenditureGroups", ValidCommand with { ExpenditureGroups = null! } },
        // Every budget needs both fixed income pots
        { "IncomeGroups", ValidCommand with { IncomeGroups = [] } },
        { "IncomeGroups", ValidCommand with { IncomeGroups = [Group("E1", CarryOverKey)] } },
        { "IncomeGroups", ValidCommand with { IncomeGroups = [Group("E1", BudgetInstallmentsKey)] } },
        // The fixed pots have to be income pots
        { "IncomeGroups", ValidCommand with { IncomeGroups = [Group("E1", CarryOverKey)], ExpenditureGroups = [Group("G1", BudgetInstallmentsKey)] } },
        { "IncomeGroups[1].Key", ValidCommand with { IncomeGroups = [FixedIncomeGroup(), Group("E1")] } },
        { "ExpenditureGroups[1].Key", ValidCommand with { ExpenditureGroups = [Group("G1", "SOMM"), Group("G1")] } },
        { "ExpenditureGroups[0].Key", ValidCommand with { ExpenditureGroups = [Group("G12345")] } },
        { "ExpenditureGroups[0].Name", ValidCommand with { ExpenditureGroups = [Group("G1") with { Name = new string('x', 151) }] } },
        { "ExpenditureGroups[0].Pots", ValidCommand with { ExpenditureGroups = [Group("G1") with { Pots = null! }] } },
        { "ExpenditureGroups[0].Pots[0].Key", ValidCommand with { ExpenditureGroups = [Group("G1", "")] } },
        { "ExpenditureGroups[0].Pots[0].Name", ValidCommand with { ExpenditureGroups = [new BudgetGroupInput { Key = "G1", Pots = [new BudgetPotInput { Key = "P", Name = new string('x', 151) }] }] } },
        // A pot may only be in one group of a budget
        { "ExpenditureGroups[1].Pots[0].Key", ValidCommand with { ExpenditureGroups = [Group("G1", "SOMM"), Group("G2", "SOMM")] } },
        // Also across the sides
        { "ExpenditureGroups[0].Pots[0].Key", ValidCommand with { IncomeGroups = [FixedIncomeGroup(), Group("E2", "SOMM")], ExpenditureGroups = [Group("G1", "SOMM")] } },
        // Only expenditure pots can be capped
        { "IncomeGroups[1].Pots[0].CappedByKey", ValidCommand with { IncomeGroups = [FixedIncomeGroup(), Capped("E2", ("SPEND", "SOMM"))], ExpenditureGroups = [Group("G1", "SOMM")] } },
        { "ExpenditureGroups[0].Pots[0].CappedByKey", ValidCommand with { ExpenditureGroups = [Capped("G1", ("SOMM", CarryOverKey))] } },
        { "ExpenditureGroups[0].Pots[0].CappedByKey", ValidCommand with { ExpenditureGroups = [Capped("G1", ("SOMM", "UNKNOWN"))] } },
        { "ExpenditureGroups[0].Pots[0].CappedByKey", ValidCommand with { ExpenditureGroups = [Capped("G1", ("SOMM", "SOMM"))] } },
        // Capping must not be cyclic, also across groups
        { "ExpenditureGroups[0].Pots[0].CappedByKey", ValidCommand with { ExpenditureGroups = [Capped("G1", ("A", "B")), Capped("G2", ("B", "A"))] } },
        { "ExpenditureGroups[0].Pots[1].CappedByKey", ValidCommand with { ExpenditureGroups = [Capped("G1", ("X", "A"), ("A", "B"), ("B", "C"), ("C", "A"))] } },
    };

    /// <summary>
    /// Group of pots with the given capping pot each
    /// </summary>
    private static BudgetGroupInput Capped(string key, params (string Key, string? CappedByKey)[] pots) => new()
    {
        Key = key,
        Pots = pots.Select(pot => new BudgetPotInput { Key = pot.Key, CappedByKey = pot.CappedByKey }).ToArray(),
    };

    [Theory]
    [MemberData(nameof(InvalidCommands))]
    public async Task Create_InvalidCommand_ReturnsInvalidInputAndStoresNothing(string field, CreateBudgetCommand command)
    {
        // Act
        var result = await MyTask.Create(command, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal(field, error.Field);
        Assert.False(await Context.Budgets.AnyAsync(TestContext.Current.CancellationToken));
    }
}
