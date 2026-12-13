using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Models;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget.Models;
using eFinanzer.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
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
        ExpectedAmount = 700m,
        Groups =
        [
            new BudgetGroupInput
            {
                Key = "G1",
                Name = "Veranstaltungen",
                Pots =
                [
                    new BudgetPotInput { Key = "SOMM", Name = "Sommerfest", Description = "Getränke", Expenditure = 500m, IsDefault = true },
                    new BudgetPotInput { Key = "WEIH", Name = "Weihnachtsfeier", Expenditure = 200m },
                ],
            },
            new BudgetGroupInput { Key = "G2", Name = "Verwaltung", Pots = [new BudgetPotInput { Key = "BUERO", Name = "Büro" }] },
        ],
    };

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await SeedFiscalYears(Context, TestContext.Current.CancellationToken);
    }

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
        Assert.Equal(700m, budget.ExpectedAmount);
        Assert.Null(budget.ApprovedAt);

        var groups = budget.Groups!.OrderBy(x => x.Key).ToList();
        Assert.Equal(["G1", "G2"], groups.Select(x => x.Key));
        var sommerfest = Assert.Single(groups[0].PotVersions!, x => x.BudgetPotKey == "SOMM");
        Assert.Equal("Sommerfest", sommerfest.Name);
        Assert.Equal("Getränke", sommerfest.Description);
        Assert.Equal(500m, sommerfest.ExpenditureAmount);
        Assert.True(sommerfest.IsDefault);
        Assert.Single(groups.SelectMany(x => x.PotVersions!), x => x.IsDefault);

        var potKeys = await Context.BudgetPots
            .Where(x => x.AccountingUnitKey == "fsr" && x.FiscalYearKey == "2026")
            .Select(x => x.Key)
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["BUERO", "P26", "SOMM", "WEIH"], potKeys.Order());
    }

    [Fact]
    public async Task Create_IncompleteBudget_IsStored()
    {
        // Act
        var result = await MyTask.Create(ValidCommand with
        {
            Title = null,
            ValidFrom = null,
            ExpectedAmount = 0m,
            Groups = [new BudgetGroupInput { Key = "G1", Pots = [new BudgetPotInput { Key = "SOMM" }] }],
        }, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var pot = await Context.BudgetPotVersions.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal("", pot.Name);
    }

    [Fact]
    public async Task Create_ExistingPotKey_ContinuesPot()
    {
        // Act
        var result = await MyTask.Create(ValidCommand with
        {
            ExpectedAmount = 0m,
            Groups = [new BudgetGroupInput { Key = "G1", Pots = [new BudgetPotInput { Key = "P26", Name = "Bestehend" }] }],
        }, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(1, await Context.BudgetPots.CountAsync(x => x.AccountingUnitKey == "fsr" && x.FiscalYearKey == "2026",
            TestContext.Current.CancellationToken));
        var version = await Context.BudgetPotVersions.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal("P26", version.BudgetPotKey);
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
        { "ExpectedAmount", ValidCommand with { ExpectedAmount = 699.99m } },
        { "ExpectedAmount", ValidCommand with { ExpectedAmount = 0m } },
        { "Groups", ValidCommand with { Groups = null! } },
        { "Groups[1].Key", ValidCommand with { Groups = [ValidCommand.Groups[0], ValidCommand.Groups[0] with { Pots = [] }] } },
        { "Groups[0].Key", ValidCommand with { Groups = [new BudgetGroupInput { Key = "G12345", Pots = [] }] } },
        { "Groups[0].Name", ValidCommand with { Groups = [new BudgetGroupInput { Key = "G1", Name = new string('x', 151), Pots = [] }] } },
        { "Groups[0].Pots[0].Key", ValidCommand with { Groups = [new BudgetGroupInput { Key = "G1", Pots = [new BudgetPotInput { Key = "" }] }] } },
        { "Groups[0].Pots[0].Name", ValidCommand with { Groups = [new BudgetGroupInput { Key = "G1", Pots = [new BudgetPotInput { Key = "P", Name = new string('x', 151) }] }] } },
        // A pot may only be in one group of a budget
        { "Groups[1].Pots[0].Key", ValidCommand with
        {
            Groups =
            [
                new BudgetGroupInput { Key = "G1", Pots = [new BudgetPotInput { Key = "SOMM" }] },
                new BudgetGroupInput { Key = "G2", Pots = [new BudgetPotInput { Key = "SOMM" }] },
            ],
        } },
        // Only one pot of a budget may be the default, also across groups
        { "Groups[1].Pots[0].IsDefault", ValidCommand with
        {
            Groups =
            [
                new BudgetGroupInput { Key = "G1", Pots = [new BudgetPotInput { Key = "SOMM", IsDefault = true }] },
                new BudgetGroupInput { Key = "G2", Pots = [new BudgetPotInput { Key = "WEIH", IsDefault = true }] },
            ],
        } },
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
