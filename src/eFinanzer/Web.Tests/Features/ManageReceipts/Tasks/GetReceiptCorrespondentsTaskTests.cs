using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Pagination;
using eFinanzer.Common.Pagination.Errors;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceiptCorrespondents;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceiptCorrespondents.Models;
using eFinanzer.Tests.Infrastructure;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageReceipts.Tasks;

public class GetReceiptCorrespondentsTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private static readonly OffsetPagination AllItems = new(100);

    private static readonly ReceiptCorrespondent Mueller = new() { Name = "Getränke Müller", Iban = "DE89370400440532013000", Bank = "Sparkasse" };
    private static readonly ReceiptCorrespondent Copyshop = new() { Name = "Copyshop", Addressline1 = "Straße 1" };
    private static readonly ReceiptCorrespondent Bakery = new() { Name = "Bäckerei 100%_frisch" };

    private GetReceiptCorrespondentsTask MyTask => new(Database.CreateContext());

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        var budgetPots = await SeedFiscalYears(Context, TestContext.Current.CancellationToken);

        Receipt ReceiptOf(string number, ReceiptCorrespondent? correspondent, DateOnly receiptAt, string fiscalYearKey = "2026",
            string accountingUnitKey = "fsr")
        {
            var budgetPotKey = (accountingUnitKey, fiscalYearKey) switch
            {
                ("fsr", "2026") => budgetPots.Fsr2026,
                ("fsr", "2027") => budgetPots.Fsr2027,
                _ => budgetPots.Stura2026,
            };
            return Receipt(number, budgetPotKey, accountingUnitKey, fiscalYearKey) with { Correspondent = correspondent, ReceiptAt = receiptAt };
        }

        Context.Receipts.AddRange(
            ReceiptOf("A1A", Mueller, new DateOnly(2026, 2, 1)),
            ReceiptOf("B2B", Mueller, new DateOnly(2026, 4, 1)),
            ReceiptOf("C3C", Copyshop, new DateOnly(2026, 6, 1)),
            // Same name with another address is another correspondent
            ReceiptOf("D4D", Copyshop with { Addressline1 = "Weg 2" }, new DateOnly(2026, 3, 1)),
            ReceiptOf("E5E", null, new DateOnly(2026, 12, 1)),
            // Receipts of other fiscal years of the unit count too
            ReceiptOf("A1A", Bakery, new DateOnly(2027, 1, 15), fiscalYearKey: "2027"),
            // Receipts of other units do not
            ReceiptOf("A1A", new ReceiptCorrespondent { Name = "StuRa Lieferant" }, new DateOnly(2026, 5, 1), accountingUnitKey: "stura"));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static string Describe(GetReceiptCorrespondentDto correspondent) => $"{correspondent.Name}|{correspondent.Addressline1}";

    [Fact]
    public async Task GetAll_NoSearch_ReturnsDistinctCorrespondentsOfUnitMostRecentFirst()
    {
        // Act
        var result = await MyTask.GetAll("fsr", null, AllItems, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(
            ["Bäckerei 100%_frisch|", "Copyshop|Straße 1", "Getränke Müller|", "Copyshop|Weg 2"],
            result.Value.Items.Select(Describe));
        Assert.Equal(4, result.Value.TotalCount);
    }

    [Fact]
    public async Task GetAll_CorrespondentOfSeveralReceipts_ReturnsLatestDateAndCount()
    {
        // Act
        var result = await MyTask.GetAll("fsr", null, AllItems, CancellationToken.None);

        // Assert
        var mueller = result.Value!.Items.Single(x => x.Name == "Getränke Müller");
        Assert.Equal(new GetReceiptCorrespondentDto
        {
            Name = "Getränke Müller",
            Iban = "DE89370400440532013000",
            Bank = "Sparkasse",
            LastReceiptAt = new DateOnly(2026, 4, 1),
            ReceiptsCount = 2,
        }, mueller);
    }

    [Theory]
    [InlineData("copy", new[] { "Copyshop|Straße 1", "Copyshop|Weg 2" })]
    [InlineData("MÜLLER", new[] { "Getränke Müller|" })]
    [InlineData("3704 0044", new[] { "Getränke Müller|" })]
    [InlineData("0%_", new[] { "Bäckerei 100%_frisch|" })]
    [InlineData("lieferant", new string[0])]
    [InlineData("  ", new[] { "Bäckerei 100%_frisch|", "Copyshop|Straße 1", "Getränke Müller|", "Copyshop|Weg 2" })]
    public async Task GetAll_Search_ReturnsMatchingCorrespondents(string search, string[] expected)
    {
        // Act
        var result = await MyTask.GetAll("fsr", search, AllItems, CancellationToken.None);

        // Assert
        Assert.Equal(expected, result.Value!.Items.Select(Describe));
    }

    [Fact]
    public async Task GetAll_Page_ReturnsPageAndTotalCount()
    {
        // Act
        var result = await MyTask.GetAll("fsr", null, new OffsetPagination(2, 1), CancellationToken.None);

        // Assert
        Assert.Equal(["Copyshop|Straße 1", "Getränke Müller|"], result.Value!.Items.Select(Describe));
        Assert.Equal(4, result.Value.TotalCount);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(101, 0)]
    [InlineData(10, -1)]
    public async Task GetAll_InvalidPagination_ReturnsError(int pageSize, int offset)
    {
        // Act
        var result = await MyTask.GetAll("fsr", null, new OffsetPagination(pageSize, offset), CancellationToken.None);

        // Assert
        Assert.IsType<InvalidOffsetPaginationError>(result.Error);
    }

    [Fact]
    public async Task GetAll_UnknownAccountingUnit_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.GetAll("unknown", null, AllItems, CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(AccountingUnit), "unknown"), result.Error);
    }
}
