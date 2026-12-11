using System.Diagnostics;
using System.Security.Claims;
using eFinanzer.Common.Auth;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Pagination;
using eFinanzer.Common.Pagination.Errors;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipts;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipts.Models;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace eFinanzer.Features.ManageReceipts.Endpoints;

public class GetReceiptsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapGet("/manage-receipts/list-receipts", Handle)
            .WithName("GetReceipts")
            .WithTags("ManageReceipts");

    private static async Task<Results<
        Ok<Page<GetReceiptListDto>>,
        BadRequest<InvalidOffsetPaginationError>,
        BadRequest<InvalidInputError>,
        NotFound<NotFoundError>>> Handle(
        [FromQuery] string accountingUnitKey,
        [FromQuery] string fiscalYearKey,
        [AsParameters] GetReceiptsFilter filter,
        [AsParameters] OffsetPagination pagination,
        IGetReceiptsTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        user.CreateClaimBuilder()
            .ForAccountingUnit(accountingUnitKey)
            .MustBeOneOf(GroupRules.GetViewReceiptsGroups(accountingUnitKey))
            .Validate();

        var result = await task.GetAll(accountingUnitKey, fiscalYearKey, filter, pagination, ct);
        if (result.IsSuccess)
            return TypedResults.Ok(result.Value);

        return result.Error switch
        {
            InvalidOffsetPaginationError error => TypedResults.BadRequest(error),
            InvalidInputError error => TypedResults.BadRequest(error),
            NotFoundError error => TypedResults.NotFound(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
