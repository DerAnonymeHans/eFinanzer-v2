using System.Diagnostics;
using System.Security.Claims;
using eFinanzer.Common.Auth;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Models;
using eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt.Models;
using Microsoft.AspNetCore.Http.HttpResults;

namespace eFinanzer.Features.ManageReceipts.Endpoints;

public class CreateReceiptEndpoint : IEndpoint
{
    /// <summary>
    /// The creator is taken from the token and the number is generated, so the body only contains the receipt itself
    /// </summary>
    public record CreateReceiptRequest
    {
        public required string AccountingUnitKey { get; init; }
        public required string FiscalYearKey { get; init; }
        public required DateOnly ReceiptAt { get; init; }
        /// <summary>
        /// Date the money was booked on the account or in the cash box, null while it is not booked yet
        /// </summary>
        public DateOnly? BookedAt { get; init; }
        /// <summary>
        /// Verwendungszweck, must not be empty
        /// </summary>
        public required string Purpose { get; init; }
        public string? Comment { get; init; }
        /// <summary>
        /// Comment of the approval, for pots whose receipts require an approval
        /// </summary>
        public string? ApprovalComment { get; init; }
        public required PaymentType PaymentType { get; init; }
        /// <summary>
        /// Standard if not given
        /// </summary>
        public ReceiptType Type { get; init; } = ReceiptType.Standard;
        public ReceiptCorrespondentDto? Correspondent { get; init; }
        /// <summary>
        /// Required for Standard receipts. Must be null for Carryover and BudgetInstallment receipts, which are booked
        /// on the fixed income pots.
        /// </summary>
        public string? BudgetPotKey { get; init; }
        public required CreateReceiptPosition[] Positions { get; init; }
    }

    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapPost("/manage-receipts/create-receipt", Handle)
            .WithName("CreateReceipt")
            .WithTags("ManageReceipts");

    private static async Task<Results<
        Created<CreatedReceiptDto>,
        BadRequest<InvalidInputError>,
        NotFound<NotFoundError>,
        Conflict<ReceiptNumbersExhaustedError>>> Handle(
        CreateReceiptRequest request,
        ICreateReceiptTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        user.CreateClaimBuilder()
            .ForAccountingUnit(request.AccountingUnitKey)
            .MustBeOneOf(GroupRules.GetManageReceiptsGroups(request.AccountingUnitKey))
            .Validate();

        var command = new CreateReceiptCommand
        {
            AccountingUnitKey = request.AccountingUnitKey,
            FiscalYearKey = request.FiscalYearKey,
            CreatorId = user.GetUsername(),
            ReceiptAt = request.ReceiptAt,
            BookedAt = request.BookedAt,
            Purpose = request.Purpose,
            Comment = request.Comment,
            ApprovalComment = request.ApprovalComment,
            PaymentType = request.PaymentType,
            Type = request.Type,
            Correspondent = request.Correspondent,
            BudgetPotKey = request.BudgetPotKey,
            Positions = request.Positions,
        };

        var result = await task.Create(command, ct);
        if (result.IsSuccess)
            return TypedResults.Created((string?)null, result.Value);

        return result.Error switch
        {
            InvalidInputError error => TypedResults.BadRequest(error),
            NotFoundError error => TypedResults.NotFound(error),
            ReceiptNumbersExhaustedError error => TypedResults.Conflict(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
