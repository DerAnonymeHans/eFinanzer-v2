using System.Diagnostics;
using System.Security.Claims;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates.Models;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace eFinanzer.Features.ManageReceipts.Endpoints;

public class ListReceiptTemplatesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapGet("/manage-receipts/list-receipt-templates", Handle)
            .WithName("ListReceiptTemplates")
            .WithTags("ManageReceipts");

    /// <param name="accountingUnitKey">Without one, the default templates are listed</param>
    private static async Task<Results<
        Ok<List<ReceiptTemplateDto>>,
        NotFound<NotFoundError>,
        InternalServerError<LoadReceiptTemplateError>>> Handle(
        [FromQuery] string? accountingUnitKey,
        IManageReceiptTemplatesTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        ReceiptTemplateAuthorization.ValidateView(user, accountingUnitKey);

        var result = await task.List(accountingUnitKey, ct);
        if (result.IsSuccess)
            return TypedResults.Ok(result.Value);

        return result.Error switch
        {
            NotFoundError error => TypedResults.NotFound(error),
            LoadReceiptTemplateError error => TypedResults.InternalServerError(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
