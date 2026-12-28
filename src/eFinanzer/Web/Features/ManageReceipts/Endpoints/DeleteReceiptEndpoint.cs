using System.Diagnostics;
using System.Security.Claims;
using eFinanzer.Common.Auth;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.DeleteReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles.Errors;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace eFinanzer.Features.ManageReceipts.Endpoints;

public class DeleteReceiptEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapDelete("/manage-receipts/delete-receipt", Handle)
            .WithName("DeleteReceipt")
            .WithTags("ManageReceipts");

    private static async Task<Results<
        NoContent,
        NotFound<NotFoundError>,
        InternalServerError<DeleteReceiptFileError>>> Handle(
        [FromQuery] string accountingUnitKey,
        [FromQuery] string fiscalYearKey,
        [FromQuery] string number,
        IDeleteReceiptTask task,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        user.CreateClaimBuilder()
            .ForAccountingUnit(accountingUnitKey)
            .MustBeOneOf(GroupRules.GetManageReceiptsGroups(accountingUnitKey))
            .Validate();

        var result = await task.Delete(accountingUnitKey, fiscalYearKey, number, ct);
        if (result.IsSuccess)
            return TypedResults.NoContent();

        return result.Error switch
        {
            NotFoundError error => TypedResults.NotFound(error),
            DeleteReceiptFileError error => TypedResults.InternalServerError(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
