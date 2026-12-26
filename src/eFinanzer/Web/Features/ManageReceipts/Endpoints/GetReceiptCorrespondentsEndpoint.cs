using System.Diagnostics;
using System.Security.Claims;
using eFinanzer.Common.Auth;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Pagination;
using eFinanzer.Common.Pagination.Errors;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceiptCorrespondents;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceiptCorrespondents.Models;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace eFinanzer.Features.ManageReceipts.Endpoints;

public class GetReceiptCorrespondentsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapGet("/manage-receipts/list-receipt-correspondents", Handle)
            .WithName("GetReceiptCorrespondents")
            .WithTags("ManageReceipts");

    private static async Task<Results<
        Ok<Page<GetReceiptCorrespondentDto>>,
        BadRequest<InvalidOffsetPaginationError>,
        NotFound<NotFoundError>>> Handle(
        [FromQuery] string accountingUnitKey,
        [FromQuery] string? search,
        [AsParameters] OffsetPagination pagination,
        IGetReceiptCorrespondentsTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        user.CreateClaimBuilder()
            .ForAccountingUnit(accountingUnitKey)
            .MustBeOneOf(GroupRules.GetViewReceiptsGroups(accountingUnitKey))
            .Validate();

        var result = await task.GetAll(accountingUnitKey, search, pagination, ct);
        if (result.IsSuccess)
            return TypedResults.Ok(result.Value);

        return result.Error switch
        {
            InvalidOffsetPaginationError error => TypedResults.BadRequest(error),
            NotFoundError error => TypedResults.NotFound(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
