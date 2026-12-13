using System.Diagnostics;
using System.Security.Claims;
using eFinanzer.Common.Auth;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Models;
using eFinanzer.Features.ManageBudgets.Tasks.UpdateBudget;
using eFinanzer.Features.ManageBudgets.Tasks.UpdateBudget.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.UpdateBudget.Models;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace eFinanzer.Features.ManageBudgets.Endpoints;

public class UpdateBudgetEndpoint : IEndpoint
{
    /// <summary>
    /// The keys are taken from the query, so the body only contains the changeable fields
    /// </summary>
    public record UpdateBudgetRequest
    {
        public string? Title { get; init; }
        public string? Description { get; init; }
        public DateOnly? ValidFrom { get; init; }
        /// <inheritdoc cref="UpdateBudgetCommand.IncomeGroups"/>
        public required BudgetGroupInput[] IncomeGroups { get; init; }
        /// <inheritdoc cref="UpdateBudgetCommand.ExpenditureGroups"/>
        public required BudgetGroupInput[] ExpenditureGroups { get; init; }
    }

    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapPut("/manage-budgets/update-budget", Handle)
            .WithName("UpdateBudget")
            .WithTags("ManageBudgets");

    private static async Task<Results<
        NoContent,
        BadRequest<InvalidInputError>,
        NotFound<NotFoundError>,
        Conflict<BudgetAlreadyApprovedError>>> Handle(
        [FromQuery] string accountingUnitKey,
        [FromQuery] string fiscalYearKey,
        [FromQuery] string key,
        UpdateBudgetRequest request,
        IUpdateBudgetTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        user.CreateClaimBuilder()
            .ForAccountingUnit(accountingUnitKey)
            .MustBeOneOf(GroupRules.GetManageBudgetsGroups(accountingUnitKey))
            .Validate();

        var command = new UpdateBudgetCommand
        {
            AccountingUnitKey = accountingUnitKey,
            FiscalYearKey = fiscalYearKey,
            Key = key,
            Title = request.Title,
            Description = request.Description,
            ValidFrom = request.ValidFrom,
            IncomeGroups = request.IncomeGroups,
            ExpenditureGroups = request.ExpenditureGroups,
        };

        var result = await task.Update(command, ct);
        if (result.IsSuccess)
            return TypedResults.NoContent();

        return result.Error switch
        {
            InvalidInputError error => TypedResults.BadRequest(error),
            NotFoundError error => TypedResults.NotFound(error),
            BudgetAlreadyApprovedError error => TypedResults.Conflict(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
