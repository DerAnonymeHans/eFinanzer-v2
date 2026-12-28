using System.Diagnostics;
using System.Security.Claims;
using eFinanzer.Common.Auth;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Models;
using eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt.Errors;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace eFinanzer.Features.ManageReceipts.Endpoints;

public class SignReceiptEndpoint : IEndpoint
{
    /// <summary>
    /// The user, their name and roles are taken from the token and the time from the server
    /// </summary>
    public record SignReceiptRequest
    {
        public required ReceiptDocumentType DocumentType { get; init; }
        /// <summary>
        /// Receipt: <c>finance-officer</c> or <c>second-finance-authorized-user</c>, CashPaymentOrder: <c>finance-officer</c>
        /// </summary>
        public required string SignatureType { get; init; }
        /// <inheritdoc cref="SignReceiptCommand.UpdatedAt"/>
        public required DateTimeOffset UpdatedAt { get; init; }
    }

    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapPost("/manage-receipts/sign-receipt", Handle)
            .WithName("SignReceipt")
            .WithTags("ManageReceipts");

    private static async Task<Results<
        NoContent,
        BadRequest<InvalidInputError>,
        NotFound<NotFoundError>,
        // Results takes at most six types, so errors with the same status code share one
        Conflict<Error>,
        InternalServerError<Error>>> Handle(
        [FromQuery] string accountingUnitKey,
        [FromQuery] string fiscalYearKey,
        [FromQuery] string number,
        SignReceiptRequest request,
        IManageReceiptSignaturesTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        var slot = ReceiptSignatureSlot.Find(request.DocumentType, request.SignatureType);
        user.CreateClaimBuilder()
            .ForAccountingUnit(accountingUnitKey)
            .MustBeOneOf(slot is null
                ? GroupRules.GetViewReceiptsGroups(accountingUnitKey)
                : GroupRules.GetSignReceiptGroups(accountingUnitKey, slot))
            .Validate();

        var result = await task.Sign(new SignReceiptCommand
        {
            AccountingUnitKey = accountingUnitKey,
            FiscalYearKey = fiscalYearKey,
            Number = number,
            DocumentType = request.DocumentType,
            SignatureType = request.SignatureType,
            UpdatedAt = request.UpdatedAt,
            UserId = user.GetUsername(),
            UserName = user.GetDisplayName(),
            UserRoles = user.GetAccountingUnitRoles(accountingUnitKey),
        }, ct);
        if (result.IsSuccess)
            return TypedResults.NoContent();

        return result.Error switch
        {
            InvalidInputError error => TypedResults.BadRequest(error),
            NotFoundError error => TypedResults.NotFound(error),
            ReceiptChangedError or SignatureSlotTakenError or DocumentAlreadySignedError
                => TypedResults.Conflict(result.Error),
            LoadReceiptFileError or ReceiptFileAlteredError or ReceiptSigningKeyError
                => TypedResults.InternalServerError(result.Error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
