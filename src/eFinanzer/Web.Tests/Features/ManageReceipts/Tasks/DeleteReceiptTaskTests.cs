using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.DeleteReceipt;
using eFinanzer.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageReceipts.Tasks;

public class DeleteReceiptTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private DeleteReceiptTask MyTask => new(Database.CreateContext(), NullLogger<DeleteReceiptTask>.Instance);

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        var budgetPots = await SeedFiscalYears(Context, TestContext.Current.CancellationToken);
        Context.Receipts.AddRange(
            Receipt("A1B", budgetPots.Fsr2026, positions: [Position("Bier"), Position("Brot")]),
            Receipt("A1B", budgetPots.Fsr2027, fiscalYearKey: "2027", positions: [Position("Anderes Jahr")]));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Delete_ExistingReceipt_DeletesReceiptAndItsPositions()
    {
        // Act
        var result = await MyTask.Delete("fsr", "2026", "a1b", CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var remaining = await Context.Receipts.Include(x => x.Positions).SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal("2027", remaining.FiscalYearKey);
        Assert.Equal(["Anderes Jahr"], await Context.ReceiptPositions.Select(x => x.Description).ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Delete_UnknownReceipt_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.Delete("fsr", "2026", "Z9Z", CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(Receipt), "fsr/2026/Z9Z"), result.Error);
        Assert.Equal(2, await Context.Receipts.CountAsync(TestContext.Current.CancellationToken));
    }
}
