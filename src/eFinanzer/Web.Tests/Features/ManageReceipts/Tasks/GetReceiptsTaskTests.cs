using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Pagination;
using eFinanzer.Common.Pagination.Errors;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipts;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipts.Models;
using eFinanzer.Tests.Infrastructure;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageReceipts.Tasks;

public class GetReceiptsTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private static readonly OffsetPagination AllItems = new(100);

    private BudgetPots _budgetPots = null!;
    private int _otherBudgetPotId;

    private GetReceiptsTask MyTask => new(Database.CreateContext());

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _budgetPots = await SeedFiscalYears(Context, TestContext.Current.CancellationToken);

        var otherBudgetPot = new BudgetPot
        {
            BudgetGroupId = 0,
            BudgetGroup = new BudgetGroup { BudgetId = 0, Budget = new Budget { AccountingUnitKey = "fsr", FiscalYearKey = "2026" } },
        };
        Context.BudgetPots.Add(otherBudgetPot);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        _otherBudgetPotId = otherBudgetPot.Id;

        Context.Receipts.AddRange(
            Receipt("A1A", _budgetPots.Fsr2026,
                positions: [Position("Sterni Kasten", -15m) with { DepositAmount = 4m }, Position("Pfandrückgabe", 4m, ReceiptPositionState.Planned) with { DepositAmount = -4m }]) with
            {
                ReceiptAt = new DateOnly(2026, 2, 1),
                CreatedAt = new DateTimeOffset(2026, 2, 1, 10, 0, 0, TimeSpan.Zero),
                CreatorId = "alice",
                PaymentType = PaymentType.Bank,
                Description = "Sommerfest Getränke",
                Receiver = new ReceiptReceiver { Name = "Getränke Müller", Iban = "DE89370400440532013000" },
            },
            Receipt("B2B", _budgetPots.Fsr2026, positions: [Position("Flyer", -30m, ReceiptPositionState.Payable)]) with
            {
                ReceiptAt = new DateOnly(2026, 5, 10),
                CreatedAt = new DateTimeOffset(2026, 5, 10, 10, 0, 0, TimeSpan.Zero),
                CreatorId = "bob",
                PaymentType = PaymentType.Cash,
                Description = "Druckkosten",
                Receiver = new ReceiptReceiver { Name = "Copyshop" },
            },
            Receipt("C3C", _otherBudgetPotId) with
            {
                ReceiptAt = new DateOnly(2026, 9, 15),
                CreatedAt = new DateTimeOffset(2026, 9, 15, 10, 0, 0, TimeSpan.Zero),
                CreatorId = "alice",
                PaymentType = PaymentType.Cash,
                Description = "100%_sicher",
            },
            // Same texts in other fiscal years, which must never show up
            Receipt("A1A", _budgetPots.Fsr2027, fiscalYearKey: "2027", positions: [Position("Sterni Kasten")]) with { Description = "Sommerfest Getränke" },
            Receipt("A1A", _budgetPots.Stura2026, accountingUnitKey: "stura", positions: [Position("Sterni Kasten")]) with { Description = "Sommerfest Getränke" });
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<string[]> GetNumbers(GetReceiptsFilter filter)
    {
        var result = await MyTask.GetAll("fsr", "2026", filter, AllItems, CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value.Items.Select(x => x.Number).ToArray();
    }

    [Fact]
    public async Task GetAll_NoFilter_ReturnsReceiptsOfFiscalYearLatestFirst()
    {
        // Act
        var result = await MyTask.GetAll("fsr", "2026", new GetReceiptsFilter(), AllItems, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(["C3C", "B2B", "A1A"], result.Value.Items.Select(x => x.Number));
        Assert.Equal(3, result.Value.TotalCount);
    }

    [Fact]
    public async Task GetAll_ReceiptWithPositions_ReturnsTotals()
    {
        // Act
        var result = await MyTask.GetAll("fsr", "2026", new GetReceiptsFilter(), AllItems, CancellationToken.None);

        // Assert
        var receipt = result.Value!.Items.Single(x => x.Number == "A1A");
        Assert.Equal(2, receipt.PositionsCount);
        Assert.Equal(-11m, receipt.TotalAmount);
        Assert.Equal(0m, receipt.TotalDepositAmount);
        Assert.Equal("Getränke Müller", receipt.Receiver?.Name);

        var withoutPositions = result.Value.Items.Single(x => x.Number == "C3C");
        Assert.Equal(0, withoutPositions.PositionsCount);
        Assert.Equal(0m, withoutPositions.TotalAmount);
        Assert.Null(withoutPositions.Receiver);
    }

    public static TheoryData<string, GetReceiptsFilter, string[]> Filters => new()
    {
        { "payment type", new GetReceiptsFilter { PaymentType = PaymentType.Cash }, ["C3C", "B2B"] },
        { "one position state", new GetReceiptsFilter { PositionStates = [ReceiptPositionState.Planned] }, ["A1A"] },
        { "several position states", new GetReceiptsFilter { PositionStates = [ReceiptPositionState.Payable, ReceiptPositionState.Planned] }, ["B2B", "A1A"] },
        { "empty position states", new GetReceiptsFilter { PositionStates = [] }, ["C3C", "B2B", "A1A"] },
        { "receipt at from", new GetReceiptsFilter { ReceiptAtFrom = new DateOnly(2026, 5, 10) }, ["C3C", "B2B"] },
        { "receipt at to", new GetReceiptsFilter { ReceiptAtTo = new DateOnly(2026, 5, 10) }, ["B2B", "A1A"] },
        { "receipt at range", new GetReceiptsFilter { ReceiptAtFrom = new DateOnly(2026, 3, 1), ReceiptAtTo = new DateOnly(2026, 6, 1) }, ["B2B"] },
        { "created at from", new GetReceiptsFilter { CreatedAtFrom = new DateTimeOffset(2026, 5, 10, 10, 0, 0, TimeSpan.Zero) }, ["C3C", "B2B"] },
        // 12:00 at +02:00 is 10:00 UTC
        { "created at to with offset", new GetReceiptsFilter { CreatedAtTo = new DateTimeOffset(2026, 5, 10, 12, 0, 0, TimeSpan.FromHours(2)) }, ["B2B", "A1A"] },
        { "creator", new GetReceiptsFilter { CreatorId = "alice" }, ["C3C", "A1A"] },
        { "description", new GetReceiptsFilter { Description = "sommerFEST" }, ["A1A"] },
        { "description with wildcards", new GetReceiptsFilter { Description = "0%_" }, ["C3C"] },
        { "wildcard matches literally", new GetReceiptsFilter { Description = "%" }, ["C3C"] },
        { "position description", new GetReceiptsFilter { PositionDescription = "kasten" }, ["A1A"] },
        { "receiver name", new GetReceiptsFilter { Receiver = "copy" }, ["B2B"] },
        { "receiver iban with spaces", new GetReceiptsFilter { Receiver = "3704 0044" }, ["A1A"] },
        { "search in description", new GetReceiptsFilter { Search = "druck" }, ["B2B"] },
        { "search in position description", new GetReceiptsFilter { Search = "flyer" }, ["B2B"] },
        { "search in receiver", new GetReceiptsFilter { Search = "müller" }, ["A1A"] },
        { "search without match", new GetReceiptsFilter { Search = "nichts" }, [] },
        { "blank search", new GetReceiptsFilter { Search = "  " }, ["C3C", "B2B", "A1A"] },
        { "combined filters", new GetReceiptsFilter { CreatorId = "alice", PaymentType = PaymentType.Bank, Search = "getränke" }, ["A1A"] },
    };

    [Theory]
    [MemberData(nameof(Filters))]
    public async Task GetAll_Filter_ReturnsMatchingReceipts(string name, GetReceiptsFilter filter, string[] expected)
    {
        // Act
        var numbers = await GetNumbers(filter);

        // Assert
        Assert.True(expected.SequenceEqual(numbers), $"{name}: expected [{string.Join(", ", expected)}], got [{string.Join(", ", numbers)}]");
    }

    [Fact]
    public async Task GetAll_BudgetPotFilter_ReturnsReceiptsOfBudgetPot()
    {
        // Act
        var numbers = await GetNumbers(new GetReceiptsFilter { BudgetPotId = _otherBudgetPotId });

        // Assert
        Assert.Equal(["C3C"], numbers);
    }

    [Fact]
    public async Task GetAll_Page_ReturnsPageAndTotalCount()
    {
        // Act
        var result = await MyTask.GetAll("fsr", "2026", new GetReceiptsFilter(), new OffsetPagination(1, 1), CancellationToken.None);

        // Assert
        Assert.Equal(["B2B"], result.Value!.Items.Select(x => x.Number));
        Assert.Equal(3, result.Value.TotalCount);
    }

    [Fact]
    public async Task GetAll_FilteredPage_CountsOnlyMatchingReceipts()
    {
        // Act
        var result = await MyTask.GetAll("fsr", "2026", new GetReceiptsFilter { CreatorId = "alice" },
            new OffsetPagination(1), CancellationToken.None);

        // Assert
        Assert.Equal(["C3C"], result.Value!.Items.Select(x => x.Number));
        Assert.Equal(2, result.Value.TotalCount);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(101, 0)]
    [InlineData(10, -1)]
    public async Task GetAll_InvalidPagination_ReturnsError(int pageSize, int offset)
    {
        // Act
        var result = await MyTask.GetAll("fsr", "2026", new GetReceiptsFilter(), new OffsetPagination(pageSize, offset), CancellationToken.None);

        // Assert
        Assert.IsType<InvalidOffsetPaginationError>(result.Error);
    }

    [Fact]
    public async Task GetAll_UndefinedPositionState_ReturnsInvalidInput()
    {
        // Act
        var result = await MyTask.GetAll("fsr", "2026", new GetReceiptsFilter { PositionStates = [(ReceiptPositionState)42] },
            AllItems, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("PositionStates", error.Field);
    }

    [Fact]
    public async Task GetAll_UnknownFiscalYear_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.GetAll("fsr", "2030", new GetReceiptsFilter(), AllItems, CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(FiscalYear), "fsr/2030"), result.Error);
    }
}
