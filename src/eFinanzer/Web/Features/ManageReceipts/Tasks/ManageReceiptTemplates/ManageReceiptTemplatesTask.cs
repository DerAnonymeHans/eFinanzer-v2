using System.Text;
using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Common.Tasks.HandleFileStorage;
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
    /// Path of the template to render a document with, relative to the file storage. It is the first existing one of, in
    /// this order: the accounting unit's template for the budget pot type, the accounting unit's template for both
    /// types, the default template for the budget pot type, the default template for both types.
    /// </summary>
    /// <param name="accountingUnitKey">Must exist in the database, so it is safe to use in a path</param>
    /// <param name="budgetPotType">Type of the budget pot of the receipt</param>
    /// <returns>The path, a <see cref="NotFoundError"/> if there is none of these templates, an
    /// <see cref="InvalidInputError"/> or a <see cref="LoadReceiptTemplateError"/></returns>
    Result<string> FindPath(string accountingUnitKey, ReceiptDocumentType documentType, BudgetPotType budgetPotType);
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
    ILogger<ManageReceiptTemplatesTask> logger
    ) : IManageReceiptTemplatesTask
{
    public const long MaxSizeInBytes = 1024 * 1024;
    public const string TemplateField = "Template";
    public const string BudgetPotTypeField = "BudgetPotType";
    public const string DocumentTypeField = "DocumentType";
    public const string TemplateEntity = "ReceiptTemplate";
    public const string Extension = ".typ";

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

    public Result<string> FindPath(string accountingUnitKey, ReceiptDocumentType documentType,
        BudgetPotType budgetPotType)
    {
        var validationResult = ValidateTypes(documentType, budgetPotType);
        if (validationResult.IsError)
            return validationResult.Error;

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

    /// <summary>
    /// Used in the file names of templates and rendered documents
    /// </summary>
    public static string GetDocumentName(ReceiptDocumentType documentType) => documentType switch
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
