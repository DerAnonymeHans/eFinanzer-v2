using System.Diagnostics;
using System.Security.Claims;
using eFinanzer.Common.Auth;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.GetBudget;
using eFinanzer.Features.ManageBudgets.Tasks.GetBudget.Models;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace eFinanzer.Features.ManageBudgets.Endpoints;

public class GetBudgetEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapGet("/manage-budgets/get-budget", Handle)
            .WithName("GetBudget")
            .WithTags("ManageBudgets");

    private static async Task<Results<
        Ok<GetBudgetDto>,
        NotFound<NotFoundError>>> Handle(
        [FromQuery] string accountingUnitKey,
        [FromQuery] string fiscalYearKey,
        [FromQuery] string key,
        IGetBudgetTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        user.CreateClaimBuilder()
            .ForAccountingUnit(accountingUnitKey)
            .MustBeOneOf(GroupRules.GetViewBudgetsGroups(accountingUnitKey))
            .Validate();

        var result = await task.Get(accountingUnitKey, fiscalYearKey, key, ct);
        if (result.IsSuccess)
            return TypedResults.Ok(result.Value);

        return result.Error switch
        {
            NotFoundError error => TypedResults.NotFound(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
