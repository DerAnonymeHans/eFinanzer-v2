using System.Diagnostics;
using System.Security.Claims;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates.Errors;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace eFinanzer.Features.ManageReceipts.Endpoints;

public class UpsertReceiptTemplateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapPut("/manage-receipts/upsert-receipt-template", Handle)
            .WithName("UpsertReceiptTemplate")
            .WithTags("ManageReceipts")
            // Only the bearer token authenticates, so forms cannot be forged cross site
            .DisableAntiforgery();

    /// <param name="accountingUnitKey">Without one, the default template for all accounting units is stored</param>
    /// <param name="documentType">The document the template renders</param>
    /// <param name="budgetPotType">Without one, the template is used for income and expenditure receipts</param>
    /// <param name="template">The <c>.typ</c> file, sent as multipart/form-data field <c>template</c></param>
    private static async Task<Results<
        NoContent,
        BadRequest<InvalidInputError>,
        NotFound<NotFoundError>,
        InternalServerError<SaveReceiptTemplateError>>> Handle(
        [FromQuery] string? accountingUnitKey,
        [FromQuery] ReceiptDocumentType documentType,
        [FromQuery] BudgetPotType? budgetPotType,
        IFormFile? template,
        IManageReceiptTemplatesTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        ReceiptTemplateAuthorization.ValidateManage(user, accountingUnitKey);

        var result = await task.Upsert(accountingUnitKey, documentType, budgetPotType, template, ct);
        if (result.IsSuccess)
            return TypedResults.NoContent();

        return result.Error switch
        {
            InvalidInputError error => TypedResults.BadRequest(error),
            NotFoundError error => TypedResults.NotFound(error),
            SaveReceiptTemplateError error => TypedResults.InternalServerError(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
