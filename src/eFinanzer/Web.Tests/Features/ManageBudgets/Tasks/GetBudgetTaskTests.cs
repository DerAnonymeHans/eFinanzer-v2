using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Models;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget.Models;
using eFinanzer.Features.ManageBudgets.Tasks.GetBudget;
using eFinanzer.Tests.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using static eFinanzer.Tests.Features.ManageBudgets.BudgetTestData;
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
            IncomeGroups = [FixedIncomeGroup(carryOver: 200m, budgetInstallments: 500m)],
            ExpenditureGroups =
            [
                new BudgetGroupInput
                {
                    // Same key as the income group
                    Key = "E1",
                    Name = "Ausgaben",
                    Pots =
                    [
                        new BudgetPotInput { Key = "SOMM", Name = "Sommerfest", Amount = 500m },
                        new BudgetPotInput { Key = "P26", Name = "Büro", Amount = 200m },
                    ],
                },
            ],
        }, TestContext.Current.CancellationToken);
        Assert.True(created.IsSuccess);
    }

    [Fact]
    public async Task Get_BudgetWithBothSides_ReturnsIncomeAndExpenditureGroupsSeparately()
    {
        // Act
        var result = await MyTask.Get("fsr", "2026", "HH26", CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var incomeGroup = Assert.Single(result.Value.IncomeGroups);
        Assert.Equal(("E1", "Einnahmen"), (incomeGroup.Key, incomeGroup.Name));
        Assert.Equal([(CarryOverKey, 200m), (BudgetInstallmentsKey, 500m)], incomeGroup.Pots.Select(x => (x.Key, x.Amount)));

        var expenditureGroup = Assert.Single(result.Value.ExpenditureGroups);
        Assert.Equal(("E1", "Ausgaben"), (expenditureGroup.Key, expenditureGroup.Name));
        Assert.Equal([("SOMM", 500m), ("P26", 200m)], expenditureGroup.Pots.Select(x => (x.Key, x.Amount)));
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
                Position("Deko", -15m, ReceiptPositionState.Booked) with { DepositAmount = -50m },
            ]),
            Receipt("A1B", "SOMM", positions: [Position("Musik", -5m, ReceiptPositionState.Booked)]),
            Receipt("A1D", CarryOverKey, positions: [Position("Übertrag", 150m)]) with { Type = ReceiptType.Carryover },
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
        var pots = Assert.Single(result.Value.ExpenditureGroups).Pots;
        var sommerfest = Assert.Single(pots, x => x.Key == "SOMM");
        Assert.Equal(-160m, sommerfest.PlannedBalanceWithoutCapping);
        Assert.Equal(-60m, sommerfest.PayableBalanceWithoutCapping);
        Assert.Equal(-20m, sommerfest.BookedBalanceWithoutCapping);

        var buero = Assert.Single(pots, x => x.Key == "P26");
        Assert.Equal(0m, buero.PlannedBalanceWithoutCapping);
        Assert.Equal(0m, buero.PayableBalanceWithoutCapping);
        Assert.Equal(0m, buero.BookedBalanceWithoutCapping);

        var carryOver = Assert.Single(Assert.Single(result.Value.IncomeGroups).Pots, x => x.Key == CarryOverKey);
        Assert.Equal(150m, carryOver.BookedBalanceWithoutCapping);
    }

    [Fact]
    public async Task Get_CappedPots_ReturnsBalancesWithAndWithoutCapping()
    {
        // Arrange
        var created = await new CreateBudgetTask(Database.CreateContext(), new FixedTimeProvider(),
            NullLogger<CreateBudgetTask>.Instance).Create(new CreateBudgetCommand
        {
            AccountingUnitKey = "fsr",
            FiscalYearKey = "2026",
            Key = "HH26B",
            CreatorId = "alice",
            IncomeGroups = [FixedIncomeGroup()],
            ExpenditureGroups =
            [
                new BudgetGroupInput
                {
                    Key = "G1",
                    Pots = [new BudgetPotInput { Key = "SOMM", Name = "Sommerfest", Amount = 100m, CappedByKey = "P26", DoReceiptsRequireApproval = true }],
                },
                // Capping across groups
                new BudgetGroupInput { Key = "G2", Pots = [new BudgetPotInput { Key = "P26", Name = "Büro", Amount = 200m }] },
            ],
        }, TestContext.Current.CancellationToken);
        Assert.True(created.IsSuccess);

        Context.Receipts.AddRange(
            Receipt("A1A", "SOMM", positions:
            [
                Position("Getränke", -100m, ReceiptPositionState.Planned),
                Position("Essen", -50m, ReceiptPositionState.Booked),
            ]),
            Receipt("A1B", "P26", positions: [Position("Papier", -80m, ReceiptPositionState.Booked)]),
            Receipt("A1C", CarryOverKey, positions: [Position("Übertrag", 150m)]) with { Type = ReceiptType.Carryover });
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Get("fsr", "2026", "HH26B", CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var pots = result.Value.ExpenditureGroups.SelectMany(x => x.Pots).ToList();
        var sommerfest = Assert.Single(pots, x => x.Key == "SOMM");
        Assert.Equal(("P26", true), (sommerfest.CappedByKey, sommerfest.DoReceiptsRequireApproval));
        Assert.Equal((-150m, -50m, -50m),
            (sommerfest.PlannedBalanceWithoutCapping, sommerfest.PayableBalanceWithoutCapping, sommerfest.BookedBalanceWithoutCapping));
        Assert.Equal((-100m, -50m, -50m),
            (sommerfest.PlannedBalanceWithCapping, sommerfest.PayableBalanceWithCapping, sommerfest.BookedBalanceWithCapping));

        var buero = Assert.Single(pots, x => x.Key == "P26");
        Assert.Equal(((string?)null, false), (buero.CappedByKey, buero.DoReceiptsRequireApproval));
        Assert.Equal((-80m, -80m, -80m),
            (buero.PlannedBalanceWithoutCapping, buero.PayableBalanceWithoutCapping, buero.BookedBalanceWithoutCapping));
        Assert.Equal((-130m, -80m, -80m),
            (buero.PlannedBalanceWithCapping, buero.PayableBalanceWithCapping, buero.BookedBalanceWithCapping));

        var carryOver = Assert.Single(Assert.Single(result.Value.IncomeGroups).Pots, x => x.Key == CarryOverKey);
        Assert.Equal((150m, 150m), (carryOver.BookedBalanceWithoutCapping, carryOver.BookedBalanceWithCapping));
    }

    // FixedTimeProvider.DefaultNow is 2026-10-19
    private static Budget Budget(string key, DateOnly validFrom, bool approved, string fiscalYearKey = "2026") => new()
    {
        Key = key,
        AccountingUnitKey = "fsr",
        FiscalYearKey = fiscalYearKey,
        CreatorId = "alice",
        CreatedAt = FixedTimeProvider.DefaultNow,
        ValidFrom = validFrom,
        ApprovedAt = approved ? FixedTimeProvider.DefaultNow : null,
        SetApprovedBy = approved ? "bob" : null,
    };

    [Fact]
    public async Task GetCurrent_ApprovedAndUnapprovedBudgets_ReturnsLatestStartedApprovedBudget()
    {
        // Arrange
        Context.Budgets.AddRange(
            Budget("OLD", new DateOnly(2026, 1, 1), approved: true),
            Budget("APPR", new DateOnly(2026, 3, 1), approved: true),
            // Started later, but not approved
            Budget("DRAFT", new DateOnly(2026, 9, 1), approved: false),
            // Approved, but not started yet
            Budget("NEXT", new DateOnly(2026, 12, 1), approved: true));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.GetCurrent("fsr", "2026", CancellationToken.None);

        // Assert
        Assert.Equal("APPR", result.Value.Key);
    }

    [Fact]
    public async Task GetCurrent_ApprovedBudget_ReturnsApproval()
    {
        // Arrange
        Context.Budgets.Add(Budget("APPR", new DateOnly(2026, 3, 1), approved: true) with
        {
            ApprovalComment = "Beschluss StuRa 12/2026",
        });
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.GetCurrent("fsr", "2026", CancellationToken.None);

        // Assert
        Assert.Equal(("bob", FixedTimeProvider.DefaultNow, "Beschluss StuRa 12/2026"),
            (result.Value.SetApprovedBy, result.Value.ApprovedAt, result.Value.ApprovalComment));
    }

    [Fact]
    public async Task GetCurrent_FiscalYearNotStarted_ReturnsApprovedBudgetStartingWithFiscalYear()
    {
        // Arrange
        // Fiscal year 2027 starts 2027-01-01, after today
        Context.Budgets.AddRange(
            Budget("HH27", new DateOnly(2027, 1, 1), approved: true, fiscalYearKey: "2027"),
            // Starts later in the fiscal year, so it is not current yet
            Budget("NT27", new DateOnly(2027, 3, 1), approved: true, fiscalYearKey: "2027"),
            // Starts with the fiscal year, but not approved
            Budget("DRAFT", new DateOnly(2027, 1, 1), approved: false, fiscalYearKey: "2027"));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.GetCurrent("fsr", "2027", CancellationToken.None);

        // Assert
        Assert.Equal("HH27", result.Value.Key);
    }

    [Fact]
    public async Task GetCurrent_FiscalYearNotStartedWithoutBudgetAtStart_ReturnsNotFound()
    {
        // Arrange
        Context.Budgets.Add(Budget("NT27", new DateOnly(2027, 3, 1), approved: true, fiscalYearKey: "2027"));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.GetCurrent("fsr", "2027", CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(Budget), "fsr/2027/current"), result.Error);
    }

    [Fact]
    public async Task GetCurrent_OnlyUnapprovedBudgets_ReturnsNotFound()
    {
        // Arrange
        Context.Budgets.Add(Budget("DRAFT", new DateOnly(2026, 3, 1), approved: false));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.GetCurrent("fsr", "2026", CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(Budget), "fsr/2026/current"), result.Error);
    }
}
