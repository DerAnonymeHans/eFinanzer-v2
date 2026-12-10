using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Pagination;
using eFinanzer.Common.Pagination.Errors;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceiptReceivers.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageReceipts.Tasks.GetReceiptReceivers;

public interface IGetReceiptReceiversTask
{
    /// <summary>
    /// Distinct receivers of the receipts of all fiscal years of the accounting unit, the one of the most recent receipt
    /// first
    /// </summary>
    /// <param name="search">Case-insensitive part of the name or IBAN</param>
    Task<Result<Page<GetReceiptReceiverDto>>> GetAll(string accountingUnitKey, string? search,
        OffsetPagination pagination, CancellationToken ct);
}

public class GetReceiptReceiversTask(
    EFinanzerDbContext context
    ) : IGetReceiptReceiversTask
{
    internal const int MaxPageSize = 100;

    public async Task<Result<Page<GetReceiptReceiverDto>>> GetAll(string accountingUnitKey, string? search,
        OffsetPagination pagination, CancellationToken ct)
    {
        if (!pagination.IsValid(MaxPageSize))
            return new InvalidOffsetPaginationError(pagination, MaxPageSize);

        // Distinguishes an unknown accounting unit from one without receivers
        var accountingUnitExists = await context.AccountingUnits.AnyAsync(x => x.Key == accountingUnitKey, ct);
        if (!accountingUnitExists)
            return new NotFoundError(nameof(AccountingUnit), accountingUnitKey);

        var receipts = context.Receipts
            .Where(x => x.AccountingUnitKey == accountingUnitKey && x.Receiver != null);

        // The IBAN is stored without spaces, so they are removed from the term for it
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = SearchPattern.Contains(search);
            var ibanPattern = SearchPattern.Contains(search.Replace(" ", ""));
            receipts = receipts.Where(x => EF.Functions.ILike(x.Receiver!.Name, pattern, SearchPattern.EscapeCharacter) ||
                                           EF.Functions.ILike(x.Receiver!.Iban!, ibanPattern, SearchPattern.EscapeCharacter));
        }

        return await receipts
            .GroupBy(x => new
            {
                x.Receiver!.Name,
                x.Receiver.Iban,
                x.Receiver.Addressline1,
                x.Receiver.Addressline2,
            })
            .Select(x => new GetReceiptReceiverDto
            {
                Name = x.Key.Name,
                Iban = x.Key.Iban,
                Addressline1 = x.Key.Addressline1,
                Addressline2 = x.Key.Addressline2,
                LastReceiptAt = x.Max(r => r.ReceiptAt),
                ReceiptsCount = x.Count(),
            })
            .OrderByDescending(x => x.LastReceiptAt)
            .ThenBy(x => x.Name)
            .ThenBy(x => x.Iban)
            .ThenBy(x => x.Addressline1)
            .ThenBy(x => x.Addressline2)
            .ToPage(pagination, ct);
    }
}
