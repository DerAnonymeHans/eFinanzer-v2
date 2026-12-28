using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Integrations.PdfSeal;
using eFinanzer.Common.Integrations.PdfSeal.Errors;
using eFinanzer.Common.Integrations.Typst.Errors;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Common.Tasks.RenderPdf;
using eFinanzer.Features.ManageAccountingUnits.Tasks.ManageAccountingUnitLogo;
using eFinanzer.Features.ManageBudgets;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipt.Models;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptDocuments.Models;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptDocuments;

/// <summary>
/// The PDFs of receipts. They are created on every download and not stored.
/// </summary>
public interface IManageReceiptDocumentsTask
{
    /// <summary>
    /// Renders the document of the receipt to a PDF. The template is chosen by
    /// <see cref="IManageReceiptTemplatesTask.FindPath"/>. Every document type gets the same
    /// <see cref="ReceiptDocumentInput"/>, only the signatures differ.
    /// </summary>
    /// <remarks>
    /// The logo of the accounting unit is copied into the Typst project root as
    /// <c>accounting-unit-logo.{extension}</c>, its path is passed as <see cref="ReceiptDocumentAccountingUnitDto.LogoPath"/>.
    /// <para>A signed document is always sealed, see <see cref="IPdfSealer"/>, others only if a seal certificate is
    /// configured. If sealing fails, no PDF is returned.</para>
    /// </remarks>
    /// <returns>The PDF, an <see cref="InvalidInputError"/> for an unknown document type, a
    /// <see cref="NotFoundError"/> if the receipt or a template does not exist, a
    /// <see cref="Features.ManageAccountingUnits.Tasks.ManageAccountingUnitLogo.Errors.LoadAccountingUnitLogoError"/>
    /// or <see cref="Common.Tasks.HandleFileStorage.Errors.FileStorageError"/> if the logo cannot be read, a
    /// <see cref="TypstCompilationError"/>, a <see cref="TypstTimeoutError"/>, an
    /// <see cref="InvalidReceiptSignatureError"/> or an error of <see cref="IPdfSealer.Seal"/></returns>
    Task<Result<RenderedReceiptDocument>> Render(string accountingUnitKey, string fiscalYearKey, string number,
        ReceiptDocumentType documentType, ReceiptDocumentUserDto user, CancellationToken ct);

    /// <summary>
    /// Checks whether the PDF was created by eFinanzer and not changed since. Does not check whether the receipt was
    /// updated or a signature was withdrawn afterwards.
    /// </summary>
    /// <returns>The outcome, an <see cref="InvalidInputError"/> if the file is missing, empty or too large or a
    /// <see cref="PdfSealConfigurationError"/></returns>
    Task<Result<PdfSealValidation>> Validate(IFormFile? document, CancellationToken ct);
}

