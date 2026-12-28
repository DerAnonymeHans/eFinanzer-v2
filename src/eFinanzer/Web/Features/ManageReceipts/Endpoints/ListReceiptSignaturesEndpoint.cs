using System.Diagnostics;
using System.Security.Claims;
using eFinanzer.Common.Auth;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Models;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace eFinanzer.Features.ManageReceipts.Endpoints;

public class ListReceiptSignaturesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapGet("/manage-receipts/list-receipt-signatures", Handle)
            .WithName("ListReceiptSignatures")
            .WithTags("ManageReceipts");

    private static async Task<Results<
        Ok<ReceiptSignatureDto[]>,
        NotFound<NotFoundError>>> Handle(
        [FromQuery] string accountingUnitKey,
        [FromQuery] string fiscalYearKey,
        [FromQuery] string number,
        IManageReceiptSignaturesTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        user.CreateClaimBuilder()
            .ForAccountingUnit(accountingUnitKey)
            .MustBeOneOf(GroupRules.GetViewReceiptsGroups(accountingUnitKey))
            .Validate();

        var result = await task.List(accountingUnitKey, fiscalYearKey, number, ct);
        if (result.IsSuccess)
            return TypedResults.Ok(result.Value);

        return result.Error switch
        {
            NotFoundError error => TypedResults.NotFound(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
