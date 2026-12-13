using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Pagination;
using eFinanzer.Common.Pagination.Errors;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.GetBudgets;
using eFinanzer.Features.ManageBudgets.Tasks.GetBudgets.Models;
using eFinanzer.Tests.Infrastructure;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageBudgets.Tasks;

public class GetBudgetsTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private static readonly OffsetPagination AllItems = new(PageSize: 100);

    private GetBudgetsTask MyTask => new(Database.CreateContext());

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await SeedFiscalYears(Context, TestContext.Current.CancellationToken);

        Context.Budgets.AddRange(
            Budget("fsr", "2026", "HH26", "Haushalt 2026", new DateOnly(2026, 2, 1)),
            Budget("fsr", "2026", "NT26", "Nachtragshaushalt", new DateOnly(2026, 6, 1)),
            Budget("fsr", "2026", "DRAFT", null, null),
            Budget("fsr", "2027", "HH27", "Haushalt 2027", new DateOnly(2027, 1, 1)),
            Budget("stura", "2026", "HH26", "Haushalt StuRa", new DateOnly(2026, 1, 1)));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static Budget Budget(string accountingUnitKey, string fiscalYearKey, string key, string? title,
        DateOnly? validFrom) => new()
    {
        Key = key,
        AccountingUnitKey = accountingUnitKey,
        FiscalYearKey = fiscalYearKey,
        CreatorId = "alice",
        CreatedAt = FixedTimeProvider.DefaultNow,
        Title = title,
        ValidFrom = validFrom,
    };

    private static IEnumerable<string> Keys(Page<GetBudgetListDto> page)
        => page.Items.Select(x => $"{x.FiscalYearKey}/{x.Key}");

    [Fact]
    public async Task GetAll_WithoutFilter_ReturnsBudgetsOfAllFiscalYearsOfAccountingUnit()
    {
        // Act
        var result = await MyTask.GetAll("fsr", new GetBudgetsFilter(), AllItems, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        // Latest fiscal year first, then latest start date, budgets without one last
        Assert.Equal(["2027/HH27", "2026/NT26", "2026/HH26", "2026/DRAFT"], Keys(result.Value));
        Assert.Equal(4, result.Value.TotalCount);
    }

    private static BudgetGroup Group(string key, BudgetPotType type, params (string PotKey, decimal Amount)[] pots) => new()
    {
        Key = key,
        Type = type,
        BudgetId = 0,
        PotVersions = pots
            .Select(x => new BudgetPotVersion
            {
                BudgetPotKey = x.PotKey,
                AccountingUnitKey = "fsr",
                FiscalYearKey = "2027",
                Name = x.PotKey,
                Amount = x.Amount,
                BudgetGroupId = 0,
                BudgetPot = BudgetPot("fsr", "2027", x.PotKey, type),
            })
            .ToList(),
    };

    [Fact]
    public async Task GetAll_BudgetsWithPots_ReturnsTotalIncomeAndExpenditure()
    {
        // Arrange
        Context.Budgets.Add(Budget("fsr", "2027", "NT27", "Nachtragshaushalt 2027", new DateOnly(2027, 6, 1)) with
        {
            Groups =
            [
                Group("G1", BudgetPotType.Income, (CarryOverKey, 100m), (BudgetInstallmentsKey, 250.5m)),
                Group("G1", BudgetPotType.Expenditure, ("SOMM", 300m)),
                Group("G2", BudgetPotType.Expenditure, ("WEIH", 20.25m), ("BUERO", 10m)),
            ],
        });
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.GetAll("fsr", new GetBudgetsFilter { FiscalYearKey = "2027" }, AllItems,
            CancellationToken.None);

        // Assert
        // HH27 has no pots
        Assert.Equal([("NT27", 350.5m, 330.25m), ("HH27", 0m, 0m)],
            result.Value.Items.Select(x => (x.Key, x.TotalIncome, x.TotalExpenditure)));
    }

    [Fact]
    public async Task GetAll_FiscalYear_ReturnsOnlyItsBudgets()
    {
        // Act
        var result = await MyTask.GetAll("fsr", new GetBudgetsFilter { FiscalYearKey = "2027" }, AllItems,
            CancellationToken.None);

        // Assert
        Assert.Equal(["2027/HH27"], Keys(result.Value));
    }

    [Fact]
    public async Task GetAll_UnknownFiscalYear_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.GetAll("fsr", new GetBudgetsFilter { FiscalYearKey = "2030" }, AllItems,
            CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(FiscalYear), "fsr/2030"), result.Error);
    }

    [Theory]
    // Title, case-insensitive and partial
    [InlineData("nachtrag", new[] { "2026/NT26" })]
    // Key
    [InlineData("hh2", new[] { "2027/HH27", "2026/HH26" })]
    // Wildcards are matched literally
    [InlineData("%", new string[0])]
    public async Task GetAll_Search_MatchesKeyAndTitle(string search, string[] expected)
    {
        // Act
        var result = await MyTask.GetAll("fsr", new GetBudgetsFilter { Search = search }, AllItems,
            CancellationToken.None);

        // Assert
        Assert.Equal(expected, Keys(result.Value));
        Assert.Equal(expected.Length, result.Value.TotalCount);
    }

    [Fact]
    public async Task GetAll_SearchAndFiscalYear_MatchesBoth()
    {
        // Act
        var result = await MyTask.GetAll("fsr", new GetBudgetsFilter { FiscalYearKey = "2026", Search = "haushalt" },
            AllItems, CancellationToken.None);

        // Assert
        Assert.Equal(["2026/NT26", "2026/HH26"], Keys(result.Value));
    }

    [Fact]
    public async Task GetAll_Page_ReturnsItemsOfPageAndTotalCount()
    {
        // Act
        var result = await MyTask.GetAll("fsr", new GetBudgetsFilter(), new OffsetPagination(PageSize: 2, Offset: 1),
            CancellationToken.None);

        // Assert
        Assert.Equal(["2026/NT26", "2026/HH26"], Keys(result.Value));
        Assert.Equal(4, result.Value.TotalCount);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(101, 0)]
    [InlineData(10, -1)]
    public async Task GetAll_InvalidPagination_ReturnsError(int pageSize, int offset)
    {
        // Act
        var result = await MyTask.GetAll("fsr", new GetBudgetsFilter(), new OffsetPagination(pageSize, offset),
            CancellationToken.None);

        // Assert
        Assert.IsType<InvalidOffsetPaginationError>(result.Error);
    }
}
