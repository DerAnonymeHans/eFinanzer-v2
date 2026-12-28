using System.Diagnostics;
using System.Security.Claims;
using eFinanzer.Common.Auth;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Models;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt.Errors;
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
        /// <inheritdoc cref="UpdateReceiptCommand.UpdatedAt"/>
        public required DateTimeOffset UpdatedAt { get; init; }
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
        /// <inheritdoc cref="UpdateReceiptCommand.Positions"/>
        public required UpdateReceiptPosition[] Positions { get; init; }
        /// <inheritdoc cref="UpdateReceiptCommand.Files"/>
        public required ReceiptFileInput[] Files { get; init; }
    }

    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapPut("/manage-receipts/update-receipt", Handle)
            .WithName("UpdateReceipt")
            .WithTags("ManageReceipts")
            .WithMetadata(new RequestSizeLimitAttribute(ReceiptFileValidation.MaxRequestSizeInBytes));

    private static async Task<Results<
        NoContent,
        BadRequest<InvalidInputError>,
        NotFound<NotFoundError>,
        Conflict<ReceiptChangedError>,
        InternalServerError<SaveReceiptFileError>>> Handle(
        [FromQuery] string accountingUnitKey,
        [FromQuery] string fiscalYearKey,
        [FromQuery] string number,
        JsonForm<UpdateReceiptRequest> form,
        IUpdateReceiptTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        var request = form.Data;
        user.CreateClaimBuilder()
            .ForAccountingUnit(accountingUnitKey)
            .MustBeOneOf(GroupRules.GetManageReceiptsGroups(accountingUnitKey))
            .Validate();

        var command = new UpdateReceiptCommand
        {
            AccountingUnitKey = accountingUnitKey,
            FiscalYearKey = fiscalYearKey,
            Number = number,
            UserId = user.GetUsername(),
            UpdatedAt = request.UpdatedAt,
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
            Files = request.Files,
            Uploads = form.Files,
        };

        var result = await task.Update(command, ct);
        if (result.IsSuccess)
            return TypedResults.NoContent();

        return result.Error switch
        {
            InvalidInputError error => TypedResults.BadRequest(error),
            NotFoundError error => TypedResults.NotFound(error),
            ReceiptChangedError error => TypedResults.Conflict(error),
            SaveReceiptFileError error => TypedResults.InternalServerError(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
