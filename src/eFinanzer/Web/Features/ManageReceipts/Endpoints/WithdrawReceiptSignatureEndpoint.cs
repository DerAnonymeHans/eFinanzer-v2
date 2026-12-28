using System.Diagnostics;
using System.Security.Claims;
using eFinanzer.Common.Auth;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Models;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace eFinanzer.Features.ManageReceipts.Endpoints;

public class WithdrawReceiptSignatureEndpoint : IEndpoint
{
    public record WithdrawReceiptSignatureRequest
    {
        public required ReceiptDocumentType DocumentType { get; init; }
        /// <inheritdoc cref="SignReceiptEndpoint.SignReceiptRequest.SignatureType"/>
        public required string SignatureType { get; init; }
    }

    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapPost("/manage-receipts/withdraw-receipt-signature", Handle)
            .WithName("WithdrawReceiptSignature")
            .WithTags("ManageReceipts");

    private static async Task<Results<
        NoContent,
        NotFound<NotFoundError>>> Handle(
        [FromQuery] string accountingUnitKey,
        [FromQuery] string fiscalYearKey,
        [FromQuery] string number,
        WithdrawReceiptSignatureRequest request,
        IManageReceiptSignaturesTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        // Only own signatures are withdrawn, which is still possible without the role they were signed with
        user.CreateClaimBuilder()
            .ForAccountingUnit(accountingUnitKey)
            .MustBeOneOf(GroupRules.GetViewReceiptsGroups(accountingUnitKey))
            .Validate();

        var result = await task.Withdraw(new WithdrawReceiptSignatureCommand
        {
            AccountingUnitKey = accountingUnitKey,
            FiscalYearKey = fiscalYearKey,
            Number = number,
            DocumentType = request.DocumentType,
            SignatureType = request.SignatureType,
            UserId = user.GetUsername(),
        }, ct);
        if (result.IsSuccess)
            return TypedResults.NoContent();

        return result.Error switch
        {
            NotFoundError error => TypedResults.NotFound(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