public class ManageReceiptDocumentsTask(
    EFinanzerDbContext context,
    IManageReceiptTemplatesTask templatesTask,
    IManageReceiptSignaturesTask signaturesTask,
    IManageAccountingUnitLogoTask logoTask,
    IRenderPdfTask renderPdfTask,
    IPdfSealer pdfSealer,
    TimeProvider timeProvider,
    ILogger<ManageReceiptDocumentsTask> logger
    ) : IManageReceiptDocumentsTask
{
    public const long MaxUploadSizeInBytes = 20 * 1024 * 1024;
    private const string DocumentField = "Document";
    private const string DocumentTypeField = "DocumentType";

    /// <summary>
    /// Name of the accounting unit logo in the Typst project root, followed by the extension of the stored logo
    /// </summary>
    public const string LogoFileName = "accounting-unit-logo";

    public async Task<Result<RenderedReceiptDocument>> Render(string accountingUnitKey, string fiscalYearKey,
        string number, ReceiptDocumentType documentType, ReceiptDocumentUserDto user, CancellationToken ct)
    {
        // Query parameters may contain numbers outside of the defined values
        if (!Enum.IsDefined(documentType))
            return new InvalidInputError(DocumentTypeField, $"Unknown document type '{documentType}'");

        var now = timeProvider.GetLocalNow();
        var dataResult = await LoadRenderData(accountingUnitKey, fiscalYearKey, number, documentType, DateOnly.FromDateTime(now.DateTime), ct);
        if (dataResult.IsError)
            return dataResult.Error;
        var (receiptId, receipt, budgetPotType, accountingUnit, fiscalYear, signatures) = dataResult.Value;

        var templatePathResult = templatesTask.FindPath(receipt.AccountingUnitKey, documentType, budgetPotType);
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
            ReceiptId = receiptId,
            DocumentType = documentType,
            Signatures = signatures,
        };
        var renderResult = await renderPdfTask.Render(templatePath, input, additionalFiles, ct);
        if (renderResult.IsError)
        {
            // Typst errors are logged by the client
            return renderResult.Error;
        }

        var pdf = renderResult.Value;
        if (signatures.Length > 0 || pdfSealer.IsConfigured)
        {
            var sealResult = await pdfSealer.Seal(pdf, GetSealReason(signatures), ct);
            if (sealResult.IsError)
                return sealResult.Error;
            pdf = sealResult.Value;
        }

        var fileName = $"{receipt.AccountingUnitKey}-{receipt.FiscalYearKey}-{receipt.Number}-{ManageReceiptTemplatesTask.GetDocumentName(documentType)}.pdf";
        logger.LogInformation("Rendered the receipt {AccountingUnitKey}/{FiscalYearKey}/{Number} with {TemplatePath}",
            receipt.AccountingUnitKey, receipt.FiscalYearKey, receipt.Number, templatePath);
        return new RenderedReceiptDocument(pdf, fileName, templatePath);
    }

    public async Task<Result<PdfSealValidation>> Validate(IFormFile? document, CancellationToken ct)
    {
        if (document is null || document.Length == 0)
            return new InvalidInputError(DocumentField, "File is required and must not be empty");

        if (document.Length > MaxUploadSizeInBytes)
            return new InvalidInputError(DocumentField, $"File must not be larger than {MaxUploadSizeInBytes / 1024 / 1024} MB");

        using var content = new MemoryStream((int)document.Length);
        await document.CopyToAsync(content, ct);
        return pdfSealer.Validate(content.ToArray());
    }

    private static string? GetSealReason(ReceiptDocumentSignatureDto[] signatures) => signatures.Length == 0
        ? null
        : $"Unterschrieben von {string.Join(", ", signatures.Select(x => $"{x.UserName} ({x.UserId})"))}";

    private record RenderData(
        int ReceiptId,
        GetReceiptDto Receipt,
        BudgetPotType BudgetPotType,
        ReceiptDocumentAccountingUnitDto AccountingUnit,
        ReceiptDocumentFiscalYearDto FiscalYear,
        ReceiptDocumentSignatureDto[] Signatures);

    /// <summary>
    /// Loads the receipt with everything the templates get and verifies the signatures. It has to be a single query,
    /// otherwise a concurrent update looks like an altered receipt. The name and approval requirement of
    /// the budget pot are chosen like <see cref="DbContextExtensions.GetBudgetPotDetails"/> does.
    /// </summary>
    private async Task<Result<RenderData>> LoadRenderData(string accountingUnitKey, string fiscalYearKey,
        string number, ReceiptDocumentType documentType, DateOnly today, CancellationToken ct)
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
                Signatures = context.ReceiptSignatures
                    .Where(s => s.ReceiptId == x.Id && s.DocumentType == documentType && s.RevokedAt == null)
                    .OrderBy(s => s.SignedAt)
                    .ThenBy(s => s.Id)
                    .ToList(),
            })
            .AsSingleQuery()
            .FirstOrDefaultAsync(ct);
        if (data is null)
            return new NotFoundError(nameof(Receipt), $"{accountingUnitKey}/{fiscalYearKey}/{number}");

        var entity = data.Receipt with
        {
            Positions = data.Positions.Select(x => x.Position with { Files = x.Files }).ToList(),
            Files = data.Files,
        };
        if (data.Signatures.FirstOrDefault(x => !signaturesTask.IsValid(x, entity)) is { } invalid)
            return new InvalidReceiptSignatureError(invalid.DocumentType, invalid.SignatureType, invalid.UserId);

        var receipt = GetReceiptDto.FromEntity(
            entity,
            data.BudgetPotVersion?.Name,
            // Pots no budget contains have no approval requirement
            data.BudgetPotVersion?.DoReceiptsRequireApproval ?? false);
        return new RenderData(entity.Id, receipt, data.BudgetPotType, data.AccountingUnit, data.FiscalYear,
            data.Signatures.Select(ReceiptDocumentSignatureDto.FromEntity).ToArray());
    }
}
