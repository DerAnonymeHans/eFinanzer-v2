using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.GetFiscalYearOverview.Tasks.GetFiscalYearTotalAmounts;
using eFinanzer.Features.GetFiscalYearOverview.Tasks.GetFiscalYearTotalAmounts.Models;
using eFinanzer.Tests.Infrastructure;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.GetFiscalYearOverview.Tasks;

public class GetFiscalYearTotalAmountsTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private BudgetPots _budgetPots = null!;

    private GetFiscalYearTotalAmountsTask MyTask => new(Database.CreateContext());

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _budgetPots = await SeedFiscalYears(Context, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Get_UnknownFiscalYear_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.GetTotals("fsr", "1999", CancellationToken.None);

        // Assert
        Assert.IsType<NotFoundError>(result.Error);
    }

    [Fact]
    public async Task Get_NoReceipts_ReturnsZeros()
    {
        // Act
        var result = await MyTask.GetTotals("fsr", "2026", CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess, result.Error?.Message);
        var zero = new TotalAmountsByStateDto { Planned = 0m, Payable = 0m, Completed = 0m };
        Assert.Equal(zero, result.Value.TotalCashAmount);
        Assert.Equal(zero, result.Value.TotalBankAmount);
        Assert.Equal(zero, result.Value.TotalDepositAmount);
    }

    [Fact]
    public async Task Get_Positions_SumsByPaymentTypeAndPositionState()
    {
        // Arrange
        Context.Receipts.AddRange(
            // One receipt with positions in all states: the state of each position counts, not the one of the receipt
            Receipt("A1A", _budgetPots.Fsr2026, positions:
            [
                Position("Geplant", -100m, ReceiptPositionState.Planned) with { DepositAmount = 1m },
                Position("Zahlbar", -20m, ReceiptPositionState.Payable) with { DepositAmount = 2m },
                Position("Erledigt", -3m, ReceiptPositionState.Completed) with { DepositAmount = 4m },
            ]) with { PaymentType = PaymentType.Bank },
            Receipt("B2B", _budgetPots.Fsr2026, positions:
            [
                Position("Geplant", -400m, ReceiptPositionState.Planned) with { DepositAmount = 8m },
                Position("Erledigt", 50m, ReceiptPositionState.Completed) with { DepositAmount = 16m },
            ]) with { PaymentType = PaymentType.Cash },
            Receipt("C3C", _budgetPots.Fsr2026) with { PaymentType = PaymentType.Cash },
            // Other fiscal years, which must not be counted
            Receipt("A1A", _budgetPots.Fsr2027, fiscalYearKey: "2027", positions: [Position("Anderes Jahr", -1000m)]),
            Receipt("A1A", _budgetPots.Stura2026, accountingUnitKey: "stura", positions: [Position("Andere Einheit", -1000m)]));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.GetTotals("fsr", "2026", CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(new TotalAmountsByStateDto { Planned = -123m, Payable = -23m, Completed = -3m }, result.Value.TotalBankAmount);
        Assert.Equal(new TotalAmountsByStateDto { Planned = -350m, Payable = 50m, Completed = 50m }, result.Value.TotalCashAmount);
        Assert.Equal(new TotalAmountsByStateDto { Planned = 31m, Payable = 22m, Completed = 20m }, result.Value.TotalDepositAmount);
    }
}
