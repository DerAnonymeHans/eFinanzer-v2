using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Pagination;
using eFinanzer.Common.Pagination.Errors;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceiptCorrespondents.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageReceipts.Tasks.GetReceiptCorrespondents;

public interface IGetReceiptCorrespondentsTask
{
    /// <summary>
    /// Distinct correspondents of the receipts of all fiscal years of the accounting unit, the one of the most recent receipt
    /// first
    /// </summary>
    /// <param name="search">Case-insensitive part of the name or IBAN</param>
    Task<Result<Page<GetReceiptCorrespondentDto>>> GetAll(string accountingUnitKey, string? search,
        OffsetPagination pagination, CancellationToken ct);
}

public class GetReceiptCorrespondentsTask(
    EFinanzerDbContext context
    ) : IGetReceiptCorrespondentsTask
{
    internal const int MaxPageSize = 100;

    public async Task<Result<Page<GetReceiptCorrespondentDto>>> GetAll(string accountingUnitKey, string? search,
        OffsetPagination pagination, CancellationToken ct)
    {
        if (!pagination.IsValid(MaxPageSize))
            return new InvalidOffsetPaginationError(pagination, MaxPageSize);

        // Distinguishes an unknown accounting unit from one without correspondents
        var accountingUnitExists = await context.AccountingUnits.AnyAsync(x => x.Key == accountingUnitKey, ct);
        if (!accountingUnitExists)
            return new NotFoundError(nameof(AccountingUnit), accountingUnitKey);

        var receipts = context.Receipts
            .Where(x => x.AccountingUnitKey == accountingUnitKey && x.Correspondent != null);

        // The IBAN is stored without spaces, so they are removed from the term for it
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = SearchPattern.Contains(search);
            var ibanPattern = SearchPattern.Contains(search.Replace(" ", ""));
            receipts = receipts.Where(x => EF.Functions.ILike(x.Correspondent!.Name, pattern, SearchPattern.EscapeCharacter) ||
                                           EF.Functions.ILike(x.Correspondent!.Iban!, ibanPattern, SearchPattern.EscapeCharacter));
        }

        return await receipts
            .GroupBy(x => new
            {
                x.Correspondent!.Name,
                x.Correspondent.Iban,
                x.Correspondent.Bank,
                x.Correspondent.Addressline1,
                x.Correspondent.Addressline2,
            })
            .Select(x => new GetReceiptCorrespondentDto
            {
                Name = x.Key.Name,
                Iban = x.Key.Iban,
                Bank = x.Key.Bank,
                Addressline1 = x.Key.Addressline1,
                Addressline2 = x.Key.Addressline2,
                LastReceiptAt = x.Max(r => r.ReceiptAt),
                ReceiptsCount = x.Count(),
            })
            .OrderByDescending(x => x.LastReceiptAt)
            .ThenBy(x => x.Name)
            .ThenBy(x => x.Iban)
            .ThenBy(x => x.Bank)
            .ThenBy(x => x.Addressline1)
            .ThenBy(x => x.Addressline2)
            .ToPage(pagination, ct);
    }
}
