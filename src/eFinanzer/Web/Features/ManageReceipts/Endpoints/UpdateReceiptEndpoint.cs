using System.Diagnostics;
using System.Security.Claims;
using eFinanzer.Common.Auth;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Models;
using eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt.Models;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace eFinanzer.Features.ManageReceipts.Endpoints;

public class UpdateReceiptEndpoint : IEndpoint
{
    /// <summary>
    /// The keys are taken from the query, so the body only contains the changeable fields
    /// </summary>
    public record UpdateReceiptRequest
    {
        public required DateOnly ReceiptAt { get; init; }
        public string? Description { get; init; }
        public required PaymentType PaymentType { get; init; }
        /// <summary>
        /// Standard if not given
        /// </summary>
        public ReceiptType Type { get; init; } = ReceiptType.Standard;
        public ReceiptReceiverDto? Receiver { get; init; }
        /// <summary>
        /// Required for Standard receipts. Must be null for Carryover and BudgetInstallment receipts, which are booked
        /// on the fixed income pots.
        /// </summary>
        public string? BudgetPotKey { get; init; }
        /// <inheritdoc cref="UpdateReceiptCommand.Positions"/>
        public required UpdateReceiptPosition[] Positions { get; init; }
    }

    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapPut("/manage-receipts/update-receipt", Handle)
            .WithName("UpdateReceipt")
            .WithTags("ManageReceipts");

    private static async Task<Results<
        NoContent,
        BadRequest<InvalidInputError>,
        NotFound<NotFoundError>>> Handle(
        [FromQuery] string accountingUnitKey,
        [FromQuery] string fiscalYearKey,
        [FromQuery] string number,
        UpdateReceiptRequest request,
        IUpdateReceiptTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        user.CreateClaimBuilder()
            .ForAccountingUnit(accountingUnitKey)
            .MustBeOneOf(GroupRules.GetManageReceiptsGroups(accountingUnitKey))
            .Validate();

        var command = new UpdateReceiptCommand
        {
            AccountingUnitKey = accountingUnitKey,
            FiscalYearKey = fiscalYearKey,
            Number = number,
            ReceiptAt = request.ReceiptAt,
            Description = request.Description,
            PaymentType = request.PaymentType,
            Type = request.Type,
            Receiver = request.Receiver,
            BudgetPotKey = request.BudgetPotKey,
            Positions = request.Positions,
        };

        var result = await task.Update(command, ct);
        if (result.IsSuccess)
            return TypedResults.NoContent();

        return result.Error switch
        {
            InvalidInputError error => TypedResults.BadRequest(error),
            NotFoundError error => TypedResults.NotFound(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
