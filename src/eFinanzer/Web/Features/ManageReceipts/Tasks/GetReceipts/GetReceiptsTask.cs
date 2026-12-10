using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Pagination;
using eFinanzer.Common.Pagination.Errors;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Models;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipts.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageReceipts.Tasks.GetReceipts;

public interface IGetReceiptsTask
{
    /// <summary>
    /// Receipts of the fiscal year matching the filter, latest receipt date first
    /// </summary>
    Task<Result<Page<GetReceiptListDto>>> GetAll(string accountingUnitKey, string fiscalYearKey, GetReceiptsFilter filter,
        OffsetPagination pagination, CancellationToken ct);
}

public class GetReceiptsTask(
    EFinanzerDbContext context
    ) : IGetReceiptsTask
{
    internal const int MaxPageSize = 100;

    public async Task<Result<Page<GetReceiptListDto>>> GetAll(string accountingUnitKey, string fiscalYearKey,
        GetReceiptsFilter filter, OffsetPagination pagination, CancellationToken ct)
    {
        if (!pagination.IsValid(MaxPageSize))
            return new InvalidOffsetPaginationError(pagination, MaxPageSize);

        var filterValidation = ValidateFilter(filter);
        if (filterValidation.IsError)
            return filterValidation.Error;

        // Distinguishes an unknown fiscal year from one without matching receipts
        var fiscalYearExists = await context.FiscalYears
            .AnyAsync(x => x.AccountingUnitKey == accountingUnitKey && x.Key == fiscalYearKey, ct);
        if (!fiscalYearExists)
            return new NotFoundError(nameof(FiscalYear), $"{accountingUnitKey}/{fiscalYearKey}");

        var receipts = context.Receipts
            .Where(x => x.AccountingUnitKey == accountingUnitKey && x.FiscalYearKey == fiscalYearKey);

        var page = await ApplyFilter(receipts, filter)
            .Select(x => new ReceiptListItem
            {
                Number = x.Number,
                AccountingUnitKey = x.AccountingUnitKey,
                FiscalYearKey = x.FiscalYearKey,
                ReceiptAt = x.ReceiptAt,
                CreatedAt = x.CreatedAt,
                UpdatedAt = x.UpdatedAt,
                CreatorId = x.CreatorId,
                Description = x.Description,
                PaymentType = x.PaymentType,
                Receiver = x.Receiver,
                BudgetPotId = x.BudgetPotId,
                PositionsCount = x.Positions!.Count,
                TotalAmount = x.Positions!.Sum(p => p.Amount),
                TotalDepositAmount = x.Positions!.Sum(p => p.DepositAmount),
            })
            .OrderByDescending(x => x.ReceiptAt)
            .ThenByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Number)
            .ToPage(pagination, ct);

        return page.Select(x => new GetReceiptListDto
        {
            Number = x.Number,
            AccountingUnitKey = x.AccountingUnitKey,
            FiscalYearKey = x.FiscalYearKey,
            ReceiptAt = x.ReceiptAt,
            CreatedAt = x.CreatedAt,
            UpdatedAt = x.UpdatedAt,
            CreatorId = x.CreatorId,
            Description = x.Description,
            PaymentType = x.PaymentType,
            Receiver = ReceiptReceiverDto.FromEntity(x.Receiver),
            BudgetPotId = x.BudgetPotId,
            PositionsCount = x.PositionsCount,
            TotalAmount = x.TotalAmount,
            TotalDepositAmount = x.TotalDepositAmount,
        });
    }

    /// <summary>
    /// Enums bound from the query string accept numbers, so undefined values are checked here
    /// </summary>
    private static Result ValidateFilter(GetReceiptsFilter filter)
    {
        if (filter.PaymentType is { } paymentType && !Enum.IsDefined(paymentType))
            return new InvalidInputError(nameof(filter.PaymentType), $"Payment type '{paymentType}' does not exist");

        var undefinedState = filter.PositionStates?.Where(x => !Enum.IsDefined(x)).Cast<ReceiptPositionState?>().FirstOrDefault();
        if (undefinedState is not null)
            return new InvalidInputError(nameof(filter.PositionStates), $"State '{undefinedState}' does not exist");

        return Result.Ok();
    }

    private static IQueryable<Receipt> ApplyFilter(IQueryable<Receipt> receipts, GetReceiptsFilter filter)
    {
        if (filter.PaymentType is { } paymentType)
            receipts = receipts.Where(x => x.PaymentType == paymentType);

        if (filter.PositionStates is { Length: > 0 } states)
            receipts = receipts.Where(x => x.Positions!.Any(p => states.Contains(p.State)));

        if (filter.ReceiptAtFrom is { } receiptAtFrom)
            receipts = receipts.Where(x => x.ReceiptAt >= receiptAtFrom);

        if (filter.ReceiptAtTo is { } receiptAtTo)
            receipts = receipts.Where(x => x.ReceiptAt <= receiptAtTo);

        // Npgsql only writes UTC values to timestamp with time zone columns
        if (filter.CreatedAtFrom is { } createdAtFrom)
        {
            var from = createdAtFrom.ToUniversalTime();
            receipts = receipts.Where(x => x.CreatedAt >= from);
        }

        if (filter.CreatedAtTo is { } createdAtTo)
        {
            var to = createdAtTo.ToUniversalTime();
            receipts = receipts.Where(x => x.CreatedAt <= to);
        }

        if (filter.BudgetPotId is { } budgetPotId)
            receipts = receipts.Where(x => x.BudgetPotId == budgetPotId);

        if (!string.IsNullOrWhiteSpace(filter.CreatorId))
            receipts = receipts.Where(x => x.CreatorId == filter.CreatorId);

        if (!string.IsNullOrWhiteSpace(filter.Description))
        {
            var pattern = SearchPattern.Contains(filter.Description);
            receipts = receipts.Where(x => EF.Functions.ILike(x.Description!, pattern, SearchPattern.EscapeCharacter));
        }

        if (!string.IsNullOrWhiteSpace(filter.PositionDescription))
        {
            var pattern = SearchPattern.Contains(filter.PositionDescription);
            receipts = receipts.Where(x => x.Positions!.Any(p => EF.Functions.ILike(p.Description, pattern, SearchPattern.EscapeCharacter)));
        }

        // The IBAN is stored without spaces, so they are removed from the term for it
        if (!string.IsNullOrWhiteSpace(filter.Receiver))
        {
            var pattern = SearchPattern.Contains(filter.Receiver);
            var ibanPattern = SearchPattern.Contains(filter.Receiver.Replace(" ", ""));
            receipts = receipts.Where(x => EF.Functions.ILike(x.Receiver!.Name, pattern, SearchPattern.EscapeCharacter) ||
                                           EF.Functions.ILike(x.Receiver!.Iban!, ibanPattern, SearchPattern.EscapeCharacter));
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = SearchPattern.Contains(filter.Search);
            var ibanPattern = SearchPattern.Contains(filter.Search.Replace(" ", ""));
            receipts = receipts.Where(x => EF.Functions.ILike(x.Description!, pattern, SearchPattern.EscapeCharacter) ||
                                           x.Positions!.Any(p => EF.Functions.ILike(p.Description, pattern, SearchPattern.EscapeCharacter)) ||
                                           EF.Functions.ILike(x.Receiver!.Name, pattern, SearchPattern.EscapeCharacter) ||
                                           EF.Functions.ILike(x.Receiver!.Iban!, ibanPattern, SearchPattern.EscapeCharacter));
        }

        return receipts;
    }

    /// <summary>
    /// The receipt entity with the aggregated positions. The receiver is mapped after loading, because it is stored as JSON.
    /// </summary>
    private record ReceiptListItem
    {
        public required string Number { get; init; }
        public required string AccountingUnitKey { get; init; }
        public required string FiscalYearKey { get; init; }
        public required DateOnly ReceiptAt { get; init; }
        public required DateTimeOffset CreatedAt { get; init; }
        public required DateTimeOffset UpdatedAt { get; init; }
        public required string CreatorId { get; init; }
        public string? Description { get; init; }
        public required PaymentType PaymentType { get; init; }
        public ReceiptReceiver? Receiver { get; init; }
        public required int BudgetPotId { get; init; }
        public required int PositionsCount { get; init; }
        public required decimal TotalAmount { get; init; }
        public required decimal TotalDepositAmount { get; init; }
    }
}
