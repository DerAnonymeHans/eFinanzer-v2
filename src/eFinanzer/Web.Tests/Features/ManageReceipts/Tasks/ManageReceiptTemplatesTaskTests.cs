using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates;
using eFinanzer.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageReceipts.Tasks;

public class ManageReceiptTemplatesTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private static readonly byte[] Template = "#let data = json(bytes(sys.inputs.jsonInput))\n= Beleg #data.number"u8.ToArray();

    private readonly TemporaryDirectory _storage = new();

    private ManageReceiptTemplatesTask MyTask
        => new(Database.CreateContext(), TestFiles.CreateFileStorageTask(_storage.Path), NullLogger<ManageReceiptTemplatesTask>.Instance);

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await SeedFiscalYears(Context, TestContext.Current.CancellationToken);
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
}
