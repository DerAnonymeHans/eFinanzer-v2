using System.Diagnostics;
using eFinanzer.Common.Endpoints;
using eFinanzer.Common.Integrations.PdfSeal;
using eFinanzer.Common.Integrations.PdfSeal.Errors;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptDocuments;
using Microsoft.AspNetCore.Http.HttpResults;

namespace eFinanzer.Features.ManageReceipts.Endpoints;

/// <summary>
/// Allowed for every logged in user, as it returns nothing about the receipt
/// </summary>
public class ValidateReceiptDocumentEndpoint : IEndpoint
{
    /// <param name="Problem">Why the document is not valid, null if it is</param>
    /// <param name="SealedAt">When the document was downloaded from eFinanzer, null if it is not valid</param>
    public record ValidateReceiptDocumentResponse(bool IsValid, PdfSealProblem? Problem, DateTimeOffset? SealedAt);

    public void MapEndpoint(IEndpointRouteBuilder app)
        => app.MapPost("/manage-receipts/validate-receipt-document", Handle)
            .WithName("ValidateReceiptDocument")
            .WithTags("ManageReceipts")
            // Only the bearer token authenticates, so forms cannot be forged cross site
            .DisableAntiforgery();

    /// <param name="document">The PDF, sent as multipart/form-data field <c>document</c>. It is not stored.</param>
    private static async Task<Results<
        Ok<ValidateReceiptDocumentResponse>,
        BadRequest<InvalidInputError>,
        InternalServerError<PdfSealConfigurationError>>> Handle(
        IFormFile? document,
        IManageReceiptDocumentsTask task,
        CancellationToken ct)
    {
        var result = await task.Validate(document, ct);
        if (result.IsSuccess)
        {
            var (problem, sealedAt) = result.Value;
            return TypedResults.Ok(new ValidateReceiptDocumentResponse(problem is null, problem, sealedAt));
        }

        return result.Error switch
        {
            InvalidInputError error => TypedResults.BadRequest(error),
            PdfSealConfigurationError error => TypedResults.InternalServerError(error),
            _ => throw new UnreachableException($"Unhandled error: {result.Error}")
        };
    }
}
