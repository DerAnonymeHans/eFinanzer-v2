using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;

namespace eFinanzer.Tests.Features.ManageReceipts;

public static class ReceiptTestData
{
    /// <summary>
    /// Budget pots of the fiscal years arranged by <see cref="SeedFiscalYears"/>
    /// </summary>
    public record BudgetPots(string Fsr2026, string Fsr2027, string Stura2026);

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

        // Distinct keys, so passing the pot of another fiscal year cannot accidentally hit a pot with the same key
        var budgetPots = new BudgetPots(Fsr2026: "P26", Fsr2027: "P27", Stura2026: "S26");
        context.AddRange(
            BudgetPot("fsr", "2026", budgetPots.Fsr2026),
            BudgetPot("fsr", "2027", budgetPots.Fsr2027),
            BudgetPot("stura", "2026", budgetPots.Stura2026));
        await context.SaveChangesAsync(ct);

        return budgetPots;
    }

    /// <summary>
    /// Gives each fiscal year arranged by <see cref="SeedFiscalYears"/> an approved budget valid from its start, which
    /// contains the pot of the fiscal year and the fixed income pots. Receipts can only be booked on pots of the
    /// current budget.
    /// </summary>
    public static async Task SeedCurrentBudgets(EFinanzerDbContext context, BudgetPots budgetPots, CancellationToken ct)
    {
        (string AccountingUnitKey, string FiscalYearKey)[] fiscalYears = [("fsr", "2026"), ("fsr", "2027"), ("stura", "2026")];
        context.AddRange(fiscalYears.SelectMany(x => FixedIncomePotKeys
            .Select(key => BudgetPot(x.AccountingUnitKey, x.FiscalYearKey, key, BudgetPotType.Income))));
        context.AddRange(
            CurrentBudget("fsr", "2026", budgetPots.Fsr2026),
            CurrentBudget("fsr", "2027", budgetPots.Fsr2027),
            CurrentBudget("stura", "2026", budgetPots.Stura2026));
        await context.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Income pots every budget has to contain, Carryover and BudgetInstallment receipts are booked on them
    /// </summary>
    public static readonly string[] FixedIncomePotKeys = [CarryOverKey, BudgetInstallmentsKey];

    // The method BudgetPot hides the entity in classes importing this one
    public const string CarryOverKey = eFinanzer.Common.Database.Models.BudgetPot.CarryOverKey;
    public const string BudgetInstallmentsKey = eFinanzer.Common.Database.Models.BudgetPot.BudgetInstallmentsKey;

    /// <summary>
    /// Approved budget valid from the start of its fiscal year with the given existing pots as expenditure pots and
    /// the existing fixed income pots
    /// </summary>
    public static Budget CurrentBudget(string accountingUnitKey, string fiscalYearKey, params string[] potKeys) => new()
    {
        Key = "CUR",
        AccountingUnitKey = accountingUnitKey,
        FiscalYearKey = fiscalYearKey,
        CreatorId = "alice",
        CreatedAt = new DateTimeOffset(2025, 12, 1, 12, 0, 0, TimeSpan.Zero),
        SetApprovedBy = "bob",
        ApprovedAt = new DateTimeOffset(2025, 12, 2, 12, 0, 0, TimeSpan.Zero),
        ValidFrom = new DateOnly(int.Parse(fiscalYearKey), 1, 1),
        Groups =
        [
            BudgetGroup(accountingUnitKey, fiscalYearKey, BudgetPotType.Income, FixedIncomePotKeys),
            BudgetGroup(accountingUnitKey, fiscalYearKey, BudgetPotType.Expenditure, potKeys),
        ],
    };

    private static BudgetGroup BudgetGroup(string accountingUnitKey, string fiscalYearKey, BudgetPotType type,
        string[] potKeys) => new()
    {
        Key = "G1",
        Type = type,
        BudgetId = 0,
        PotVersions = potKeys
            .Select(potKey => new BudgetPotVersion
            {
                BudgetPotKey = potKey,
                AccountingUnitKey = accountingUnitKey,
                FiscalYearKey = fiscalYearKey,
                Name = $"Topf {potKey}",
                BudgetGroupId = 0,
            })
            .ToList(),
    };

    private static FiscalYear FiscalYear(string accountingUnitKey, string key) => new()
    {
        AccountingUnitKey = accountingUnitKey,
        Key = key,
        StartDate = new DateOnly(int.Parse(key), 1, 1),
        EndDate = new DateOnly(int.Parse(key), 12, 31),
    };

    public static BudgetPot BudgetPot(string accountingUnitKey, string fiscalYearKey, string key,
        BudgetPotType type = BudgetPotType.Expenditure) => new()
    {
        Key = key,
        AccountingUnitKey = accountingUnitKey,
        FiscalYearKey = fiscalYearKey,
        Type = type,
    };

    /// <summary>
    /// Receipt with its own new budget pot in the fiscal year of the receipt. The pot has no budget, so the receipt
    /// adds no budgets to the fiscal year.
    /// </summary>
    public static Receipt ReceiptWithBudgetPot(string accountingUnitKey, string fiscalYearKey, string number = "A1A")
    {
        var budgetPotKey = $"P{number}";
        return Receipt(number, budgetPotKey, accountingUnitKey, fiscalYearKey) with
        {
            BudgetPot = BudgetPot(accountingUnitKey, fiscalYearKey, budgetPotKey),
        };
    }

    public static Receipt Receipt(string number, string budgetPotKey, string accountingUnitKey = "fsr",
        string fiscalYearKey = "2026", params ReceiptPosition[] positions) => new()
    {
        Number = number,
        AccountingUnitKey = accountingUnitKey,
        FiscalYearKey = fiscalYearKey,
        CreatorId = "alice",
        CreatedAt = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero),
        UpdatedAt = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero),
        ReceiptAt = new DateOnly(2026, 3, 1),
        Purpose = "Einkauf",
        PaymentType = PaymentType.Bank,
        BudgetPotKey = budgetPotKey,
        Positions = [.. positions],
    };

    public static ReceiptPosition Position(string description, decimal amount = -10m,
        ReceiptPositionState state = ReceiptPositionState.Booked) => new()
    {
        ReceiptId = 0,
        CreatedAt = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero),
        UpdatedAt = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero),
        Description = description,
        Amount = amount,
        State = state,
    };
}
