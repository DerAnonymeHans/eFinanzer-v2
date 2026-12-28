using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Integrations.PdfSeal;
using eFinanzer.Common.Integrations.PdfSeal.Errors;
using eFinanzer.Common.Integrations.Typst;
using eFinanzer.Common.Integrations.Typst.Errors;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Common.Tasks.RenderPdf;
using eFinanzer.Features.ManageAccountingUnits.Tasks.ManageAccountingUnitLogo;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptDocuments;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptDocuments.Models;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Models;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates;
using eFinanzer.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageReceipts.Tasks;

public class ManageReceiptDocumentsTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private static readonly byte[] Template = "#let data = json(bytes(sys.inputs.jsonInput))\n= Beleg #data.number"u8.ToArray();

    private static readonly byte[] Pdf = "%PDF-1.7"u8.ToArray();
    private static readonly ReceiptDocumentUserDto User = new() { Username = "carol", Name = "Carol Meier" };

    private readonly TemporaryDirectory _storage = new();
    private readonly FakeTypstRenderClient _typst = new();
    private readonly FakePdfSealer _sealer = new();

    private readonly CommandCounter _commands = new();

    private ManageReceiptDocumentsTask MyTask
    {
        get
        {
            var context = Database.CreateContext(_commands);
            var fileStorageTask = TestFiles.CreateFileStorageTask(_storage.Path);
            return new ManageReceiptDocumentsTask(context,
                new ManageReceiptTemplatesTask(context, fileStorageTask, NullLogger<ManageReceiptTemplatesTask>.Instance),
                CreateSignaturesTask(context),
                new ManageAccountingUnitLogoTask(context, fileStorageTask, NullLogger<ManageAccountingUnitLogoTask>.Instance),
                new RenderPdfTask(fileStorageTask, _typst, NullLogger<RenderPdfTask>.Instance),
                _sealer, new FixedTimeProvider(), NullLogger<ManageReceiptDocumentsTask>.Instance);
        }
    }

    private ManageReceiptSignaturesTask CreateSignaturesTask(EFinanzerDbContext context)
        => new(context, new ManageReceiptFilesTask(context, TestFiles.CreateFileStorageTask(_storage.Path), NullLogger<ManageReceiptFilesTask>.Instance),
            TestReceiptSigner.Create(), new FixedTimeProvider(SignedAt), NullLogger<ManageReceiptSignaturesTask>.Instance);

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
        Assert.Empty(receiptInput.Signatures);
        Assert.Equal(ReceiptDocumentType.Receipt, receiptInput.DocumentType);
        Assert.Equivalent(receiptInput with { DocumentType = ReceiptDocumentType.CashPaymentOrder }, cashPaymentOrderInput, strict: true);
    }

    [Fact]
    public async Task Render_UndefinedDocumentType_ReturnsInvalidInput()
        => Assert.IsType<InvalidInputError>((await MyTask.Render("fsr", "2026", "A1B", (ReceiptDocumentType)42, User,
            CancellationToken.None)).Error);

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

    // More precise than PostgreSQL and ending with a zero, which must not get lost
    private static readonly DateTimeOffset SignedAt = FixedTimeProvider.DefaultNow.AddTicks(1234507);

    private async Task Sign(string userId, string signatureType, ReceiptDocumentType documentType = ReceiptDocumentType.Receipt)
    {
        await using var context = Database.CreateContext();
        var receipt = await context.Receipts.SingleAsync(x => x.Number == "A1B", TestContext.Current.CancellationToken);
        var result = await CreateSignaturesTask(context).Sign(new SignReceiptCommand
        {
            AccountingUnitKey = "fsr",
            FiscalYearKey = "2026",
            Number = "A1B",
            DocumentType = documentType,
            SignatureType = signatureType,
            UpdatedAt = receipt.UpdatedAt,
            UserId = userId,
            UserName = $"{userId} Müller",
            UserRoles = [AccountingUnitRole.FinanceOfficer, AccountingUnitRole.Treasurer],
        }, TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccess, result.Error?.Message);
    }

    private Task<Result<RenderedReceiptDocument>> Render(ReceiptDocumentType documentType = ReceiptDocumentType.Receipt)
    {
        SeedTemplate(null, documentType, null);
        return MyTask.Render("fsr", "2026", "A1B", documentType, User, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Render_SignedDocument_PassesItsActiveSignaturesOnly()
    {
        // Arrange
        await Sign("frank", ReceiptSignatureSlot.FinanceOfficer);
        await Context.ReceiptSignatures.ExecuteUpdateAsync(x => x.SetProperty(s => s.RevokedAt, SignedAt), TestContext.Current.CancellationToken);
        await Sign("carol", ReceiptSignatureSlot.FinanceOfficer);
        await Sign("dave", ReceiptSignatureSlot.SecondFinanceAuthorizedUser);
        await Sign("erin", ReceiptSignatureSlot.FinanceOfficer, ReceiptDocumentType.CashPaymentOrder);

        // Act
        var result = await Render();

        // Assert
        Assert.True(result.IsSuccess, result.Error?.Message);
        var input = Assert.IsType<ReceiptDocumentInput>(_typst.Input);
        Assert.Equal(["carol", "dave"], input.Signatures.Select(x => x.UserId));
        var stored = await Context.ReceiptSignatures.SingleAsync(x => x.UserId == "carol", TestContext.Current.CancellationToken);
        Assert.Equal(stored.ReceiptId, input.ReceiptId);
        Assert.Equivalent(new ReceiptDocumentSignatureDto
        {
            SignatureType = "finance-officer",
            UserId = "carol",
            UserName = "carol Müller",
            UserRoles = ["FinanceOfficer", "Treasurer"],
            SignedAt = "2026-10-19T12:00:00.123450Z",
            Signature = Convert.ToBase64String(stored.Signature),
            KeyId = stored.KeyId,
            DataHash = stored.DataHash,
            HashVersion = 1,
        }, input.Signatures[0], strict: true);
    }

    /// <summary>
    /// Builds the signed text on its own, like someone who only has the printed values
    /// </summary>
    [Fact]
    public async Task Render_SignedDocument_SignatureIsVerifiableWithInputAndPublicKey()
    {
        // Arrange
        await Sign("carol", ReceiptSignatureSlot.FinanceOfficer);

        // Act
        await Render();

        // Assert
        var input = Assert.IsType<ReceiptDocumentInput>(_typst.Input);
        var signature = Assert.Single(input.Signatures);
        (string Name, string Value)[] fields =
        [
            ("ReceiptId", $"{input.ReceiptId}"), ("DocumentType", $"{input.DocumentType}"), ("SignatureType", signature.SignatureType),
            ("UserId", signature.UserId), ("UserName", signature.UserName), ("UserRoles", $"{signature.UserRoles.Length}"),
            .. signature.UserRoles.Select(x => ("UserRole", x)),
            ("SignedAt", signature.SignedAt), ("DataHash", signature.DataHash), ("HashVersion", $"{signature.HashVersion}"),
            ("KeyId", signature.KeyId),
        ];
        var text = string.Concat(fields.Select(x => $"{x.Name}={Encoding.UTF8.GetByteCount(x.Value)}:{x.Value}\n"));
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(TestReceiptSigner.GetPublicKey(TestReceiptSigner.PrivateKey)), out _);
        Assert.True(key.VerifyData(Encoding.UTF8.GetBytes(text), Convert.FromBase64String(signature.Signature), HashAlgorithmName.SHA384));
    }

    [Theory]
    [InlineData("""UPDATE "Receipts" SET "Purpose" = 'Anders'""")]
    [InlineData("""UPDATE "ReceiptPositions" SET "Amount" = 1""")]
    [InlineData("""UPDATE "ReceiptSignatures" SET "UserName" = 'Mallory'""")]
    [InlineData("""UPDATE "ReceiptSignatures" SET "KeyId" = 'unknown'""")]
    public async Task Render_DataAlteredInDatabase_FailsWithoutRendering(string sql)
    {
        // Arrange
        await Sign("carol", ReceiptSignatureSlot.FinanceOfficer);
        await Context.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken);

        // Act
        var result = await Render();

        // Assert
        Assert.Equal(new InvalidReceiptSignatureError(ReceiptDocumentType.Receipt, "finance-officer", "carol"), result.Error);
        Assert.Null(_typst.Input);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Render_SignedDocument_IsAlwaysSealed(bool isConfigured)
    {
        // Arrange
        _sealer.IsConfigured = isConfigured;
        await Sign("carol", ReceiptSignatureSlot.FinanceOfficer);
        await Sign("dave", ReceiptSignatureSlot.SecondFinanceAuthorizedUser);

        // Act
        var result = await Render();

        // Assert
        Assert.Equal(FakePdfSealer.SealedPdf, result.Value!.Content);
        Assert.Equal("Unterschrieben von carol Müller (carol), dave Müller (dave)", _sealer.Reason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Render_UnsignedDocument_IsSealedIfConfigured(bool isConfigured)
    {
        // Arrange
        _sealer.IsConfigured = isConfigured;
        await Sign("erin", ReceiptSignatureSlot.FinanceOfficer, ReceiptDocumentType.CashPaymentOrder);

        // Act
        var result = await Render();

        // Assert
        Assert.Equal(isConfigured ? FakePdfSealer.SealedPdf : Pdf, result.Value!.Content);
        Assert.Null(_sealer.Reason);
    }

    [Fact]
    public async Task Render_SealingFails_ReturnsItsError()
    {
        // Arrange
        _sealer.Error = new PdfSealError("invalid PDF");
        await Sign("carol", ReceiptSignatureSlot.FinanceOfficer);

        // Act & Assert
        Assert.Equal(_sealer.Error, (await Render()).Error);
    }

    private class FakePdfSealer : IPdfSealer
    {
        public static readonly byte[] SealedPdf = "%PDF-1.7 sealed"u8.ToArray();

        public bool IsConfigured { get; set; }
        public Error? Error { get; set; }
        public string? Reason { get; private set; }

        public Task<Result<byte[]>> Seal(byte[] pdf, string? reason, CancellationToken ct)
        {
            Assert.Equal(Pdf, pdf);
            Reason = reason;
            return Task.FromResult(Error is null ? Result<byte[]>.Ok(SealedPdf) : Error);
        }

        public Result<PdfSealValidation> Validate(byte[] pdf) => throw new NotSupportedException();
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
