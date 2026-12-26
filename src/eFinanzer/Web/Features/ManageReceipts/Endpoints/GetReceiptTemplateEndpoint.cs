using System.Diagnostics;
using System.Net.Mime;
using System.Security.Claims;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates.Errors;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace eFinanzer.Features.ManageReceipts.Endpoints;

/// <summary>
/// Downloads the Typst source of the template
/// </summary>
public class GetReceiptTemplateEndpoint : IEndpoint
{
    private const string ContentType = $"{MediaTypeNames.Text.Plain}; charset=utf-8";

    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapGet("/manage-receipts/get-receipt-template", Handle)
            .WithName("GetReceiptTemplate")
            .WithTags("ManageReceipts")
            .Produces(StatusCodes.Status200OK, typeof(Stream), MediaTypeNames.Text.Plain);

    /// <param name="accountingUnitKey">Without one, the default template is loaded</param>
    /// <param name="documentType">The document the template renders</param>
    /// <param name="budgetPotType">Without one, the template for income and expenditure receipts is loaded</param>
    private static async Task<Results<
        FileStreamHttpResult,
        BadRequest<InvalidInputError>,
        NotFound<NotFoundError>,
        InternalServerError<LoadReceiptTemplateError>>> Handle(
        [FromQuery] string? accountingUnitKey,
        [FromQuery] ReceiptDocumentType documentType,
        [FromQuery] BudgetPotType? budgetPotType,
        IManageReceiptTemplatesTask task,
        ClaimsPrincipal user,
        HttpResponse response,
        CancellationToken ct)
    {
        ReceiptTemplateAuthorization.ValidateView(user, accountingUnitKey);

        var result = await task.Load(accountingUnitKey, documentType, budgetPotType, ct);
        if (result.IsSuccess)
        {
            response.Headers.XContentTypeOptions = "nosniff";
            return TypedResults.Stream(result.Value.Content, ContentType, result.Value.FileName);
        }

        return result.Error switch
        {
            InvalidInputError error => TypedResults.BadRequest(error),
            NotFoundError error => TypedResults.NotFound(error),
            LoadReceiptTemplateError error => TypedResults.InternalServerError(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
