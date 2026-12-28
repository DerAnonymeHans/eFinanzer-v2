using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageReceipts;

public static class DatabaseExtensions
{
    /// <summary>
    /// Locks the receipt until the end of the transaction. Returns its id, null if it does not exist.
    /// </summary>
    public static async Task<int?> LockReceipt(this EFinanzerDbContext context, string accountingUnitKey,
        string fiscalYearKey, string number, CancellationToken ct)
    {
        var ids = await context.Database
            .SqlQuery<int>($"""
                SELECT "Id" FROM "Receipts"
                WHERE "AccountingUnitKey" = {accountingUnitKey} AND "FiscalYearKey" = {fiscalYearKey} AND "Number" = {number}
                FOR UPDATE
                """)
            .ToListAsync(ct);
        return ids.Count == 0 ? null : ids[0];
    }

    public static IQueryable<Receipt> IncludePositionsAndFiles(this IQueryable<Receipt> receipts) => receipts
        .Include(x => x.Files)
        .Include(x => x.Positions!)
        .ThenInclude(x => x.Files)
        .AsSplitQuery();
}
