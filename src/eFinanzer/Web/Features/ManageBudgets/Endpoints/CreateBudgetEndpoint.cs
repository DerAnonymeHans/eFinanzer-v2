using System.Diagnostics;
using System.Security.Claims;
using eFinanzer.Common.Auth;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Models;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget.Models;
using Microsoft.AspNetCore.Http.HttpResults;

namespace eFinanzer.Features.ManageBudgets.Endpoints;

public class CreateBudgetEndpoint : IEndpoint
{
    /// <summary>
    /// The creator is taken from the token, so the body only contains the budget itself
    /// </summary>
    public record CreateBudgetRequest
    {
        public required string AccountingUnitKey { get; init; }
        public required string FiscalYearKey { get; init; }
        public required string Key { get; init; }
        public string? Title { get; init; }
        public string? Description { get; init; }
        public DateOnly? ValidFrom { get; init; }
        /// <inheritdoc cref="CreateBudgetCommand.IncomeGroups"/>
        public required BudgetGroupInput[] IncomeGroups { get; init; }
        public required BudgetGroupInput[] ExpenditureGroups { get; init; }
    }

    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapPost("/manage-budgets/create-budget", Handle)
            .WithName("CreateBudget")
            .WithTags("ManageBudgets");

    private static async Task<Results<
        Created,
        BadRequest<InvalidInputError>,
        NotFound<NotFoundError>,
        Conflict<BudgetAlreadyExistsError>>> Handle(
        CreateBudgetRequest request,
        ICreateBudgetTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        user.CreateClaimBuilder()
            .ForAccountingUnit(request.AccountingUnitKey)
            .MustBeOneOf(GroupRules.GetManageBudgetsGroups(request.AccountingUnitKey))
            .Validate();

        var command = new CreateBudgetCommand
        {
            AccountingUnitKey = request.AccountingUnitKey,
            FiscalYearKey = request.FiscalYearKey,
            Key = request.Key,
            CreatorId = user.GetUsername(),
            Title = request.Title,
            Description = request.Description,
            ValidFrom = request.ValidFrom,
            IncomeGroups = request.IncomeGroups,
            ExpenditureGroups = request.ExpenditureGroups,
        };

        var result = await task.Create(command, ct);
        if (result.IsSuccess)
            return TypedResults.Created();

        return result.Error switch
        {
            InvalidInputError error => TypedResults.BadRequest(error),
            NotFoundError error => TypedResults.NotFound(error),
            BudgetAlreadyExistsError error => TypedResults.Conflict(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
