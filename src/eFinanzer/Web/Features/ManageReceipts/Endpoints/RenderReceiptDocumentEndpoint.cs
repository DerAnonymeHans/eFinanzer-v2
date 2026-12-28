using System.Diagnostics;
using System.Net.Mime;
using System.Security.Claims;
using eFinanzer.Common.Auth;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Integrations.PdfSeal.Errors;
using eFinanzer.Common.Integrations.Typst.Errors;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Common.Tasks.HandleFileStorage.Errors;
using eFinanzer.Features.ManageAccountingUnits.Tasks.ManageAccountingUnitLogo.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptDocuments;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptDocuments.Models;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates.Errors;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace eFinanzer.Features.ManageReceipts.Endpoints;

/// <summary>
/// Renders a document of the receipt with the most specific template, see
/// <see cref="IManageReceiptDocumentsTask.Render"/>
/// </summary>
public class RenderReceiptDocumentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapGet("/manage-receipts/render-receipt-document", Handle)
            .WithName("RenderReceiptDocument")
            .WithTags("ManageReceipts")
            .Produces(StatusCodes.Status200OK, typeof(byte[]), MediaTypeNames.Application.Pdf);

    /// <param name="documentType">The document to render</param>
    private static async Task<Results<
        FileContentHttpResult,
        BadRequest<InvalidInputError>,
        NotFound<NotFoundError>,
        UnprocessableEntity<TypstCompilationError>,
        // Results takes at most six types, so the server errors share one
        InternalServerError<Error>>> Handle(
        [FromQuery] string accountingUnitKey,
        [FromQuery] string fiscalYearKey,
        [FromQuery] string number,
        [FromQuery] ReceiptDocumentType documentType,
        IManageReceiptDocumentsTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        user.CreateClaimBuilder()
            .ForAccountingUnit(accountingUnitKey)
            .MustBeOneOf(GroupRules.GetViewReceiptsGroups(accountingUnitKey))
            .Validate();

        var result = await task.Render(accountingUnitKey, fiscalYearKey, number, documentType,
            ReceiptDocumentUserDto.FromClaims(user), ct);
        if (result.IsSuccess)
            return TypedResults.File(result.Value.Content, MediaTypeNames.Application.Pdf, result.Value.FileName);

        return result.Error switch
        {
            InvalidInputError error => TypedResults.BadRequest(error),
            NotFoundError error => TypedResults.NotFound(error),
            // The template does not fit the data, which whoever maintains the template has to fix
            TypstCompilationError error => TypedResults.UnprocessableEntity(error),
            LoadReceiptTemplateError or LoadAccountingUnitLogoError or FileStorageError or TypstTimeoutError
                or InvalidReceiptSignatureError or PdfSealConfigurationError or PdfSealError
                => TypedResults.InternalServerError(result.Error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
