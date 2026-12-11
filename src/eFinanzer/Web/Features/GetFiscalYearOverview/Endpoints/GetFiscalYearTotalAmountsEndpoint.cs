using System.Diagnostics;
using System.Security.Claims;
using eFinanzer.Common.Auth;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.GetFiscalYearOverview.Tasks.GetFiscalYearTotalAmounts;
using eFinanzer.Features.GetFiscalYearOverview.Tasks.GetFiscalYearTotalAmounts.Models;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace eFinanzer.Features.GetFiscalYearOverview.Endpoints;

public class GetFiscalYearTotalAmountsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapGet("/get-fiscal-year-overview/get-total-amounts", Handle)
            .WithName("GetFiscalYearTotalAmounts")
            .WithTags("GetFiscalYearOverview");

    private static async Task<Results<
        Ok<GetFiscalYearTotalAmountsDto>,
        NotFound<NotFoundError>>> Handle(
        [FromQuery] string accountingUnitKey,
        [FromQuery] string fiscalYearKey,
        IGetFiscalYearTotalAmountsTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        user.CreateClaimBuilder()
            .ForAccountingUnit(accountingUnitKey)
            .MustBeOneOf(GroupRules.GetViewReceiptsGroups(accountingUnitKey))
            .Validate();

        var result = await task.GetTotals(accountingUnitKey, fiscalYearKey, ct);
        if (result.IsSuccess)
            return TypedResults.Ok(result.Value);

        return result.Error switch
        {
            NotFoundError error => TypedResults.NotFound(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
