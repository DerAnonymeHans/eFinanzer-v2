using System.Diagnostics;
using System.Security.Claims;
using eFinanzer.Common.Auth;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.ApproveBudget;
using eFinanzer.Features.ManageBudgets.Tasks.ApproveBudget.Errors;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace eFinanzer.Features.ManageBudgets.Endpoints;

public class UnapproveBudgetEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapPost("/manage-budgets/unapprove-budget", Handle)
            .WithName("UnapproveBudget")
            .WithTags("ManageBudgets");

    private static async Task<Results<
        NoContent,
        NotFound<NotFoundError>,
        Conflict<BudgetNotApprovedError>>> Handle(
        [FromQuery] string accountingUnitKey,
        [FromQuery] string fiscalYearKey,
        [FromQuery] string key,
        IApproveBudgetTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        user.CreateClaimBuilder()
            .ForAccountingUnit(accountingUnitKey)
            .MustBeOneOf(GroupRules.GetManageBudgetsGroups(accountingUnitKey))
            .Validate();

        var result = await task.Unapprove(accountingUnitKey, fiscalYearKey, key, ct);
        if (result.IsSuccess)
            return TypedResults.NoContent();

        return result.Error switch
        {
            NotFoundError error => TypedResults.NotFound(error),
            BudgetNotApprovedError error => TypedResults.Conflict(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
