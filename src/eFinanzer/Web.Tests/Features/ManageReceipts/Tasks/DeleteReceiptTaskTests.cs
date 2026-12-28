using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.DeleteReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles;
using eFinanzer.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageReceipts.Tasks;

public class DeleteReceiptTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private readonly TemporaryDirectory _storage = new();

    private DeleteReceiptTask MyTask
    {
        get
        {
            var context = Database.CreateContext();
            return new DeleteReceiptTask(context, new ManageReceiptFilesTask(context, TestFiles.CreateFileStorageTask(_storage.Path),
                NullLogger<ManageReceiptFilesTask>.Instance),
                NullLogger<DeleteReceiptTask>.Instance);
        }
    }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        var budgetPots = await SeedFiscalYears(Context, TestContext.Current.CancellationToken);
        Context.Receipts.AddRange(
            Receipt("A1B", budgetPots.Fsr2026, positions: [Position("Bier"), Position("Brot")]),
            Receipt("A1B", budgetPots.Fsr2027, fiscalYearKey: "2027", positions: [Position("Anderes Jahr")]));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public override async ValueTask DisposeAsync()
    {
        _storage.Dispose();
        await base.DisposeAsync();
    }

    [Fact]
    public async Task Delete_ReceiptWithFiles_DeletesItsFolderOnly()
    {
        // Arrange
        var receipts = await Context.Receipts.AsTracking().Include(x => x.Positions).OrderBy(x => x.FiscalYearKey)
            .ToListAsync(TestContext.Current.CancellationToken);
        var storage = TestFiles.CreateFileStorageTask(_storage.Path);
        foreach (var receipt in receipts)
        {
            var fileName = $"fsr_{receipt.FiscalYearKey}_A1B_scan.pdf";
            Context.ReceiptFiles.Add(new ReceiptFile { ReceiptId = receipt.Id, FileName = fileName, SizeInBytes = 1, Sha256 = "", CreatorId = "carol" });
            Assert.True((await storage.Save($"accounting-units/fsr/fiscal-years/{receipt.FiscalYearKey}/A1B/{fileName}",
                new MemoryStream([1]), CancellationToken.None)).IsSuccess);
        }
        Context.ReceiptPositionFiles.Add(new ReceiptPositionFile
        {
            ReceiptPositionId = receipts[0].Positions![0].Id, FileName = "b.pdf", SizeInBytes = 1, Sha256 = "", CreatorId = "carol",
        });
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Delete("fsr", "2026", "a1b", CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var fiscalYears = Path.Combine(_storage.Path, "accounting-units", "fsr", "fiscal-years");
        Assert.False(Directory.Exists(Path.Combine(fiscalYears, "2026", "A1B")));
        Assert.True(File.Exists(Path.Combine(fiscalYears, "2027", "A1B", "fsr_2027_A1B_scan.pdf")));
        Assert.Equal(1, await Context.ReceiptFiles.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await Context.ReceiptPositionFiles.CountAsync(TestContext.Current.CancellationToken));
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
