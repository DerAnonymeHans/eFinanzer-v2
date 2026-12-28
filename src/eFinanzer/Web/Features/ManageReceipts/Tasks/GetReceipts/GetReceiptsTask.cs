using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Pagination;
using eFinanzer.Common.Pagination.Errors;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets;
using eFinanzer.Features.ManageReceipts.Models;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipts.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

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
    EFinanzerDbContext context,
    TimeProvider timeProvider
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
                BookedAt = x.BookedAt,
                Purpose = x.Purpose,
                Comment = x.Comment,
                ApprovalComment = x.ApprovalComment,
                PaymentType = x.PaymentType,
                Type = x.Type,
                Correspondent = x.Correspondent,
                BudgetPotKey = x.BudgetPotKey,
                PositionsCount = x.Positions!.Count,
                TotalAmount = x.Positions!.Sum(p => p.Amount),
                TotalDepositAmount = x.Positions!.Sum(p => p.DepositAmount),
                // The labels of the database enum are sorted alphabetically, so Min would not give the earliest state
                State = x.Positions!.Any(p => p.State == ReceiptPositionState.Planned) ? ReceiptPositionState.Planned
                    : x.Positions!.Any(p => p.State == ReceiptPositionState.Payable) ? ReceiptPositionState.Payable
                    : x.Positions!.Any() ? ReceiptPositionState.Booked
                    : null,
                SignedSlots = context.ReceiptSignatures
                    .Where(s => s.ReceiptId == x.Id && s.RevokedAt == null)
                    .Select(s => new SignedSlot(s.DocumentType, s.SignatureType))
                    .ToList(),
            })
            .OrderByDescending(x => x.ReceiptAt)
            .ThenByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Number)
            .ToPage(pagination, ct);

        var runningTotals = await GetRunningTotals(accountingUnitKey, fiscalYearKey,
            filter.RunningTotalStates ?? [],
            page.Items.Select(x => x.Number).ToList(), ct);

        var potNames = await context.GetBudgetPotNames(accountingUnitKey, fiscalYearKey,
            page.Items.Select(x => x.BudgetPotKey).Distinct().ToList(),
            DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime), ct);

        return page.Select(x => new GetReceiptListDto
        {
            Number = x.Number,
            AccountingUnitKey = x.AccountingUnitKey,
            FiscalYearKey = x.FiscalYearKey,
            ReceiptAt = x.ReceiptAt,
            CreatedAt = x.CreatedAt,
            UpdatedAt = x.UpdatedAt,
            CreatorId = x.CreatorId,
            BookedAt = x.BookedAt,
            Purpose = x.Purpose,
            Comment = x.Comment,
            ApprovalComment = x.ApprovalComment,
            PaymentType = x.PaymentType,
            Type = x.Type,
            Correspondent = ReceiptCorrespondentDto.FromEntity(x.Correspondent),
            BudgetPot = new ReceiptBudgetPotDto { Key = x.BudgetPotKey, Name = potNames.GetValueOrDefault(x.BudgetPotKey) },
            PositionsCount = x.PositionsCount,
            TotalAmount = x.TotalAmount,
            TotalDepositAmount = x.TotalDepositAmount,
            State = x.State,
            RunningBankAmount = runningTotals.GetValueOrDefault(x.Number)?.RunningBankAmount ?? 0,
            RunningCashAmount = runningTotals.GetValueOrDefault(x.Number)?.RunningCashAmount ?? 0,
            RunningDepositAmount = runningTotals.GetValueOrDefault(x.Number)?.RunningDepositAmount ?? 0,
            SignatureSlots = ReceiptSignatureSlot.GetFor(x.PaymentType)
                .Select(slot => new ReceiptListSignatureSlotDto
                {
                    DocumentType = slot.DocumentType,
                    SignatureType = slot.SignatureType,
                    IsSigned = x.SignedSlots.Contains(new SignedSlot(slot.DocumentType, slot.SignatureType)),
                })
                .ToArray(),
        });
    }

    /// <summary>
    /// Running totals of the given receipts. They are summed up over all receipts of the fiscal year in the given
    /// states (all receipts without states), so they are the same with any other filter. The window function does it
    /// in one pass over the receipts. Receipts not in the states get no running totals.
    /// </summary>
    private async Task<Dictionary<string, RunningTotals>> GetRunningTotals(string accountingUnitKey, string fiscalYearKey,
        ReceiptPositionState[] states, List<string> numbers, CancellationToken ct)
    {
        if (numbers.Count == 0)
            return [];

        // Holes of an interpolated SqlQuery become parameters, so the names are put into the SQL text here and the
        // values are passed as named parameters.
        // The state of a receipt is derived like in ApplyFilter: planned before payable before booked, none without
        // positions. The WHERE runs before the window function, so only receipts in the states are summed up.
        // Oldest first: the reverse of the order of the list, including the number as last criterion
        const string sql = $"""
                WITH receipt_totals AS (
                    SELECT r."{nameof(Receipt.Number)}", r."{nameof(Receipt.PaymentType)}", r."{nameof(Receipt.ReceiptAt)}", r."{nameof(Receipt.CreatedAt)}",
                           COALESCE(SUM(p."{nameof(ReceiptPosition.Amount)}"), 0) AS "{nameof(ReceiptPosition.Amount)}",
                           COALESCE(SUM(p."{nameof(ReceiptPosition.DepositAmount)}"), 0) AS "{nameof(ReceiptPosition.DepositAmount)}",
                           CASE
                               WHEN bool_or(p."{nameof(ReceiptPosition.State)}" = @planned) THEN @planned
                               WHEN bool_or(p."{nameof(ReceiptPosition.State)}" = @payable) THEN @payable
                               WHEN COUNT(p."{nameof(ReceiptPosition.Id)}") > 0 THEN @booked
                           END AS "{nameof(ReceiptListItem.State)}"
                    FROM "{nameof(EFinanzerDbContext.Receipts)}" r
                    LEFT JOIN "{nameof(EFinanzerDbContext.ReceiptPositions)}" p ON p."{nameof(ReceiptPosition.ReceiptId)}" = r."{nameof(Receipt.Id)}"
                    WHERE r."{nameof(Receipt.AccountingUnitKey)}" = @accountingUnitKey AND r."{nameof(Receipt.FiscalYearKey)}" = @fiscalYearKey
                    GROUP BY r."{nameof(Receipt.Id)}"
                )
                SELECT "{nameof(RunningTotals.Number)}",
                       COALESCE(SUM("{nameof(ReceiptPosition.Amount)}") FILTER (WHERE "{nameof(Receipt.PaymentType)}" = @bank) OVER running, 0) AS "{nameof(RunningTotals.RunningBankAmount)}",
                       COALESCE(SUM("{nameof(ReceiptPosition.Amount)}") FILTER (WHERE "{nameof(Receipt.PaymentType)}" = @cash) OVER running, 0) AS "{nameof(RunningTotals.RunningCashAmount)}",
                       SUM("{nameof(ReceiptPosition.DepositAmount)}") OVER running AS "{nameof(RunningTotals.RunningDepositAmount)}"
                FROM receipt_totals
                WHERE cardinality(@states) = 0 OR "{nameof(ReceiptListItem.State)}" = ANY(@states)
                WINDOW running AS (ORDER BY "{nameof(Receipt.ReceiptAt)}", "{nameof(Receipt.CreatedAt)}", "{nameof(Receipt.Number)}" DESC ROWS UNBOUNDED PRECEDING)
                """;

        return await context.Database.SqlQueryRaw<RunningTotals>(sql,
                new NpgsqlParameter("states", states),
                new NpgsqlParameter("planned", ReceiptPositionState.Planned),
                new NpgsqlParameter("payable", ReceiptPositionState.Payable),
                new NpgsqlParameter("booked", ReceiptPositionState.Booked),
                new NpgsqlParameter("accountingUnitKey", accountingUnitKey),
                new NpgsqlParameter("fiscalYearKey", fiscalYearKey),
                new NpgsqlParameter("bank", PaymentType.Bank),
                new NpgsqlParameter("cash", PaymentType.Cash))
            .Where(x => numbers.Contains(x.Number))
            .ToDictionaryAsync(x => x.Number, ct);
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

        var undefinedRunningTotalState = filter.RunningTotalStates?.Where(x => !Enum.IsDefined(x)).Cast<ReceiptPositionState?>().FirstOrDefault();
        if (undefinedRunningTotalState is not null)
            return new InvalidInputError(nameof(filter.RunningTotalStates), $"State '{undefinedRunningTotalState}' does not exist");

        var undefinedReceiptState = filter.States?.Where(x => !Enum.IsDefined(x)).Cast<ReceiptPositionState?>().FirstOrDefault();
        if (undefinedReceiptState is not null)
            return new InvalidInputError(nameof(filter.States), $"State '{undefinedReceiptState}' does not exist");

        return Result.Ok();
    }

    private static IQueryable<Receipt> ApplyFilter(IQueryable<Receipt> receipts, GetReceiptsFilter filter)
    {
        if (filter.PaymentType is { } paymentType)
            receipts = receipts.Where(x => x.PaymentType == paymentType);

        if (filter.PositionStates is { Length: > 0 } states)
            receipts = receipts.Where(x => x.Positions!.Any(p => states.Contains(p.State)));

        // Same order as the state in the result: planned before payable before booked
        if (filter.States is { Length: > 0 } receiptStates)
        {
            var planned = receiptStates.Contains(ReceiptPositionState.Planned);
            var payable = receiptStates.Contains(ReceiptPositionState.Payable);
            var booked = receiptStates.Contains(ReceiptPositionState.Booked);
            receipts = receipts.Where(x =>
                (planned && x.Positions!.Any(p => p.State == ReceiptPositionState.Planned)) ||
                (payable && !x.Positions!.Any(p => p.State == ReceiptPositionState.Planned) &&
                 x.Positions!.Any(p => p.State == ReceiptPositionState.Payable)) ||
                (booked && x.Positions!.Any() &&
                 x.Positions!.All(p => p.State == ReceiptPositionState.Booked)));
        }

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

        if (filter.BudgetPotKey is { } budgetPotKey)
            receipts = receipts.Where(x => x.BudgetPotKey == budgetPotKey);

        if (filter.HasDepositAmount is { } hasDepositAmount)
            receipts = receipts.Where(x => x.Positions!.Any(p => p.DepositAmount != 0) == hasDepositAmount);

        if (!string.IsNullOrWhiteSpace(filter.CreatorId))
            receipts = receipts.Where(x => x.CreatorId == filter.CreatorId);

        if (!string.IsNullOrWhiteSpace(filter.Purpose))
        {
            var pattern = SearchPattern.Contains(filter.Purpose);
            receipts = receipts.Where(x => EF.Functions.ILike(x.Purpose, pattern, SearchPattern.EscapeCharacter));
        }

        if (!string.IsNullOrWhiteSpace(filter.PositionDescription))
        {
            var pattern = SearchPattern.Contains(filter.PositionDescription);
            receipts = receipts.Where(x => x.Positions!.Any(p => EF.Functions.ILike(p.Description, pattern, SearchPattern.EscapeCharacter)));
        }

        // The IBAN is stored without spaces, so they are removed from the term for it
        if (!string.IsNullOrWhiteSpace(filter.Correspondent))
        {
            var pattern = SearchPattern.Contains(filter.Correspondent);
            var ibanPattern = SearchPattern.Contains(filter.Correspondent.Replace(" ", ""));
            receipts = receipts.Where(x => EF.Functions.ILike(x.Correspondent!.Name, pattern, SearchPattern.EscapeCharacter) ||
                                           EF.Functions.ILike(x.Correspondent!.Iban!, ibanPattern, SearchPattern.EscapeCharacter));
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = SearchPattern.Contains(filter.Search);
            var ibanPattern = SearchPattern.Contains(filter.Search.Replace(" ", ""));
            receipts = receipts.Where(x => EF.Functions.ILike(x.Number, pattern, SearchPattern.EscapeCharacter) ||
                                           EF.Functions.ILike(x.Purpose, pattern, SearchPattern.EscapeCharacter) ||
                                           x.Positions!.Any(p => EF.Functions.ILike(p.Description, pattern, SearchPattern.EscapeCharacter)) ||
                                           EF.Functions.ILike(x.Correspondent!.Name, pattern, SearchPattern.EscapeCharacter) ||
                                           EF.Functions.ILike(x.Correspondent!.Iban!, ibanPattern, SearchPattern.EscapeCharacter));
        }

        return receipts;
    }

    private record RunningTotals
    {
        public required string Number { get; init; }
        public required decimal RunningBankAmount { get; init; }
        public required decimal RunningCashAmount { get; init; }
        public required decimal RunningDepositAmount { get; init; }
    }

    /// <summary>
    /// The receipt entity with the aggregated positions. The correspondent is mapped after loading, because it is stored as JSON.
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
        public DateOnly? BookedAt { get; init; }
        public required string Purpose { get; init; }
        public string? Comment { get; init; }
        public string? ApprovalComment { get; init; }
        public required PaymentType PaymentType { get; init; }
        public required ReceiptType Type { get; init; }
        public ReceiptCorrespondent? Correspondent { get; init; }
        public required string BudgetPotKey { get; init; }
        public required int PositionsCount { get; init; }
        public required decimal TotalAmount { get; init; }
        public required decimal TotalDepositAmount { get; init; }
        public ReceiptPositionState? State { get; init; }
        public required List<SignedSlot> SignedSlots { get; init; }
    }

    private record SignedSlot(ReceiptDocumentType DocumentType, string SignatureType);
}
