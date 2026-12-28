using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Models;
using eFinanzer.Features.ManageReceipts.Tasks.DeleteReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Models;
using eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt.Models;
using eFinanzer.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageReceipts.Tasks;

/// <summary>
/// Signing, withdrawing and listing signatures, and how updating and deleting the receipt affects them
/// </summary>
public class ManageReceiptSignaturesTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string FinanceOfficer = ReceiptSignatureSlot.FinanceOfficer;
    private const string SecondUser = ReceiptSignatureSlot.SecondFinanceAuthorizedUser;
    private static readonly byte[] Pdf = "%PDF-1.7"u8.ToArray();

    // More precise than PostgreSQL
    private static readonly DateTimeOffset Now = FixedTimeProvider.DefaultNow.AddTicks(1234567);

    private readonly TemporaryDirectory _storage = new();
    private BudgetPots _budgetPots = null!;

    private string ReceiptFolder => Path.Combine(_storage.Path, "accounting-units", "fsr", "fiscal-years", "2026", "A1B");

    /// <summary>
    /// Receipt A1B with a file and two positions, the first one with a file
    /// </summary>
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _budgetPots = await SeedFiscalYears(Context, TestContext.Current.CancellationToken);
        await SeedCurrentBudgets(Context, _budgetPots, TestContext.Current.CancellationToken);
        Context.Receipts.Add(Receipt("A1B", _budgetPots.Fsr2026, positions: [Position("Bier"), Position("Brot")]));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var command = await CreateUpdate();
        var result = await Update(command with
        {
            Files = [new ReceiptFileInput { Content = "a" }],
            Positions = [command.Positions[0] with { Files = [new ReceiptFileInput { Content = "b" }] }, command.Positions[1]],
            Uploads = Uploads(("a", "protokoll.pdf"), ("b", "rechnung.pdf")),
        });
        Assert.True(result.IsSuccess);
    }

    public override async ValueTask DisposeAsync()
    {
        _storage.Dispose();
        await base.DisposeAsync();
    }

    private static FormFileCollection Uploads(params (string Name, string FileName)[] files)
    {
        var collection = new FormFileCollection();
        collection.AddRange(files.Select(x => new FormFile(new MemoryStream(Pdf), 0, Pdf.Length, x.Name, x.FileName)));
        return collection;
    }

    private async Task<Result> Sign(string userId, string signatureType = FinanceOfficer,
        ReceiptDocumentType documentType = ReceiptDocumentType.Receipt, DateTimeOffset? updatedAt = null,
        IReceiptSigner? signer = null, string number = "A1B")
    {
        updatedAt ??= (await LoadReceipt()).UpdatedAt;
        await using var context = Database.CreateContext();
        return await CreateTask(context, signer, Now).Sign(new SignReceiptCommand
        {
            AccountingUnitKey = "fsr",
            FiscalYearKey = "2026",
            Number = number,
            DocumentType = documentType,
            SignatureType = signatureType,
            UpdatedAt = updatedAt.Value,
            UserId = userId,
            UserName = $"{userId} Test",
            UserRoles = [AccountingUnitRole.FinanceOfficer],
        }, CancellationToken.None);
    }

    private async Task<Result> Withdraw(string userId, string signatureType = FinanceOfficer)
    {
        await using var context = Database.CreateContext();
        return await CreateTask(context).Withdraw(new WithdrawReceiptSignatureCommand
        {
            AccountingUnitKey = "fsr",
            FiscalYearKey = "2026",
            Number = "a1b",
            DocumentType = ReceiptDocumentType.Receipt,
            SignatureType = signatureType,
            UserId = userId,
        }, CancellationToken.None);
    }

    private async Task<Result<ReceiptSignatureDto[]>> List(string number = "a1b")
    {
        await using var context = Database.CreateContext();
        return await CreateTask(context).List("fsr", "2026", number, CancellationToken.None);
    }

    private async Task<Result> Update(UpdateReceiptCommand command)
    {
        await using var context = Database.CreateContext();
        return await new UpdateReceiptTask(context, CreateFilesTask(context), CreateTask(context), new FixedTimeProvider(),
            NullLogger<UpdateReceiptTask>.Instance).Update(command, CancellationToken.None);
    }

    private ManageReceiptSignaturesTask CreateTask(eFinanzer.Common.Database.EFinanzerDbContext context,
        IReceiptSigner? signer = null, DateTimeOffset? now = null)
        => new(context, CreateFilesTask(context), signer ?? TestReceiptSigner.Create(),
            new FixedTimeProvider(now ?? FixedTimeProvider.DefaultNow), NullLogger<ManageReceiptSignaturesTask>.Instance);

    private ManageReceiptFilesTask CreateFilesTask(eFinanzer.Common.Database.EFinanzerDbContext context)
        => new(context, TestFiles.CreateFileStorageTask(_storage.Path), NullLogger<ManageReceiptFilesTask>.Instance);

    private async Task<Receipt> LoadReceipt()
    {
        await using var context = Database.CreateContext();
        return await context.Receipts.Include(x => x.Files).Include(x => x.Positions!).ThenInclude(x => x.Files)
            .SingleAsync(x => x.Number == "A1B", TestContext.Current.CancellationToken);
    }

    private Task<List<ReceiptSignature>> LoadSignatures()
        => Context.ReceiptSignatures.OrderBy(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

    /// <summary>
    /// Command that changes nothing
    /// </summary>
    private async Task<UpdateReceiptCommand> CreateUpdate()
    {
        var receipt = await LoadReceipt();
        return new UpdateReceiptCommand
        {
            AccountingUnitKey = "fsr",
            FiscalYearKey = "2026",
            Number = "A1B",
            UserId = "erin",
            UpdatedAt = receipt.UpdatedAt,
            ReceiptAt = receipt.ReceiptAt,
            BookedAt = receipt.BookedAt,
            Purpose = receipt.Purpose,
            PaymentType = receipt.PaymentType,
            BudgetPotKey = receipt.BudgetPotKey,
            Files = receipt.Files!.Select(x => new ReceiptFileInput { Id = x.Id }).ToArray(),
            Positions = receipt.Positions!.OrderBy(x => x.Id).Select(x => new UpdateReceiptPosition
            {
                Id = x.Id,
                Description = x.Description,
                Amount = x.Amount,
                DepositAmount = x.DepositAmount,
                State = x.State,
                Files = x.Files!.Select(f => new ReceiptFileInput { Id = f.Id }).ToArray(),
            }).ToArray(),
        };
    }

    private async Task SignAll()
    {
        Assert.True((await Sign("carol")).IsSuccess);
        Assert.True((await Sign("dave", SecondUser)).IsSuccess);
        Assert.True((await Sign("carol", documentType: ReceiptDocumentType.CashPaymentOrder)).IsSuccess);
    }

    [Fact]
    public async Task Sign_AllSlots_StoresValidSignaturesAndKeepsReceipt()
    {
        // Arrange
        var before = await LoadReceipt();

        // Act
        await SignAll();

        // Assert
        Assert.Equal(
            [
                (ReceiptDocumentType.Receipt, FinanceOfficer, "carol", true),
                (ReceiptDocumentType.Receipt, SecondUser, "dave", true),
                (ReceiptDocumentType.CashPaymentOrder, FinanceOfficer, "carol", true),
            ],
            (await List()).Value!.Select(x => (x.DocumentType, x.SignatureType, x.UserId, x.IsValid)));
        var stored = (await LoadSignatures())[0];
        Assert.Equal("carol Test", stored.UserName);
        Assert.Equal(["FinanceOfficer"], stored.UserRoles);
        Assert.Equal(FixedTimeProvider.DefaultNow.AddTicks(1234560), stored.SignedAt);
        Assert.Equal(before.UpdatedAt, (await LoadReceipt()).UpdatedAt);
    }

    [Fact]
    public async Task Sign_SameUserOrSlotAgain_IsRejected()
    {
        // Arrange
        Assert.True((await Sign("carol")).IsSuccess);

        // Act & Assert
        Assert.Equal(new DocumentAlreadySignedError(ReceiptDocumentType.Receipt, "carol"), (await Sign("carol", SecondUser)).Error);
        Assert.Equal(new SignatureSlotTakenError(ReceiptDocumentType.Receipt, FinanceOfficer), (await Sign("dave")).Error);
        Assert.Single(await LoadSignatures());
    }

    [Fact]
    public async Task Sign_InvalidRequests_AreRejected()
    {
        // Act & Assert
        Assert.IsType<InvalidInputError>((await Sign("carol", "treasurer")).Error);
        Assert.IsType<InvalidInputError>((await Sign("carol", SecondUser, ReceiptDocumentType.CashPaymentOrder)).Error);
        Assert.IsType<ReceiptChangedError>((await Sign("carol", updatedAt: Now.AddDays(-1))).Error);
        Assert.IsType<NotFoundError>((await Sign("carol", number: "Z9Z")).Error);
        Assert.IsType<ReceiptSigningKeyError>((await Sign("carol", signer: TestReceiptSigner.Create(null))).Error);
        Assert.Empty(await LoadSignatures());
    }

    [Fact]
    public async Task Sign_SameSlotConcurrently_OnlyOneSucceeds()
    {
        // Act
        var results = await Task.WhenAll(Enumerable.Range(1, 5).Select(i => Task.Run(() => Sign($"user{i}"))));

        // Assert
        Assert.Single(results, x => x.IsSuccess);
        Assert.All(results.Where(x => x.IsError), x => Assert.IsType<SignatureSlotTakenError>(x.Error));
        Assert.Single(await LoadSignatures());
    }

    [Theory]
    [InlineData("dave", FinanceOfficer)]
    [InlineData("carol", SecondUser)]
    public async Task Database_SecondActiveSignatureForSlotOrUser_IsRejected(string userId, string signatureType)
    {
        // Arrange
        Assert.True((await Sign("carol")).IsSuccess);
        var first = (await LoadSignatures()).Single();

        // Act
        Context.ReceiptSignatures.Add(first with { Id = 0, UserId = userId, SignatureType = signatureType });

        // Assert
        await Assert.ThrowsAsync<DbUpdateException>(() => Context.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("protokoll.pdf")]
    [InlineData("rechnung.pdf")]
    public async Task Sign_MissingOrAlteredFile_IsRejected(string fileName)
    {
        // Arrange
        var path = Path.Combine(ReceiptFolder, fileName);

        // Act
        await File.WriteAllBytesAsync(path, "%PDF-1.8"u8.ToArray(), TestContext.Current.CancellationToken);
        var altered = await Sign("carol");
        File.Delete(path);
        var missing = await Sign("carol");

        // Assert
        Assert.Contains(fileName, Assert.IsType<ReceiptFileAlteredError>(altered.Error).Path);
        Assert.Contains(fileName, Assert.IsType<LoadReceiptFileError>(missing.Error).Path);
        Assert.Empty(await LoadSignatures());
    }

    [Fact]
    public async Task Withdraw_OwnSignature_RevokesOnlyItAndAllowsSigningAgain()
    {
        // Arrange
        await SignAll();

        // Act
        var result = await Withdraw("carol");
        var second = await Withdraw("carol");
        var signAgain = await Sign("carol");

        // Assert
        Assert.True(result.IsSuccess);
        Assert.IsType<NotFoundError>(second.Error);
        Assert.True(signAgain.IsSuccess);
        var signatures = await LoadSignatures();
        Assert.Equal(["carol", null, null, null], signatures.Select(x => x.RevokedBy));
        Assert.Equal(FixedTimeProvider.DefaultNow, signatures[0].RevokedAt);
        Assert.Equal(3, (await List()).Value!.Length);
    }

    [Fact]
    public async Task Withdraw_OtherUsersSignature_ReturnsNotFound()
    {
        // Arrange
        Assert.True((await Sign("carol")).IsSuccess);

        // Act
        var result = await Withdraw("dave");

        // Assert
        Assert.IsType<NotFoundError>(result.Error);
        Assert.Null((await LoadSignatures()).Single().RevokedAt);
    }

    [Fact]
    public async Task Withdraw_OtherSlot_ReturnsNotFound()
    {
        // Arrange
        Assert.True((await Sign("carol")).IsSuccess);

        // Act
        var result = await Withdraw("carol", SecondUser);

        // Assert
        Assert.IsType<NotFoundError>(result.Error);
        Assert.Null((await LoadSignatures()).Single().RevokedAt);
    }

    [Theory]
    [InlineData("""UPDATE "Receipts" SET "Purpose" = 'Anders'""")]
    [InlineData("""UPDATE "ReceiptPositionFiles" SET "Sha256" = repeat('0', 64)""")]
    [InlineData("""UPDATE "ReceiptSignatures" SET "UserName" = 'Mallory'""")]
    [InlineData("""UPDATE "ReceiptSignatures" SET "KeyId" = 'unknown'""")]
    [InlineData("""UPDATE "ReceiptSignatures" SET "HashVersion" = 99""")]
    public async Task List_DataAlteredInDatabase_IsInvalid(string sql)
    {
        // Arrange
        Assert.True((await Sign("carol")).IsSuccess);

        // Act
        await Context.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken);

        // Assert
        Assert.False((await List()).Value!.Single().IsValid);
    }

    [Fact]
    public async Task List_UnknownReceipt_ReturnsNotFound()
        => Assert.IsType<NotFoundError>((await List("Z9Z")).Error);

    [Fact]
    public async Task Update_NothingOrBooking_KeepsSignatures()
    {
        // Arrange
        await SignAll();

        // Act
        var unchanged = await Update(await CreateUpdate());
        var command = await CreateUpdate();
        var booking = await Update(command with
        {
            BookedAt = new DateOnly(2026, 8, 3),
            Positions = command.Positions.Select(x => x with { State = ReceiptPositionState.Planned }).ToArray(),
        });

        // Assert
        Assert.True(unchanged.IsSuccess);
        Assert.True(booking.IsSuccess);
        Assert.Equal([true, true, true], (await List()).Value!.Select(x => x.IsValid));
    }

    private static readonly Dictionary<string, Func<UpdateReceiptCommand, UpdateReceiptCommand>> RevokingChanges = new()
    {
        ["Purpose"] = x => x with { Purpose = "Anders" },
        ["Position comment"] = x => x with { Positions = [x.Positions[0], x.Positions[1] with { Comment = "Neu" }] },
        ["Position added"] = x => x with
        {
            Positions = [.. x.Positions, new UpdateReceiptPosition { Description = "Chips", Amount = 1m, State = ReceiptPositionState.Planned, Files = [] }],
        },
        ["Position removed"] = x => x with { Positions = [x.Positions[0]] },
        ["File removed"] = x => x with { Files = [] },
        ["File added"] = x => x with
        {
            Files = [.. x.Files, new ReceiptFileInput { Content = "c" }], Uploads = Uploads(("c", "neu.pdf")),
        },
        ["Position file replaced"] = x => x with
        {
            Positions = [x.Positions[0] with { Files = [x.Positions[0].Files[0] with { Content = "c" }] }, x.Positions[1]],
            Uploads = new FormFileCollection { new FormFile(new MemoryStream([1, 2]), 0, 2, "c", "neu.pdf") },
        },
    };

    public static TheoryData<string> RevokingChangeNames => new(RevokingChanges.Keys);

    [Theory]
    [MemberData(nameof(RevokingChangeNames))]
    public async Task Update_SignedData_RevokesSignaturesOfBothDocuments(string change)
    {
        // Arrange
        Assert.True((await Sign("frank")).IsSuccess);
        Assert.True((await Withdraw("frank")).IsSuccess);
        await SignAll();

        // Act
        var result = await Update(RevokingChanges[change](await CreateUpdate()));

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Empty((await List()).Value!);
        var signatures = await LoadSignatures();
        // Earlier revocations stay as they are
        Assert.Equal(["frank", "erin", "erin", "erin"], signatures.Select(x => x.RevokedBy));
        Assert.All(signatures, x => Assert.Equal(FixedTimeProvider.DefaultNow, x.RevokedAt));
        // The new hashes match the stored files
        Assert.True((await Sign("carol")).IsSuccess);
        Assert.True((await List()).Value!.Single().IsValid);
    }

    [Fact]
    public async Task Delete_SignedReceipt_DeletesAllSignatures()
    {
        // Arrange
        await SignAll();
        Assert.True((await Withdraw("carol")).IsSuccess);
        await using var context = Database.CreateContext();

        // Act
        var result = await new DeleteReceiptTask(context, CreateFilesTask(context), NullLogger<DeleteReceiptTask>.Instance)
            .Delete("fsr", "2026", "A1B", CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Empty(await LoadSignatures());
    }
}
