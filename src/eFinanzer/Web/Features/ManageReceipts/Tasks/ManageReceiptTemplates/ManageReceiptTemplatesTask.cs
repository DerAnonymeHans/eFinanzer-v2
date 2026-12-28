using System.Text;
using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Integrations.Typst.Errors;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Common.Tasks.HandleFileStorage;
using eFinanzer.Common.Tasks.RenderPdf;
using eFinanzer.Features.ManageAccountingUnits.Tasks.ManageAccountingUnitLogo;
using eFinanzer.Features.ManageBudgets;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipt.Models;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates;

/// <summary>
/// Every method takes the same parameters to identify a template:
/// <list type="bullet">
/// <item><c>accountingUnitKey</c>: the accounting unit the template belongs to, or null for the default template
/// that applies to all accounting units</item>
/// <item><c>documentType</c>: the document the template renders, every type has its own templates</item>
/// <item><c>budgetPotType</c>: the receipts the template is for, income or expenditure, or null for both</item>
/// </list>
/// </summary>
public interface IManageReceiptTemplatesTask
{
    /// <summary>
    /// Stores the Typst template, replacing the current one. It has to be a UTF-8 encoded <c>.typ</c> file of at
    /// most <see cref="ManageReceiptTemplatesTask.MaxSizeInBytes"/>.
    /// </summary>
    Task<Result> Upsert(string? accountingUnitKey, ReceiptDocumentType documentType, BudgetPotType? budgetPotType,
        IFormFile? template, CancellationToken ct);

    /// <summary>
    /// Fails with a <see cref="NotFoundError"/> if the accounting unit or the template does not exist
    /// </summary>
    Task<Result<ReceiptTemplateFile>> Load(string? accountingUnitKey, ReceiptDocumentType documentType,
        BudgetPotType? budgetPotType, CancellationToken ct);

    /// <summary>
    /// The existing templates of all document types of the accounting unit, or the default templates. Templates of the
    /// other level are not included.
    /// </summary>
    Task<Result<List<ReceiptTemplateDto>>> List(string? accountingUnitKey, CancellationToken ct);

    /// <summary>
    /// Fails with a <see cref="NotFoundError"/> if the accounting unit or the template does not exist
    /// </summary>
    Task<Result> Delete(string? accountingUnitKey, ReceiptDocumentType documentType, BudgetPotType? budgetPotType,
        CancellationToken ct);

    /// <summary>
    /// Renders the document of the receipt to a PDF. The template is the first existing one of, in this order: the
    /// accounting unit's template for the budget pot type of the receipt, the accounting unit's template for both
    /// types, the default template for the budget pot type, the default template for both types. Every document type
    /// gets the same <see cref="ReceiptDocumentInput"/>.
    /// </summary>
    /// <remarks>
    /// The logo of the accounting unit is copied into the Typst project root as
    /// <c>accounting-unit-logo.{extension}</c>, its path is passed as <see cref="ReceiptDocumentAccountingUnitDto.LogoPath"/>.
    /// </remarks>
    /// <returns>The PDF, an <see cref="InvalidInputError"/> for an unknown document type, a
    /// <see cref="NotFoundError"/> if the receipt or a template does not exist, a
    /// <see cref="Features.ManageAccountingUnits.Tasks.ManageAccountingUnitLogo.Errors.LoadAccountingUnitLogoError"/>
    /// or <see cref="Common.Tasks.HandleFileStorage.Errors.FileStorageError"/> if the logo cannot be read, a
    /// <see cref="TypstCompilationError"/> or a <see cref="TypstTimeoutError"/></returns>
    Task<Result<RenderedReceiptDocument>> Render(string accountingUnitKey, string fiscalYearKey, string number,
        ReceiptDocumentType documentType, ReceiptDocumentUserDto user, CancellationToken ct);
}

