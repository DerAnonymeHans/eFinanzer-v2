using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;

namespace eFinanzer.Tests.Features.ManageReceipts;

public static class ReceiptTestData
{
    /// <summary>
    /// Budget pots of the fiscal years arranged by <see cref="SeedFiscalYears"/>
    /// </summary>
    public record BudgetPots(int Fsr2026, int Fsr2027, int Stura2026);

    /// <summary>
    /// Accounting units fsr and stura, fiscal years fsr/2026 (2026-01-01 to 2026-12-31), fsr/2027 and stura/2026, each
    /// with one budget pot
    /// </summary>
    public static async Task<BudgetPots> SeedFiscalYears(EFinanzerDbContext context, CancellationToken ct)
    {
        context.AddRange(
            new AccountingUnit { Key = "fsr" },
            new AccountingUnit { Key = "stura" },
            FiscalYear("fsr", "2026"),
            FiscalYear("fsr", "2027"),
            FiscalYear("stura", "2026"));

        var fsr2026 = BudgetPot("fsr", "2026");
        var fsr2027 = BudgetPot("fsr", "2027");
        var stura2026 = BudgetPot("stura", "2026");
        context.AddRange(fsr2026, fsr2027, stura2026);
        await context.SaveChangesAsync(ct);

        return new BudgetPots(fsr2026.Id, fsr2027.Id, stura2026.Id);
    }

    private static FiscalYear FiscalYear(string accountingUnitKey, string key) => new()
    {
        AccountingUnitKey = accountingUnitKey,
        Key = key,
        StartDate = new DateOnly(int.Parse(key), 1, 1),
        EndDate = new DateOnly(int.Parse(key), 12, 31),
    };

    private static BudgetPot BudgetPot(string accountingUnitKey, string fiscalYearKey) => new()
    {
        BudgetGroupId = 0,
        BudgetGroup = new BudgetGroup
        {
            BudgetId = 0,
            Budget = new Budget { AccountingUnitKey = accountingUnitKey, FiscalYearKey = fiscalYearKey },
        },
    };

    /// <summary>
    /// Receipt with its own new budget pot. The budget of the pot belongs to the fiscal year of the receipt, unless
    /// <paramref name="budgetFiscalYear"/> names another one, e.g. for tests counting the budgets of a fiscal year.
    /// </summary>
    public static Receipt ReceiptWithBudgetPot(string accountingUnitKey, string fiscalYearKey, string number = "A1A",
        (string AccountingUnitKey, string FiscalYearKey)? budgetFiscalYear = null)
    {
        var (budgetAccountingUnitKey, budgetFiscalYearKey) = budgetFiscalYear ?? (accountingUnitKey, fiscalYearKey);
        return Receipt(number, 0, accountingUnitKey, fiscalYearKey) with
        {
            BudgetPot = BudgetPot(budgetAccountingUnitKey, budgetFiscalYearKey),
        };
    }

    public static Receipt Receipt(string number, int budgetPotId, string accountingUnitKey = "fsr",
        string fiscalYearKey = "2026", params ReceiptPosition[] positions) => new()
    {
        Number = number,
        AccountingUnitKey = accountingUnitKey,
        FiscalYearKey = fiscalYearKey,
        CreatorId = "alice",
        CreatedAt = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero),
        UpdatedAt = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero),
        ReceiptAt = new DateOnly(2026, 3, 1),
        PaymentType = PaymentType.Bank,
        BudgetPotId = budgetPotId,
        Positions = [.. positions],
    };

    public static ReceiptPosition Position(string description, decimal amount = -10m,
        ReceiptPositionState state = ReceiptPositionState.Completed) => new()
    {
        ReceiptId = 0,
        CreatedAt = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero),
        UpdatedAt = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero),
        Description = description,
        Amount = amount,
        State = state,
    };
}
