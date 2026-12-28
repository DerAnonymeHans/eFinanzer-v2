using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Common.Tasks.HandleFileStorage;
using eFinanzer.Features.ManageReceipts.Models;
using eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt.Models;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipt.Models;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt.Models;
using eFinanzer.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageReceipts.Tasks;

/// <summary>
/// The files are saved by the create and update tasks, so they are tested together with them
/// </summary>
public class ManageReceiptFilesTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private static readonly byte[] Pdf = "%PDF-1.7"u8.ToArray();
    private static readonly byte[] OtherPdf = "%PDF-2.0 other"u8.ToArray();

    private readonly TemporaryDirectory _storage = new();
    private BudgetPots _budgetPots = null!;

    private string GetFolder(string number) => Path.Combine(_storage.Path, "accounting-units", "fsr", "fiscal-years", "2026", number);
    private string ReceiptFolder => GetFolder("A1B");

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _budgetPots = await SeedFiscalYears(Context, TestContext.Current.CancellationToken);
        await SeedCurrentBudgets(Context, _budgetPots, TestContext.Current.CancellationToken);
        Context.Receipts.Add(Receipt("A1B", _budgetPots.Fsr2026, positions: [Position("Getränke & Eis (Größe L)"), Position("../..")]));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public override async ValueTask DisposeAsync()
    {
        _storage.Dispose();
        await base.DisposeAsync();
    }

    private ManageReceiptFilesTask CreateFilesTask(IHandleFileStorageTask? storage = null)
        => new(Database.CreateContext(), storage ?? TestFiles.CreateFileStorageTask(_storage.Path),
            NullLogger<ManageReceiptFilesTask>.Instance);

    private async Task<GetReceiptDto> Load()
        => (await new GetReceiptTask(Database.CreateContext(), new FixedTimeProvider())
            .Get("fsr", "2026", "A1B", CancellationToken.None)).Value!;

    /// <summary>
    /// Command that changes nothing
    /// </summary>
    private async Task<UpdateReceiptCommand> CreateCommand()
    {
        var receipt = await Load();
        return new UpdateReceiptCommand
        {
            AccountingUnitKey = "fsr",
            FiscalYearKey = "2026",
            Number = "a1b",
            UserId = "carol",
            UpdatedAt = receipt.UpdatedAt,
            ReceiptAt = receipt.ReceiptAt,
            Purpose = receipt.Purpose,
            PaymentType = receipt.PaymentType,
            BudgetPotKey = receipt.BudgetPot.Key,
            Files = Keep(receipt.Files),
            Positions = receipt.Positions
                .Select(x => new UpdateReceiptPosition
                {
                    Id = x.Id,
                    Description = x.Description,
                    Amount = x.Amount,
                    State = x.State,
                    Files = Keep(x.Files),
                })
                .ToArray(),
        };
    }

    private static ReceiptFileInput[] Keep(ReceiptFileDto[] files) => files.Select(x => new ReceiptFileInput { Id = x.Id }).ToArray();

    private static ReceiptFileInput New(string content) => new() { Content = content };

    private static FormFileCollection Uploads(params (string Name, string FileName, byte[] Content)[] files)
    {
        var collection = new FormFileCollection();
        collection.AddRange(files.Select(x => new FormFile(new MemoryStream(x.Content), 0, x.Content.Length, x.Name, x.FileName)));
        return collection;
    }

    private async Task<Result> Update(UpdateReceiptCommand command, IHandleFileStorageTask? storage = null)
    {
        var context = Database.CreateContext();
        var time = new FixedTimeProvider();
        var filesTask = new ManageReceiptFilesTask(context, storage ?? TestFiles.CreateFileStorageTask(_storage.Path),
            NullLogger<ManageReceiptFilesTask>.Instance);
        return await new UpdateReceiptTask(context, filesTask, time, NullLogger<UpdateReceiptTask>.Instance)
            .Update(command, CancellationToken.None);
    }

    /// <summary>
    /// Adds one file to the receipt and one to its first position
    /// </summary>
    private async Task<GetReceiptDto> AddFiles()
    {
        var command = await CreateCommand();
        var result = await Update(command with
        {
            Files = [New("a")],
            Positions = [command.Positions[0] with { Files = [New("b")] }, command.Positions[1]],
            Uploads = Uploads(("a", "Protokoll.pdf", Pdf), ("b", "scan.pdf", Pdf)),
        });
        Assert.True(result.IsSuccess);
        return await Load();
    }

    private string[] StoredFiles() => Directory.Exists(ReceiptFolder)
        ? Directory.GetFiles(ReceiptFolder).Select(x => Path.GetFileName(x)!).Order(StringComparer.Ordinal).ToArray()
        : [];

    private Task<byte[]> Read(string fileName)
        => File.ReadAllBytesAsync(Path.Combine(ReceiptFolder, fileName), TestContext.Current.CancellationToken);

    [Fact]
    public async Task Update_NewFiles_KeepTheirNamesAndAreNumbered()
    {
        // Arrange
        var command = await CreateCommand();

        // Act
        var result = await Update(command with
        {
            Files = [New("a"), New("b")],
            Positions =
            [
                command.Positions[0] with { Files = [New("c"), New("d")] },
                command.Positions[1] with { Files = [New("e")] },
                // Has no id yet and the same escaped name as the first one
                new UpdateReceiptPosition { Description = "Getränke / Eis Größe L", Amount = 1m, State = ReceiptPositionState.Planned, Files = [New("f")] },
            ],
            Uploads = Uploads(("a", "Protokoll März.pdf", Pdf), ("b", "scan.pdf", Pdf), ("c", "scan.pdf", Pdf),
                ("d", "Scan.PDF", Pdf), ("e", "foto.jpg", OtherPdf), ("f", "scan.pdf", Pdf)),
        });

        // Assert
        Assert.True(result.IsSuccess);
        var receipt = await Load();
        Assert.Equal(["Protokoll März.pdf", "scan.pdf"], receipt.Files.Select(x => x.FileName));
        Assert.Equal([["scan_2.pdf", "Scan_3.PDF"], ["foto.jpg"], ["scan_4.pdf"]],
            receipt.Positions.OrderBy(x => x.Id).Select(x => x.Files.Select(f => f.FileName).ToArray()));
        Assert.Equal(6, StoredFiles().Length);
        Assert.Equal(OtherPdf, await Read("foto.jpg"));
        Assert.Equal(((long)Pdf.Length, "carol", FixedTimeProvider.DefaultNow),
            (receipt.Files[0].SizeInBytes, receipt.Files[0].CreatorId, receipt.Files[0].CreatedAt));

        async Task<string> GetDownloadName(string fileName)
        {
            var file = (await CreateFilesTask().Load("fsr", "2026", "A1B", fileName, CancellationToken.None)).Value!;
            await file.Content.DisposeAsync();
            return file.FileName;
        }
        Assert.Equal("fsr_2026_A1B_Protokoll-Maerz.pdf", await GetDownloadName("Protokoll März.pdf"));
        Assert.Equal("fsr_2026_A1B_scan.pdf", await GetDownloadName("scan.pdf"));
        Assert.Equal("fsr_2026_A1B_Rechnung_Getraenke-Eis-Groesse-L.pdf", await GetDownloadName("scan_2.pdf"));
        Assert.Equal("fsr_2026_A1B_Rechnung_Getraenke-Eis-Groesse-L_2.pdf", await GetDownloadName("Scan_3.PDF"));
        Assert.Equal("fsr_2026_A1B_Rechnung_Position.jpg", await GetDownloadName("foto.jpg"));
        Assert.Equal("fsr_2026_A1B_Rechnung_Getraenke-Eis-Groesse-L_3.pdf", await GetDownloadName("scan_4.pdf"));
    }

    [Theory]
    [InlineData("../../logo.png", "-..-logo.png")]
    [InlineData("..\\..\\logo.png", "-..-logo.png")]
    [InlineData("C:\\a\0b?.pdf", "C--a-b-.pdf")]
    [InlineData("...pdf", "Datei.pdf")]
    [InlineData("Ma\u0308rz.pdf", "März.pdf")]
    public void GetStorageName_UnsafeName_IsMadeSafe(string uploadName, string expected)
        => Assert.Equal(expected, ReceiptFileNaming.GetStorageName(uploadName, []));

    [Fact]
    public void GetStorageName_LongName_IsTruncated()
        => Assert.Equal($"{new string('a', 100)}_2.pdf",
            ReceiptFileNaming.GetStorageName(new string('a', 300) + ".pdf", [new string('a', 100) + ".pdf"]));

    [Fact]
    public async Task Update_OnlyIds_KeepsFiles()
    {
        // Arrange
        var before = await AddFiles();
        var storedFiles = StoredFiles();
        var command = await CreateCommand();

        // Act
        var result = await Update(command with
        {
            Purpose = "Anders",
            Positions = [command.Positions[0] with { Description = "Umbenannt" }, command.Positions[1]],
        });

        // Assert
        Assert.True(result.IsSuccess);
        var after = await Load();
        Assert.Equal(before.Files, after.Files);
        Assert.Equal(before.Positions[0].Files, after.Positions[0].Files);
        Assert.Equal(storedFiles, StoredFiles());
    }

    [Fact]
    public async Task Update_IdAndContent_ReplacesContent()
    {
        // Arrange
        var before = await AddFiles();
        var receiptFile = Assert.Single(before.Files);
        var positionFile = Assert.Single(before.Positions[0].Files);
        var command = await CreateCommand();

        // Act
        var result = await Update(command with
        {
            Files = [new ReceiptFileInput { Id = receiptFile.Id, Content = "a" }],
            Positions = [command.Positions[0] with { Files = [new ReceiptFileInput { Id = positionFile.Id, Content = "b" }] }, command.Positions[1]],
            Uploads = Uploads(("a", "Neu.png", OtherPdf), ("b", "scan.pdf", OtherPdf)),
        });

        // Assert
        Assert.True(result.IsSuccess);
        var after = await Load();
        var newReceiptFile = Assert.Single(after.Files);
        var newPositionFile = Assert.Single(after.Positions[0].Files);
        Assert.Equal((receiptFile.Id, "Neu.png", (long)OtherPdf.Length),
            (newReceiptFile.Id, newReceiptFile.FileName, newReceiptFile.SizeInBytes));
        Assert.Equal(positionFile.Id, newPositionFile.Id);
        Assert.Equal(OtherPdf, await Read(newPositionFile.FileName));
        // The previous contents are gone
        Assert.Equal(new[] { newReceiptFile.FileName, newPositionFile.FileName }.Order(StringComparer.Ordinal), StoredFiles());
    }

    [Fact]
    public async Task Update_MissingFileAndPosition_DeletesTheirFiles()
    {
        // Arrange
        await AddFiles();
        var command = await CreateCommand();

        // Act
        var withoutReceiptFile = await Update(command with { Files = [] });
        var afterFirst = StoredFiles();
        command = await CreateCommand();
        var withoutPosition = await Update(command with { Positions = [command.Positions[1]] });

        // Assert
        Assert.True(withoutReceiptFile.IsSuccess);
        Assert.Equal(["scan.pdf"], afterFirst);
        Assert.True(withoutPosition.IsSuccess);
        Assert.Empty(StoredFiles());
        Assert.False(await Context.ReceiptFiles.AnyAsync(TestContext.Current.CancellationToken));
        Assert.False(await Context.ReceiptPositionFiles.AnyAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Update_FileOfOtherOwner_ReturnsNotFoundAndChangesNothing()
    {
        // Arrange
        var before = await AddFiles();
        var positionFileId = before.Positions[0].Files[0].Id;
        var command = await CreateCommand();

        // Act
        var unknown = await Update(command with { Files = [new ReceiptFileInput { Id = 99999 }] });
        var otherPosition = await Update(command with
        {
            Positions = [command.Positions[0], command.Positions[1] with { Files = [new ReceiptFileInput { Id = positionFileId }] }],
        });

        // Assert
        Assert.Equal(new NotFoundError(nameof(ReceiptFile), "99999"), unknown.Error);
        Assert.Equal(new NotFoundError(nameof(ReceiptPositionFile), positionFileId.ToString()), otherPosition.Error);
        Assert.Equal(2, StoredFiles().Length);
        Assert.Equal(before.Files, (await Load()).Files);
    }

    [Fact]
    public async Task Update_ReceiptChangedMeanwhile_ReturnsErrorAndKeepsFiles()
    {
        // Arrange
        var outdated = await CreateCommand();
        await AddFiles();

        // Act
        var result = await Update(outdated);

        // Assert
        Assert.Equal(new ReceiptChangedError("fsr", "2026", "A1B"), result.Error);
        Assert.Equal(2, StoredFiles().Length);
    }

    [Fact]
    public async Task Update_InParallel_OnlyOneSucceeds()
    {
        // Arrange
        var command = await CreateCommand();

        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Update(command with
        {
            Files = [New("a")],
            Uploads = Uploads(("a", "scan.pdf", Pdf)),
        })));

        // Assert
        Assert.Single(results, x => x.IsSuccess);
        Assert.All(results.Where(x => x.IsError), x => Assert.IsType<ReceiptChangedError>(x.Error));
        Assert.Single(StoredFiles());
    }

    [Fact]
    public async Task Update_StoringSecondFileFails_KeepsReceiptAndPreviousFiles()
    {
        // Arrange
        var before = await AddFiles();
        var storedFiles = StoredFiles();
        var command = await CreateCommand();
        var realStorage = TestFiles.CreateFileStorageTask(_storage.Path);
        var storage = Substitute.For<IHandleFileStorageTask>();
        storage.Save(Arg.Any<string>(), Arg.Any<Stream>(), Arg.Any<CancellationToken>())
            .Returns(x => x.Arg<string>().Contains("zwei")
                ? Task.FromResult(Result.Fail(new NotFoundError("Disk", "broken")))
                : realStorage.Save(x.Arg<string>(), x.Arg<Stream>(), CancellationToken.None));
        storage.Delete(Arg.Any<string>()).Returns(x => realStorage.Delete(x.Arg<string>()));

        // Act
        var result = await Update(command with
        {
            Purpose = "Anders",
            Files = [new ReceiptFileInput { Id = before.Files[0].Id, Content = "a" }, New("b")],
            Uploads = Uploads(("a", "eins.pdf", OtherPdf), ("b", "zwei.pdf", OtherPdf)),
        }, storage);

        // Assert
        Assert.IsType<SaveReceiptFileError>(result.Error);
        Assert.Equal(storedFiles, StoredFiles());
        var after = await Load();
        Assert.Equal(before.Purpose, after.Purpose);
        Assert.Equal(before.Files, after.Files);
    }

    [Fact]
    public async Task Update_DeletingPreviousFileFails_StillSavesReceipt()
    {
        // Arrange
        await AddFiles();
        var storage = Substitute.For<IHandleFileStorageTask>();
        storage.Delete(Arg.Any<string>()).Returns(Result.Fail(new NotFoundError("Disk", "broken")));

        // Act
        var result = await Update(await CreateCommand() with { Files = [] }, storage);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Empty((await Load()).Files);
    }

    public static TheoryData<string, ReceiptFileInput[], string, long> InvalidFiles => new()
    {
        // Neither id nor content
        { "Files[0]", [new ReceiptFileInput()], "", 0 },
        { "Files[1]", [new ReceiptFileInput { Id = 1 }, new ReceiptFileInput { Id = 1 }], "", 0 },
        // Content that was not uploaded, used twice or not used
        { "Files[0]", [New("b")], "scan.pdf", 1 },
        { "Files[1]", [New("a"), New("a")], "scan.pdf", 1 },
        { "Files", [], "scan.pdf", 1 },
        { "Files", null!, "", 0 },
        { "Files[0]", [New("a")], "scan.svg", 1 },
        { "Files[0]", [New("a")], "scan", 1 },
        { "Files[0]", [New("a")], "scan.pdf", 0 },
        { "Files[0]", [New("a")], "scan.pdf", ReceiptFileValidation.MaxSizeInBytes + 1 },
    };

    [Theory]
    [MemberData(nameof(InvalidFiles))]
    public async Task Update_InvalidFiles_ReturnsInvalidInput(string field, ReceiptFileInput[] files, string uploadName, long size)
    {
        // Arrange
        var uploads = uploadName == "" ? Uploads() : Uploads(("a", uploadName, new byte[size]));
        var command = await CreateCommand();

        // Act
        var ofReceipt = await Update(command with { Files = files, Uploads = uploads });
        var ofPosition = await Update(command with
        {
            Positions = [command.Positions[0], command.Positions[1] with { Files = files }],
            Uploads = uploads,
        });

        // Assert
        Assert.Equal(field, Assert.IsType<InvalidInputError>(ofReceipt.Error).Field);
        // Uploads used by no file belong to no position either
        Assert.Equal(files is [] ? "Files" : $"Positions[1].{field}", Assert.IsType<InvalidInputError>(ofPosition.Error).Field);
        Assert.Empty(StoredFiles());
    }

    [Fact]
    public void Validate_ExistingFileOfNewReceipt_ReturnsInvalidInput()
    {
        // Act
        var result = ReceiptFileValidation.Validate([], [[new ReceiptFileInput { Id = 1 }]], Uploads(), allowExisting: false);

        // Assert
        Assert.Equal("Positions[0].Files[0]", Assert.IsType<InvalidInputError>(result.Error).Field);
    }

    [Fact]
    public void Validate_TotalSizeTooLarge_ReturnsInvalidInput()
    {
        // Arrange
        var content = new byte[ReceiptFileValidation.MaxSizeInBytes];
        var names = Enumerable.Range(0, 6).Select(x => $"file{x}").ToArray();

        // Act
        var atLimit = ReceiptFileValidation.Validate(names[..5].Select(New).ToArray(), [], Uploads(names[..5].Select(x => (x, "a.pdf", content)).ToArray()));
        var aboveLimit = ReceiptFileValidation.Validate(names.Select(New).ToArray(), [], Uploads(names.Select(x => (x, "a.pdf", content)).ToArray()));

        // Assert
        Assert.True(atLimit.IsSuccess);
        Assert.Equal("Files", Assert.IsType<InvalidInputError>(aboveLimit.Error).Field);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Create_WithFiles_StoresAllOrNothing(bool storageFails)
    {
        // Arrange
        IHandleFileStorageTask storage = TestFiles.CreateFileStorageTask(_storage.Path);
        if (storageFails)
        {
            storage = Substitute.For<IHandleFileStorageTask>();
            storage.Save(Arg.Any<string>(), Arg.Any<Stream>(), Arg.Any<CancellationToken>())
                .Returns(Result.Fail(new NotFoundError("Disk", "broken")));
        }
        var context = Database.CreateContext();
        var time = new FixedTimeProvider();
        var task = new CreateReceiptTask(context,
            new ManageReceiptFilesTask(context, storage, NullLogger<ManageReceiptFilesTask>.Instance), time,
            NullLogger<CreateReceiptTask>.Instance);

        // Act
        var result = await task.Create(new CreateReceiptCommand
        {
            AccountingUnitKey = "fsr",
            FiscalYearKey = "2026",
            CreatorId = "carol",
            ReceiptAt = new DateOnly(2026, 7, 20),
            Purpose = "Sommerfest",
            PaymentType = PaymentType.Cash,
            BudgetPotKey = _budgetPots.Fsr2026,
            Files = [New("a")],
            Positions = [new CreateReceiptPosition { Description = "Bier", Amount = -1m, State = ReceiptPositionState.Planned, Files = [New("b")] }],
            Uploads = Uploads(("b", "scan.pdf", OtherPdf), ("a", "scan.pdf", Pdf)),
        }, CancellationToken.None);

        // Assert
        if (storageFails)
        {
            Assert.IsType<SaveReceiptFileError>(result.Error);
            Assert.Equal(1, await Context.Receipts.CountAsync(TestContext.Current.CancellationToken));
            return;
        }
        var number = result.Value!.Number;
        var expected = new[] { "scan.pdf", "scan_2.pdf" };
        Assert.Equal(expected, Directory.GetFiles(GetFolder(number)).Select(x => Path.GetFileName(x)!).Order(StringComparer.Ordinal));
        Assert.Equal(expected[0], (await Context.ReceiptFiles.SingleAsync(TestContext.Current.CancellationToken)).FileName);
        Assert.Equal(expected[1], (await Context.ReceiptPositionFiles.SingleAsync(TestContext.Current.CancellationToken)).FileName);
        Assert.Equal(Pdf, await File.ReadAllBytesAsync(Path.Combine(GetFolder(number), expected[0]), TestContext.Current.CancellationToken));
        Assert.Equal(OtherPdf, await File.ReadAllBytesAsync(Path.Combine(GetFolder(number), expected[1]), TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Load_ExistingFile_ReturnsContent(bool ofPosition)
    {
        // Arrange
        var receipt = await AddFiles();
        var fileName = (ofPosition ? receipt.Positions[0].Files : receipt.Files)[0].FileName;

        // Act
        var result = await CreateFilesTask().Load("fsr", "2026", "a1b", fileName, CancellationToken.None);

        // Assert
        var content = new MemoryStream();
        await using (result.Value!.Content)
            await result.Value.Content.CopyToAsync(content, TestContext.Current.CancellationToken);
        Assert.Equal((ofPosition ? "fsr_2026_A1B_Rechnung_Getraenke-Eis-Groesse-L.pdf" : "fsr_2026_A1B_Protokoll.pdf", "application/pdf"),
            (result.Value.FileName, result.Value.ContentType));
        Assert.Equal(Pdf, content.ToArray());
    }

    [Theory]
    [InlineData("../../../logo.png")]
    [InlineData("unlisted.pdf")]
    public async Task Load_FileWithoutEntry_ReturnsNotFound(string fileName)
    {
        // Arrange
        Directory.CreateDirectory(ReceiptFolder);
        await File.WriteAllBytesAsync(Path.GetFullPath(Path.Combine(ReceiptFolder, fileName)), Pdf, TestContext.Current.CancellationToken);

        // Act
        var result = await CreateFilesTask().Load("fsr", "2026", "A1B", fileName, CancellationToken.None);

        // Assert
        Assert.IsType<NotFoundError>(result.Error);
    }
}