/// <summary>
/// Templates are stored as <c>{document}.typ</c>, <c>{document}.income.typ</c> or <c>{document}.expense.typ</c>,
/// with <c>{document}</c> being <c>receipt</c> or <c>cash-payment-order</c>, in <c>defaults/receipts/</c> or
/// <c>accounting-units/{key}/receipts/</c> of the file storage. The directory is the Typst project root when
/// rendering, see <see cref="Common.Tasks.RenderPdf.IRenderPdfTask"/>, so the templates of all document types can share
/// files next to them.
/// </summary>
public class ManageReceiptTemplatesTask(
    EFinanzerDbContext context,
    IHandleFileStorageTask fileStorageTask,
    IRenderPdfTask renderPdfTask,
    IManageAccountingUnitLogoTask logoTask,
    TimeProvider timeProvider,
    ILogger<ManageReceiptTemplatesTask> logger
    ) : IManageReceiptTemplatesTask
{
    public const long MaxSizeInBytes = 1024 * 1024;
    public const string TemplateField = "Template";
    public const string BudgetPotTypeField = "BudgetPotType";
    public const string DocumentTypeField = "DocumentType";
    public const string TemplateEntity = "ReceiptTemplate";
    public const string Extension = ".typ";

    /// <summary>
    /// Name of the accounting unit logo in the Typst project root, followed by the extension of the stored logo
    /// </summary>
    public const string LogoFileName = "accounting-unit-logo";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public async Task<Result> Upsert(string? accountingUnitKey, ReceiptDocumentType documentType,
        BudgetPotType? budgetPotType, IFormFile? template, CancellationToken ct)
    {
        var validationResult = ValidateTypes(documentType, budgetPotType);
        if (validationResult.IsError)
            return validationResult;

        var contentResult = await ReadAndValidate(template, ct);
        if (contentResult.IsError)
            return contentResult.Error;

        var unitResult = await EnsureAccountingUnitExists(accountingUnitKey, ct);
        if (unitResult.IsError)
            return unitResult;

        var path = GetTemplatePath(accountingUnitKey, documentType, budgetPotType);
        using var content = new MemoryStream(contentResult.Value);
        var saveResult = await fileStorageTask.Save(path, content, ct);
        if (saveResult.IsError)
        {
            logger.LogError("Saving the receipt template {TemplatePath} failed: {Error}", path, saveResult.Error);
            return new SaveReceiptTemplateError(path, saveResult.Error);
        }

        logger.LogInformation("Saved the receipt template {TemplatePath}", path);
        return Result.Ok();
    }

    public async Task<Result<ReceiptTemplateFile>> Load(string? accountingUnitKey, ReceiptDocumentType documentType,
        BudgetPotType? budgetPotType, CancellationToken ct)
    {
        var validationResult = ValidateTypes(documentType, budgetPotType);
        if (validationResult.IsError)
            return validationResult.Error;

        var unitResult = await EnsureAccountingUnitExists(accountingUnitKey, ct);
        if (unitResult.IsError)
            return unitResult.Error;

        var path = GetTemplatePath(accountingUnitKey, documentType, budgetPotType);
        var loadResult = await fileStorageTask.Load(path, ct);
        if (loadResult.IsSuccess)
            return new ReceiptTemplateFile(loadResult.Value, GetFileName(documentType, budgetPotType));

        if (loadResult.Error is NotFoundError)
            return new NotFoundError(TemplateEntity, path);

        logger.LogError("Loading the receipt template {TemplatePath} failed: {Error}", path, loadResult.Error);
        return new LoadReceiptTemplateError(path, loadResult.Error);
    }

    public async Task<Result<List<ReceiptTemplateDto>>> List(string? accountingUnitKey, CancellationToken ct)
    {
        var unitResult = await EnsureAccountingUnitExists(accountingUnitKey, ct);
        if (unitResult.IsError)
            return unitResult.Error;

        // There are only three possible templates per document type and level, so they are looked up directly
        BudgetPotType?[] budgetPotTypes = [null, BudgetPotType.Income, BudgetPotType.Expenditure];
        var templates = new List<ReceiptTemplateDto>();
        foreach (var documentType in Enum.GetValues<ReceiptDocumentType>())
        foreach (var budgetPotType in budgetPotTypes)
        {
            var path = GetTemplatePath(accountingUnitKey, documentType, budgetPotType);
            var pathResult = fileStorageTask.GetAbsolutePath(path);
            if (pathResult.IsError)
            {
                logger.LogError("Resolving the receipt template {TemplatePath} failed: {Error}", path, pathResult.Error);
                return new LoadReceiptTemplateError(path, pathResult.Error);
            }

            var file = new FileInfo(pathResult.Value);
            if (!file.Exists)
                continue;

            templates.Add(new ReceiptTemplateDto
            {
                AccountingUnitKey = accountingUnitKey,
                DocumentType = documentType,
                BudgetPotType = budgetPotType,
                FileName = file.Name,
                SizeInBytes = file.Length,
                UpdatedAt = new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero),
            });
        }

        return templates;
    }

    public async Task<Result> Delete(string? accountingUnitKey, ReceiptDocumentType documentType,
        BudgetPotType? budgetPotType, CancellationToken ct)
    {
        var validationResult = ValidateTypes(documentType, budgetPotType);
        if (validationResult.IsError)
            return validationResult;

        var unitResult = await EnsureAccountingUnitExists(accountingUnitKey, ct);
        if (unitResult.IsError)
            return unitResult;

        var path = GetTemplatePath(accountingUnitKey, documentType, budgetPotType);
        var pathResult = fileStorageTask.GetAbsolutePath(path);
        if (pathResult.IsSuccess && !File.Exists(pathResult.Value))
            return new NotFoundError(TemplateEntity, path);

        // An invalid path cannot occur, the parts are a known accounting unit key and fixed names
        var deleteResult = pathResult.IsError ? pathResult : fileStorageTask.Delete(path);
        if (deleteResult.IsError)
        {
            logger.LogError("Deleting the receipt template {TemplatePath} failed: {Error}", path, deleteResult.Error);
            return new DeleteReceiptTemplateError(path, deleteResult.Error);
        }

        logger.LogInformation("Deleted the receipt template {TemplatePath}", path);
        return Result.Ok();
    }

    public async Task<Result<RenderedReceiptDocument>> Render(string accountingUnitKey, string fiscalYearKey,
        string number, ReceiptDocumentType documentType, ReceiptDocumentUserDto user, CancellationToken ct)
    {
        var validationResult = ValidateTypes(documentType, null);
        if (validationResult.IsError)
            return validationResult.Error;

        var now = timeProvider.GetLocalNow();
        var dataResult = await LoadRenderData(accountingUnitKey, fiscalYearKey, number, DateOnly.FromDateTime(now.DateTime), ct);
        if (dataResult.IsError)
            return dataResult.Error;
        var (receipt, budgetPotType, accountingUnit, fiscalYear) = dataResult.Value;

        var templatePathResult = FindTemplateForRendering(receipt.AccountingUnitKey, documentType, budgetPotType);
        if (templatePathResult.IsError)
            return templatePathResult.Error;
        var templatePath = templatePathResult.Value;

        var logoResult = logoTask.FindPath(receipt.AccountingUnitKey);
        if (logoResult.IsError)
            return logoResult.Error;
        Dictionary<string, string> additionalFiles = [];
        if (logoResult.Value is { } logoPath)
        {
            var logoRootPath = LogoFileName + Path.GetExtension(logoPath);
            additionalFiles[logoRootPath] = logoPath;
            // Paths starting with a slash are relative to the project root in Typst
            accountingUnit = accountingUnit with { LogoPath = $"/{logoRootPath}" };
        }

        var input = new ReceiptDocumentInput
        {
            Receipt = receipt,
            BudgetPotType = budgetPotType,
            AccountingUnit = accountingUnit,
            FiscalYear = fiscalYear,
            User = user,
            Now = now,
        };
        var renderResult = await renderPdfTask.Render(templatePath, input, additionalFiles, ct);
        if (renderResult.IsError)
        {
            // Typst errors are logged by the client
            return renderResult.Error;
        }

        var fileName = $"{receipt.AccountingUnitKey}-{receipt.FiscalYearKey}-{receipt.Number}-{GetDocumentName(documentType)}.pdf";
        logger.LogInformation("Rendered the receipt {AccountingUnitKey}/{FiscalYearKey}/{Number} with {TemplatePath}",
            receipt.AccountingUnitKey, receipt.FiscalYearKey, receipt.Number, templatePath);
        return new RenderedReceiptDocument(renderResult.Value, fileName, templatePath);
    }

    private record RenderData(
        GetReceiptDto Receipt,
        BudgetPotType BudgetPotType,
        ReceiptDocumentAccountingUnitDto AccountingUnit,
        ReceiptDocumentFiscalYearDto FiscalYear);

    /// <summary>
    /// Loads the receipt with everything the templates get in a single query. The name and approval requirement of
    /// the budget pot are chosen like <see cref="DbContextExtensions.GetBudgetPotDetails"/> does.
    /// </summary>
    private async Task<Result<RenderData>> LoadRenderData(string accountingUnitKey, string fiscalYearKey,
        string number, DateOnly today, CancellationToken ct)
    {
        number = ReceiptValidation.NormalizeNumber(number);
        var currentBudgets = context.GetCurrentBudgets(accountingUnitKey, fiscalYearKey, today);

        var data = await context.Receipts
            .Where(x => x.AccountingUnitKey == accountingUnitKey &&
                        x.FiscalYearKey == fiscalYearKey &&
                        x.Number == number)
            .Select(x => new
            {
                Receipt = x,
                Positions = x.Positions!.Select(p => new { Position = p, Files = p.Files!.ToList() }).ToList(),
                Files = x.Files!.ToList(),
                BudgetPotType = x.BudgetPot!.Type,
                BudgetPotVersion = x.BudgetPot.Versions!
                    .OrderByDescending(v => v.BudgetGroup!.BudgetId == currentBudgets.Select(b => (int?)b.Id).FirstOrDefault())
                    .ThenByDescending(v => v.BudgetGroup!.Budget!.CreatedAt)
                    .ThenByDescending(v => v.Id)
                    .Select(v => new { v.Name, v.DoReceiptsRequireApproval })
                    .FirstOrDefault(),
                AccountingUnit = new ReceiptDocumentAccountingUnitDto
                {
                    Key = x.AccountingUnit!.Key,
                    Name = x.AccountingUnit.Name,
                    Description = x.AccountingUnit.Description,
                },
                FiscalYear = new ReceiptDocumentFiscalYearDto
                {
                    Key = x.FiscalYear!.Key,
                    Name = x.FiscalYear.Name,
                    StartDate = x.FiscalYear.StartDate,
                    EndDate = x.FiscalYear.EndDate,
                },
            })
            .AsSingleQuery()
            .FirstOrDefaultAsync(ct);
        if (data is null)
            return new NotFoundError(nameof(Receipt), $"{accountingUnitKey}/{fiscalYearKey}/{number}");

        var receipt = GetReceiptDto.FromEntity(
            data.Receipt with
            {
                Positions = data.Positions.Select(x => x.Position with { Files = x.Files }).ToList(),
                Files = data.Files,
            },
            data.BudgetPotVersion?.Name,
            // Pots no budget contains have no approval requirement
            data.BudgetPotVersion?.DoReceiptsRequireApproval ?? false);
        return new RenderData(receipt, data.BudgetPotType, data.AccountingUnit, data.FiscalYear);
    }

    /// <summary>
    /// The most specific existing template, see <see cref="IManageReceiptTemplatesTask.Render"/>
    /// </summary>
    private Result<string> FindTemplateForRendering(string accountingUnitKey, ReceiptDocumentType documentType,
        BudgetPotType budgetPotType)
    {
        string[] candidates =
        [
            GetTemplatePath(accountingUnitKey, documentType, budgetPotType),
            GetTemplatePath(accountingUnitKey, documentType, null),
            GetTemplatePath(null, documentType, budgetPotType),
            GetTemplatePath(null, documentType, null),
        ];
        foreach (var candidate in candidates)
        {
            var pathResult = fileStorageTask.GetAbsolutePath(candidate);
            if (pathResult.IsError)
            {
                logger.LogError("Resolving the receipt template {TemplatePath} failed: {Error}", candidate, pathResult.Error);
                return new LoadReceiptTemplateError(candidate, pathResult.Error);
            }

            if (File.Exists(pathResult.Value))
                return candidate;
        }

        return new NotFoundError(TemplateEntity, GetTemplatePath(null, documentType, null));
    }

    /// <summary>
    /// Path of the template relative to the file storage
    /// </summary>
    /// <param name="accountingUnitKey">Must exist in the database, so it is safe to use in a path</param>
    public static string GetTemplatePath(string? accountingUnitKey, ReceiptDocumentType documentType,
        BudgetPotType? budgetPotType)
    {
        var directory = accountingUnitKey is null
            ? Path.Combine("defaults", "receipts")
            : Path.Combine("accounting-units", accountingUnitKey, "receipts");
        return Path.Combine(directory, GetFileName(documentType, budgetPotType));
    }

    private static string GetFileName(ReceiptDocumentType documentType, BudgetPotType? budgetPotType)
    {
        var document = GetDocumentName(documentType);
        return budgetPotType switch
        {
            null => $"{document}{Extension}",
            BudgetPotType.Income => $"{document}.income{Extension}",
            BudgetPotType.Expenditure => $"{document}.expense{Extension}",
            _ => throw new ArgumentOutOfRangeException(nameof(budgetPotType), budgetPotType, null),
        };
    }

    private static string GetDocumentName(ReceiptDocumentType documentType) => documentType switch
    {
        ReceiptDocumentType.Receipt => "receipt",
        ReceiptDocumentType.CashPaymentOrder => "cash-payment-order",
        _ => throw new ArgumentOutOfRangeException(nameof(documentType), documentType, null),
    };

    /// <summary>
    /// Query parameters are parsed with <see cref="Enum.TryParse{TEnum}(string, out TEnum)"/>, which also accepts
    /// numbers outside of the defined values
    /// </summary>
    private static Result ValidateTypes(ReceiptDocumentType documentType, BudgetPotType? budgetPotType)
    {
        if (!Enum.IsDefined(documentType))
            return new InvalidInputError(DocumentTypeField, $"Unknown document type '{documentType}'");

        return budgetPotType is null || Enum.IsDefined(budgetPotType.Value)
            ? Result.Ok()
            : new InvalidInputError(BudgetPotTypeField, $"Unknown budget pot type '{budgetPotType}'");
    }

    /// <summary>
    /// Reads the whole template, which is small, so it can be checked to be UTF-8 before it is stored
    /// </summary>
    private static async Task<Result<byte[]>> ReadAndValidate(IFormFile? template, CancellationToken ct)
    {
        if (template is null)
            return new InvalidInputError(TemplateField, "Template is required");

        if (!string.Equals(Path.GetExtension(template.FileName), Extension, StringComparison.OrdinalIgnoreCase))
            return new InvalidInputError(TemplateField, $"Template must be a Typst file ({Extension})");

        if (template.Length == 0)
            return new InvalidInputError(TemplateField, "Template must not be empty");

        if (template.Length > MaxSizeInBytes)
            return new InvalidInputError(TemplateField, $"Template must not be larger than {MaxSizeInBytes / 1024} KB");

        var content = new byte[template.Length];
        await using (var stream = template.OpenReadStream())
        {
            await stream.ReadExactlyAsync(content, ct);
        }

        try
        {
            // Typst only reads UTF-8
            StrictUtf8.GetCharCount(content);
        }
        catch (DecoderFallbackException)
        {
            return new InvalidInputError(TemplateField, "Template must be UTF-8 encoded");
        }

        return content;
    }

    private async Task<Result> EnsureAccountingUnitExists(string? accountingUnitKey, CancellationToken ct)
    {
        if (accountingUnitKey is null)
            return Result.Ok();

        var exists = await context.AccountingUnits.AnyAsync(x => x.Key == accountingUnitKey, ct);
        return exists ? Result.Ok() : new NotFoundError(nameof(AccountingUnit), accountingUnitKey);
    }
}
