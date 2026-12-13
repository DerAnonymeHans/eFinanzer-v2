using System.Diagnostics;
using System.Security.Claims;
using eFinanzer.Common.Auth;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Pagination;
using eFinanzer.Common.Pagination.Errors;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.GetBudgets;
using eFinanzer.Features.ManageBudgets.Tasks.GetBudgets.Models;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace eFinanzer.Features.ManageBudgets.Endpoints;

public class GetBudgetsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapGet("/manage-budgets/list-budgets", Handle)
            .WithName("GetBudgets")
            .WithTags("ManageBudgets");

    private static async Task<Results<
        Ok<Page<GetBudgetListDto>>,
        BadRequest<InvalidOffsetPaginationError>,
        NotFound<NotFoundError>>> Handle(
        [FromQuery] string accountingUnitKey,
        [AsParameters] GetBudgetsFilter filter,
        [AsParameters] OffsetPagination pagination,
        IGetBudgetsTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        user.CreateClaimBuilder()
            .ForAccountingUnit(accountingUnitKey)
            .MustBeOneOf(GroupRules.GetViewBudgetsGroups(accountingUnitKey))
            .Validate();

        var result = await task.GetAll(accountingUnitKey, filter, pagination, ct);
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
