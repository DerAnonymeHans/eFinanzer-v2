using System.Data.Common;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Integrations.Typst;
using eFinanzer.Common.Integrations.Typst.Errors;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Common.Tasks.RenderPdf;
using eFinanzer.Features.ManageAccountingUnits.Tasks.ManageAccountingUnitLogo;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates.Models;
using eFinanzer.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageReceipts.Tasks;

public class ManageReceiptTemplatesTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private static readonly byte[] Template = "#let data = json(bytes(sys.inputs.jsonInput))\n= Beleg #data.number"u8.ToArray();

    private static readonly byte[] Pdf = "%PDF-1.7"u8.ToArray();
    private static readonly ReceiptDocumentUserDto User = new() { Username = "carol", Name = "Carol Meier" };

    private readonly TemporaryDirectory _storage = new();
    private readonly FakeTypstRenderClient _typst = new();

    private readonly CommandCounter _commands = new();

    private ManageReceiptTemplatesTask MyTask
    {
        get
        {
            var context = Database.CreateContext(_commands);
            var fileStorageTask = TestFiles.CreateFileStorageTask(_storage.Path);
            var timeProvider = new FixedTimeProvider();
            return new ManageReceiptTemplatesTask(context, fileStorageTask,
                new RenderPdfTask(fileStorageTask, _typst, NullLogger<RenderPdfTask>.Instance),
                new ManageAccountingUnitLogoTask(context, fileStorageTask, NullLogger<ManageAccountingUnitLogoTask>.Instance),
                timeProvider, NullLogger<ManageReceiptTemplatesTask>.Instance);
        }
    }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        var budgetPots = await SeedFiscalYears(Context, TestContext.Current.CancellationToken);
        await SeedCurrentBudgets(Context, budgetPots, TestContext.Current.CancellationToken);
        Context.Receipts.Add(Receipt("A1B", budgetPots.Fsr2026, positions: [Position("Bier", -15m)]) with
        {
            Purpose = "Sommerfest",
        });
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public override async ValueTask DisposeAsync()
    {
        _storage.Dispose();
        await base.DisposeAsync();
    }

    private static IFormFile TemplateFile(byte[]? content = null, string fileName = "my-template.typ")
        => TestFiles.CreateFormFile(content ?? Template, fileName);

    private string[] StoredFiles()
        => Directory.GetFiles(_storage.Path, "*", SearchOption.AllDirectories)
            .Select(x => Path.GetRelativePath(_storage.Path, x))
            .Order()
            .ToArray();

    private static async Task<byte[]> ReadAll(Stream stream)
    {
        await using (stream)
        {
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory, TestContext.Current.CancellationToken);
            return memory.ToArray();
        }
    }

    public static TheoryData<string?, ReceiptDocumentType, BudgetPotType?, string> TemplatePaths => new()
    {
        { null, ReceiptDocumentType.Receipt, null, Path.Combine("defaults", "receipts", "receipt.typ") },
        { null, ReceiptDocumentType.Receipt, BudgetPotType.Income, Path.Combine("defaults", "receipts", "receipt.income.typ") },
        { null, ReceiptDocumentType.Receipt, BudgetPotType.Expenditure, Path.Combine("defaults", "receipts", "receipt.expense.typ") },
        { null, ReceiptDocumentType.CashPaymentOrder, null, Path.Combine("defaults", "receipts", "cash-payment-order.typ") },
        { "fsr", ReceiptDocumentType.Receipt, null, Path.Combine("accounting-units", "fsr", "receipts", "receipt.typ") },
        { "fsr", ReceiptDocumentType.Receipt, BudgetPotType.Income, Path.Combine("accounting-units", "fsr", "receipts", "receipt.income.typ") },
        { "fsr", ReceiptDocumentType.Receipt, BudgetPotType.Expenditure, Path.Combine("accounting-units", "fsr", "receipts", "receipt.expense.typ") },
        { "fsr", ReceiptDocumentType.CashPaymentOrder, null, Path.Combine("accounting-units", "fsr", "receipts", "cash-payment-order.typ") },
        { "fsr", ReceiptDocumentType.CashPaymentOrder, BudgetPotType.Income, Path.Combine("accounting-units", "fsr", "receipts", "cash-payment-order.income.typ") },
        { "fsr", ReceiptDocumentType.CashPaymentOrder, BudgetPotType.Expenditure, Path.Combine("accounting-units", "fsr", "receipts", "cash-payment-order.expense.typ") },
    };

    [Theory]
    [MemberData(nameof(TemplatePaths))]
    public async Task UpsertAndLoad_ValidTemplate_StoresUnderPathOfLevelAndTypes(string? accountingUnitKey,
        ReceiptDocumentType documentType, BudgetPotType? budgetPotType, string expectedPath)
    {
        // Act
        var upsertResult = await MyTask.Upsert(accountingUnitKey, documentType, budgetPotType, TemplateFile(), CancellationToken.None);
        var loadResult = await MyTask.Load(accountingUnitKey, documentType, budgetPotType, CancellationToken.None);

        // Assert
        Assert.True(upsertResult.IsSuccess);
        Assert.Equal([expectedPath], StoredFiles());
        Assert.True(loadResult.IsSuccess);
        Assert.Equal(Path.GetFileName(expectedPath), loadResult.Value.FileName);
        Assert.Equal(Template, await ReadAll(loadResult.Value.Content));
    }

    [Fact]
    public async Task Upsert_TemplateExists_ReplacesIt()
    {
        // Arrange
        await MyTask.Upsert("fsr", ReceiptDocumentType.Receipt, null, TemplateFile(), CancellationToken.None);
        var newTemplate = "= Neu"u8.ToArray();

        // Act
        var result = await MyTask.Upsert("fsr", ReceiptDocumentType.Receipt, null, TemplateFile(newTemplate), CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var loadResult = await MyTask.Load("fsr", ReceiptDocumentType.Receipt, null, CancellationToken.None);
        Assert.Equal(newTemplate, await ReadAll(loadResult.Value!.Content));
    }

    public static TheoryData<byte[]?, string> InvalidTemplates => new()
    {
        { null, "template.typ" },
        { Template, "template.txt" },
        { Template, "template.typ.pdf" },
        { [], "template.typ" },
        { new byte[ManageReceiptTemplatesTask.MaxSizeInBytes + 1], "template.typ" },
        // Invalid UTF-8
        { [0x3D, 0x20, 0xC3, 0x28], "template.typ" },
    };

    [Theory]
    [MemberData(nameof(InvalidTemplates))]
    public async Task Upsert_InvalidTemplate_ReturnsInvalidInputAndStoresNothing(byte[]? content, string fileName)
    {
        // Arrange
        var template = content is null ? null : TemplateFile(content, fileName);

        // Act
        var result = await MyTask.Upsert("fsr", ReceiptDocumentType.Receipt, null, template, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal(ManageReceiptTemplatesTask.TemplateField, error.Field);
        Assert.Empty(StoredFiles());
    }

    [Fact]
    public async Task Upsert_UpperCaseExtension_IsAccepted()
    {
        // Act
        var result = await MyTask.Upsert(null, ReceiptDocumentType.Receipt, null, TemplateFile(fileName: "TEMPLATE.TYP"), CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Upsert_UndefinedBudgetPotType_ReturnsInvalidInput()
    {
        // Act
        var result = await MyTask.Upsert("fsr", ReceiptDocumentType.Receipt, (BudgetPotType)42, TemplateFile(), CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal(ManageReceiptTemplatesTask.BudgetPotTypeField, error.Field);
    }

    [Fact]
    public async Task Upsert_UndefinedDocumentType_ReturnsInvalidInput()
    {
        // Act
        var result = await MyTask.Upsert("fsr", (ReceiptDocumentType)42, null, TemplateFile(), CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal(ManageReceiptTemplatesTask.DocumentTypeField, error.Field);
        Assert.Empty(StoredFiles());
    }

    [Fact]
    public async Task Upsert_UnknownAccountingUnit_ReturnsNotFoundAndStoresNothing()
    {
        // Act
        var result = await MyTask.Upsert("unknown", ReceiptDocumentType.Receipt, null, TemplateFile(), CancellationToken.None);

        // Assert
        var error = Assert.IsType<NotFoundError>(result.Error);
        Assert.Equal(nameof(AccountingUnit), error.Entity);
        Assert.Empty(StoredFiles());
    }

    [Fact]
    public async Task Load_NoTemplateOfThisType_ReturnsNotFound()
    {
        // Arrange
        await MyTask.Upsert("fsr", ReceiptDocumentType.Receipt, null, TemplateFile(), CancellationToken.None);

        // Act
        var result = await MyTask.Load("fsr", ReceiptDocumentType.Receipt, BudgetPotType.Income, CancellationToken.None);

        // Assert
        var error = Assert.IsType<NotFoundError>(result.Error);
        Assert.Equal(ManageReceiptTemplatesTask.TemplateEntity, error.Entity);
    }

    [Fact]
    public async Task List_TemplatesOnBothLevels_ReturnsOnlyTheRequestedLevel()
    {
        // Arrange
        await MyTask.Upsert(null, ReceiptDocumentType.Receipt, null, TemplateFile(), CancellationToken.None);
        await MyTask.Upsert("fsr", ReceiptDocumentType.Receipt, BudgetPotType.Income, TemplateFile(), CancellationToken.None);
        await MyTask.Upsert("fsr", ReceiptDocumentType.Receipt, BudgetPotType.Expenditure, TemplateFile(), CancellationToken.None);

        // Act
        var defaultsResult = await MyTask.List(null, CancellationToken.None);
        var unitResult = await MyTask.List("fsr", CancellationToken.None);

        // Assert
        var defaultTemplate = Assert.Single(defaultsResult.Value!);
        Assert.Null(defaultTemplate.AccountingUnitKey);
        Assert.Null(defaultTemplate.BudgetPotType);
        Assert.Equal("receipt.typ", defaultTemplate.FileName);
        Assert.Equal(Template.Length, defaultTemplate.SizeInBytes);

        Assert.Equal([BudgetPotType.Income, BudgetPotType.Expenditure], unitResult.Value!.Select(x => x.BudgetPotType));
        Assert.All(unitResult.Value!, x => Assert.Equal("fsr", x.AccountingUnitKey));
    }

    [Fact]
    public async Task List_TemplatesOfBothDocumentTypes_ReturnsAll()
    {
        // Arrange
        await MyTask.Upsert("fsr", ReceiptDocumentType.Receipt, null, TemplateFile(), CancellationToken.None);
        await MyTask.Upsert("fsr", ReceiptDocumentType.CashPaymentOrder, BudgetPotType.Income, TemplateFile(), CancellationToken.None);

        // Act
        var result = await MyTask.List("fsr", CancellationToken.None);

        // Assert
        Assert.Equal(
            [(ReceiptDocumentType.Receipt, null, "receipt.typ"),
             (ReceiptDocumentType.CashPaymentOrder, BudgetPotType.Income, "cash-payment-order.income.typ")],
            result.Value!.Select(x => (x.DocumentType, x.BudgetPotType, x.FileName)));
    }

    [Fact]
    public async Task Delete_OtherDocumentType_KeepsTemplate()
    {
        // Arrange
        await MyTask.Upsert("fsr", ReceiptDocumentType.Receipt, null, TemplateFile(), CancellationToken.None);

        // Act
        var result = await MyTask.Delete("fsr", ReceiptDocumentType.CashPaymentOrder, null, CancellationToken.None);

        // Assert
        Assert.IsType<NotFoundError>(result.Error);
        Assert.Equal([Path.Combine("accounting-units", "fsr", "receipts", "receipt.typ")], StoredFiles());
    }

    [Fact]
    public async Task List_UnknownAccountingUnit_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.List("unknown", CancellationToken.None);

        // Assert
        Assert.IsType<NotFoundError>(result.Error);
    }

    [Fact]
    public async Task Delete_ExistingTemplate_DeletesOnlyIt()
    {
        // Arrange
        await MyTask.Upsert("fsr", ReceiptDocumentType.Receipt, null, TemplateFile(), CancellationToken.None);
        await MyTask.Upsert("fsr", ReceiptDocumentType.Receipt, BudgetPotType.Income, TemplateFile(), CancellationToken.None);

        // Act
        var result = await MyTask.Delete("fsr", ReceiptDocumentType.Receipt, null, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal([Path.Combine("accounting-units", "fsr", "receipts", "receipt.income.typ")], StoredFiles());
    }

    [Fact]
    public async Task Delete_NoTemplate_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.Delete(null, ReceiptDocumentType.Receipt, BudgetPotType.Expenditure, CancellationToken.None);

        // Assert
        var error = Assert.IsType<NotFoundError>(result.Error);
        Assert.Equal(ManageReceiptTemplatesTask.TemplateEntity, error.Entity);
    }

    private void SeedTemplate(string? accountingUnitKey, ReceiptDocumentType documentType, BudgetPotType? budgetPotType)
    {
        var path = Path.Combine(_storage.Path,
            ManageReceiptTemplatesTask.GetTemplatePath(accountingUnitKey, documentType, budgetPotType));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Template);
    }

    public static TheoryData<(string?, BudgetPotType?)[], string> TemplateFallbacks => new()
    {
        // The receipt is booked on an expenditure pot of fsr
        { [(null, null), (null, BudgetPotType.Expenditure), ("fsr", null), ("fsr", BudgetPotType.Expenditure)],
            Path.Combine("accounting-units", "fsr", "receipts", "cash-payment-order.expense.typ") },
        { [(null, null), (null, BudgetPotType.Expenditure), ("fsr", null), ("fsr", BudgetPotType.Income)],
            Path.Combine("accounting-units", "fsr", "receipts", "cash-payment-order.typ") },
        { [(null, null), (null, BudgetPotType.Expenditure), ("fsr", BudgetPotType.Income)],
            Path.Combine("defaults", "receipts", "cash-payment-order.expense.typ") },
        { [(null, null), (null, BudgetPotType.Income)],
            Path.Combine("defaults", "receipts", "cash-payment-order.typ") },
    };

    [Theory]
    [MemberData(nameof(TemplateFallbacks))]
    public async Task Render_SeveralTemplates_UsesMostSpecificOne((string?, BudgetPotType?)[] templates,
        string expectedPath)
    {
        // Arrange
        foreach (var (accountingUnitKey, budgetPotType) in templates)
            SeedTemplate(accountingUnitKey, ReceiptDocumentType.CashPaymentOrder, budgetPotType);
        // Templates of the other document type are never used
        SeedTemplate("fsr", ReceiptDocumentType.Receipt, BudgetPotType.Expenditure);

        // Act
        var result = await MyTask.Render("fsr", "2026", "A1B", ReceiptDocumentType.CashPaymentOrder, User,
            CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(expectedPath, result.Value.TemplatePath);
        Assert.Equal(Path.Combine(_storage.Path, expectedPath), _typst.MainFilePath);
        // Without a logo the template directory is the project root
        Assert.Equal(Path.GetDirectoryName(Path.Combine(_storage.Path, expectedPath)), _typst.RootDirectory);
        Assert.Equal(Pdf, result.Value.Content);
        Assert.Equal("fsr-2026-A1B-cash-payment-order.pdf", result.Value.FileName);
    }

    [Fact]
    public async Task Render_EveryDocumentType_GetsReceiptUserAndTime()
    {
        // Arrange
        SeedTemplate(null, ReceiptDocumentType.Receipt, null);
        SeedTemplate(null, ReceiptDocumentType.CashPaymentOrder, null);

        // Act
        await MyTask.Render("fsr", "2026", "a1b", ReceiptDocumentType.Receipt, User, CancellationToken.None);
        var receiptInput = Assert.IsType<ReceiptDocumentInput>(_typst.Input);
        await MyTask.Render("fsr", "2026", "a1b", ReceiptDocumentType.CashPaymentOrder, User, CancellationToken.None);
        var cashPaymentOrderInput = Assert.IsType<ReceiptDocumentInput>(_typst.Input);

        // Assert
        Assert.Equal("A1B", receiptInput.Receipt.Number);
        Assert.Equal("Sommerfest", receiptInput.Receipt.Purpose);
        Assert.Equal(-15m, Assert.Single(receiptInput.Receipt.Positions).Amount);
        Assert.Equal("Topf P26", receiptInput.Receipt.BudgetPot.Name);
        Assert.Equal(BudgetPotType.Expenditure, receiptInput.BudgetPotType);
        Assert.Equal("fsr", receiptInput.AccountingUnit.Key);
        Assert.Equal(new DateOnly(2026, 1, 1), receiptInput.FiscalYear.StartDate);
        Assert.Null(receiptInput.AccountingUnit.LogoPath);
        Assert.Equal(User, receiptInput.User);
        Assert.Equal(FixedTimeProvider.DefaultNow, receiptInput.Now);
        Assert.Equivalent(receiptInput, cashPaymentOrderInput, strict: true);
    }

    [Fact]
    public async Task Render_NoTemplate_ReturnsNotFound()
    {
        // Arrange
        SeedTemplate("fsr", ReceiptDocumentType.Receipt, null);

        // Act
        var result = await MyTask.Render("fsr", "2026", "A1B", ReceiptDocumentType.CashPaymentOrder, User,
            CancellationToken.None);

        // Assert
        var error = Assert.IsType<NotFoundError>(result.Error);
        Assert.Equal(ManageReceiptTemplatesTask.TemplateEntity, error.Entity);
        Assert.Null(_typst.Input);
    }

    [Fact]
    public async Task Render_UnknownReceipt_ReturnsNotFound()
    {
        // Arrange
        SeedTemplate(null, ReceiptDocumentType.Receipt, null);

        // Act
        var result = await MyTask.Render("fsr", "2027", "A1B", ReceiptDocumentType.Receipt, User,
            CancellationToken.None);

        // Assert
        var error = Assert.IsType<NotFoundError>(result.Error);
        Assert.Equal(nameof(Receipt), error.Entity);
    }

    [Fact]
    public async Task Render_TypstFails_ReturnsItsError()
    {
        // Arrange
        SeedTemplate(null, ReceiptDocumentType.Receipt, null);
        _typst.Error = new TypstCompilationError("receipt.typ", "error: unknown variable");

        // Act
        var result = await MyTask.Render("fsr", "2026", "A1B", ReceiptDocumentType.Receipt, User,
            CancellationToken.None);

        // Assert
        Assert.IsType<TypstCompilationError>(result.Error);
    }

    [Fact]
    public async Task Render_ValidRequest_LoadsReceiptDataInSingleQuery()
    {
        // Arrange
        SeedTemplate(null, ReceiptDocumentType.Receipt, null);
        var task = MyTask;

        // Act
        var result = await task.Render("fsr", "2026", "A1B", ReceiptDocumentType.Receipt, User, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(1, _commands.Count);
    }

    [Fact]
    public async Task Render_SameReceipt_GetsSameReceiptDataAsGetReceipt()
    {
        // Arrange
        SeedTemplate(null, ReceiptDocumentType.Receipt, null);
        var expected = await new GetReceiptTask(Database.CreateContext(), new FixedTimeProvider())
            .Get("fsr", "2026", "A1B", CancellationToken.None);

        // Act
        await MyTask.Render("fsr", "2026", "A1B", ReceiptDocumentType.Receipt, User, CancellationToken.None);

        // Assert
        var input = Assert.IsType<ReceiptDocumentInput>(_typst.Input);
        Assert.Equivalent(expected.Value, input.Receipt, strict: true);
    }

    [Theory]
    [InlineData("logo.png", "/accounting-unit-logo.png")]
    [InlineData("logo.svg", "/accounting-unit-logo.svg")]
    public async Task Render_AccountingUnitWithLogo_CopiesTemplatesAndLogoToTemporaryRoot(string logoFileName,
        string expectedLogoPath)
    {
        // Arrange
        SeedTemplate("fsr", ReceiptDocumentType.Receipt, null);
        SeedTemplate("fsr", ReceiptDocumentType.CashPaymentOrder, null);
        var templateDirectory = Path.Combine(_storage.Path, "accounting-units", "fsr", "receipts");
        Directory.CreateDirectory(Path.Combine(templateDirectory, "assets"));
        await File.WriteAllTextAsync(Path.Combine(templateDirectory, "assets", "common.typ"), "#let x = 1",
            TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(_storage.Path, "accounting-units", "fsr", logoFileName),
            TestFiles.Png, TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Render("fsr", "2026", "A1B", ReceiptDocumentType.Receipt, User,
            CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var input = Assert.IsType<ReceiptDocumentInput>(_typst.Input);
        Assert.Equal(expectedLogoPath, input.AccountingUnit.LogoPath);

        // The root is a copy of the template directory with the logo, nothing else of the file storage
        Assert.NotEqual(templateDirectory, _typst.RootDirectory);
        Assert.Equal(Path.Combine(_typst.RootDirectory!, "receipt.typ"), _typst.MainFilePath);
        Assert.Equal(
            ["accounting-unit-logo" + Path.GetExtension(logoFileName), Path.Combine("assets", "common.typ"),
                "cash-payment-order.typ", "receipt.typ"],
            _typst.RootFiles);
        Assert.False(Directory.Exists(_typst.RootDirectory), "The temporary root is deleted after rendering");
    }

    [Fact]
    public async Task Render_DefaultTemplateAndLogo_CanReadLogoOfAccountingUnit()
    {
        // Arrange
        SeedTemplate(null, ReceiptDocumentType.Receipt, null);
        Directory.CreateDirectory(Path.Combine(_storage.Path, "accounting-units", "fsr"));
        await File.WriteAllBytesAsync(Path.Combine(_storage.Path, "accounting-units", "fsr", "logo.png"),
            TestFiles.Png, TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Render("fsr", "2026", "A1B", ReceiptDocumentType.Receipt, User,
            CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(["accounting-unit-logo.png", "receipt.typ"], _typst.RootFiles);
    }

    /// <summary>
    /// Counts the SQL commands the context sends
    /// </summary>
    private class CommandCounter : DbCommandInterceptor
    {
        public int Count { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken ct = default)
        {
            Count++;
            return base.ReaderExecutingAsync(command, eventData, result, ct);
        }
    }

    /// <summary>
    /// Records the last call instead of running Typst
    /// </summary>
    private class FakeTypstRenderClient : ITypstRenderClient
    {
        public Error? Error { get; set; }
        public string? MainFilePath { get; private set; }
        public string? RootDirectory { get; private set; }
        public object? Input { get; private set; }

        /// <summary>
        /// Files in the root while Typst ran, relative to it and sorted
        /// </summary>
        public string[] RootFiles { get; private set; } = [];

        public Task<Result<byte[]>> CompilePdf<TInput>(string mainFilePath, string rootDirectory, TInput input,
            CancellationToken ct)
        {
            MainFilePath = mainFilePath;
            RootDirectory = rootDirectory;
            RootFiles = Directory.GetFiles(rootDirectory, "*", SearchOption.AllDirectories)
                .Select(x => Path.GetRelativePath(rootDirectory, x))
                .Order(StringComparer.Ordinal)
                .ToArray();
            Input = input;
            return Task.FromResult(Error is null ? Result<byte[]>.Ok(Pdf) : Error);
        }
    }
}
