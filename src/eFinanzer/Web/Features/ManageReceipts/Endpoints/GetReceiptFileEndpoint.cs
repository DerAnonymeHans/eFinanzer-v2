using System.Diagnostics;
using System.Net.Mime;
using System.Security.Claims;
using eFinanzer.Common.Auth;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles.Errors;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace eFinanzer.Features.ManageReceipts.Endpoints;

/// <summary>
/// Downloads a file of the receipt or of one of its positions
/// </summary>
public class GetReceiptFileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapGet("/manage-receipts/get-receipt-file", Handle)
            .WithName("GetReceiptFile")
            .WithTags("ManageReceipts")
            .Produces(StatusCodes.Status200OK, typeof(Stream), MediaTypeNames.Application.Pdf, MediaTypeNames.Image.Png,
                MediaTypeNames.Image.Jpeg);

    private static async Task<Results<
        FileStreamHttpResult,
        NotFound<NotFoundError>,
        InternalServerError<LoadReceiptFileError>>> Handle(
        [FromQuery] string accountingUnitKey,
        [FromQuery] string fiscalYearKey,
        [FromQuery] string number,
        [FromQuery] string fileName,
        IManageReceiptFilesTask task,
        ClaimsPrincipal user,
        HttpResponse response,
        CancellationToken ct)
    {
        user.CreateClaimBuilder()
            .ForAccountingUnit(accountingUnitKey)
            .MustBeOneOf(GroupRules.GetViewReceiptsGroups(accountingUnitKey))
            .Validate();

        var result = await task.Load(accountingUnitKey, fiscalYearKey, number, fileName, ct);
        if (result.IsSuccess)
        {
            // The content is not checked on upload, so browsers must not guess another type
            response.Headers.XContentTypeOptions = "nosniff";
            return TypedResults.Stream(result.Value.Content, result.Value.ContentType, result.Value.FileName);
        }

        return result.Error switch
        {
            NotFoundError error => TypedResults.NotFound(error),
            LoadReceiptFileError error => TypedResults.InternalServerError(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
