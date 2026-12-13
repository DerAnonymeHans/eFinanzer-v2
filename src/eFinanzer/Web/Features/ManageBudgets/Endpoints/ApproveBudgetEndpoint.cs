using System.Diagnostics;
using System.Security.Claims;
using eFinanzer.Common.Auth;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.ApproveBudget;
using eFinanzer.Features.ManageBudgets.Tasks.ApproveBudget.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.ApproveBudget.Models;
using eFinanzer.Features.ManageBudgets.Tasks.UpdateBudget.Errors;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace eFinanzer.Features.ManageBudgets.Endpoints;

public class ApproveBudgetEndpoint : IEndpoint
{
    /// <summary>
    /// The keys are taken from the query and the approver from the token
    /// </summary>
    public record ApproveBudgetRequest
    {
        public string? ApprovalComment { get; init; }
    }

    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapPost("/manage-budgets/approve-budget", Handle)
            .WithName("ApproveBudget")
            .WithTags("ManageBudgets");

    private static async Task<Results<
        NoContent,
        NotFound<NotFoundError>,
        Conflict<BudgetAlreadyApprovedError>,
        UnprocessableEntity<BudgetNotApprovableError>>> Handle(
        [FromQuery] string accountingUnitKey,
        [FromQuery] string fiscalYearKey,
        [FromQuery] string key,
        ApproveBudgetRequest request,
        IApproveBudgetTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        user.CreateClaimBuilder()
            .ForAccountingUnit(accountingUnitKey)
            .MustBeOneOf(GroupRules.GetManageBudgetsGroups(accountingUnitKey))
            .Validate();

        var command = new ApproveBudgetCommand
        {
            AccountingUnitKey = accountingUnitKey,
            FiscalYearKey = fiscalYearKey,
            Key = key,
            ApproverId = user.GetUsername(),
            ApprovalComment = request.ApprovalComment,
        };

        var result = await task.Approve(command, ct);
        if (result.IsSuccess)
            return TypedResults.NoContent();

        return result.Error switch
        {
            NotFoundError error => TypedResults.NotFound(error),
            BudgetAlreadyApprovedError error => TypedResults.Conflict(error),
            BudgetNotApprovableError error => TypedResults.UnprocessableEntity(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
