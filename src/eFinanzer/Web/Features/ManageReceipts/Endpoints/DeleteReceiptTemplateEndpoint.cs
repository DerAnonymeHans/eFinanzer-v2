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

public class DeleteReceiptTemplateEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapDelete("/manage-receipts/delete-receipt-template", Handle)
            .WithName("DeleteReceiptTemplate")
            .WithTags("ManageReceipts");

    /// <param name="accountingUnitKey">Without one, the default template is deleted</param>
    /// <param name="documentType">The document the template renders</param>
    /// <param name="budgetPotType">Without one, the template for income and expenditure receipts is deleted</param>
    private static async Task<Results<
        NoContent,
        BadRequest<InvalidInputError>,
        NotFound<NotFoundError>,
        InternalServerError<DeleteReceiptTemplateError>>> Handle(
        [FromQuery] string? accountingUnitKey,
        [FromQuery] ReceiptDocumentType documentType,
        [FromQuery] BudgetPotType? budgetPotType,
        IManageReceiptTemplatesTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        ReceiptTemplateAuthorization.ValidateManage(user, accountingUnitKey);

        var result = await task.Delete(accountingUnitKey, documentType, budgetPotType, ct);
        if (result.IsSuccess)
            return TypedResults.NoContent();

        return result.Error switch
        {
            InvalidInputError error => TypedResults.BadRequest(error),
            NotFoundError error => TypedResults.NotFound(error),
            DeleteReceiptTemplateError error => TypedResults.InternalServerError(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
