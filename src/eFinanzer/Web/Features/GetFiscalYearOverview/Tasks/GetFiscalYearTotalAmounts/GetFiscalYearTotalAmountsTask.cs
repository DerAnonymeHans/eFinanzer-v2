using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.GetFiscalYearOverview.Tasks.GetFiscalYearTotalAmounts.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.GetFiscalYearOverview.Tasks.GetFiscalYearTotalAmounts;

public interface IGetFiscalYearTotalAmountsTask
{
    /// <summary>
    /// Totals of the positions of all receipts of the fiscal year, by payment type and position state
    /// </summary>
    Task<Result<GetFiscalYearTotalAmountsDto>> GetTotals(string accountingUnitKey, string fiscalYearKey, CancellationToken ct);
}

public class GetFiscalYearTotalAmountsTask(
    EFinanzerDbContext context
    ) : IGetFiscalYearTotalAmountsTask
{
    public async Task<Result<GetFiscalYearTotalAmountsDto>> GetTotals(string accountingUnitKey, string fiscalYearKey, CancellationToken ct)
    {
        // Distinguishes an unknown fiscal year from one without receipts
        var fiscalYearExists = await context.FiscalYears
            .AnyAsync(x => x.AccountingUnitKey == accountingUnitKey && x.Key == fiscalYearKey, ct);
        if (!fiscalYearExists)
            return new NotFoundError(nameof(FiscalYear), $"{accountingUnitKey}/{fiscalYearKey}");

        var totals = await context.ReceiptPositions
            .Where(x => x.Receipt!.AccountingUnitKey == accountingUnitKey && x.Receipt.FiscalYearKey == fiscalYearKey)
            .GroupBy(_ => 1)
            .Select(g => new Totals
            {
                CashPlanned = g.Sum(x => x.Receipt!.PaymentType == PaymentType.Cash ? x.Amount : 0),
                CashPayable = g.Sum(x => x.Receipt!.PaymentType == PaymentType.Cash && x.State != ReceiptPositionState.Planned ? x.Amount : 0),
                CashBooked = g.Sum(x => x.Receipt!.PaymentType == PaymentType.Cash && x.State == ReceiptPositionState.Booked ? x.Amount : 0),
                BankPlanned = g.Sum(x => x.Receipt!.PaymentType == PaymentType.Bank ? x.Amount : 0),
                BankPayable = g.Sum(x => x.Receipt!.PaymentType == PaymentType.Bank && x.State != ReceiptPositionState.Planned ? x.Amount : 0),
                BankBooked = g.Sum(x => x.Receipt!.PaymentType == PaymentType.Bank && x.State == ReceiptPositionState.Booked ? x.Amount : 0),
                DepositPlanned = g.Sum(x => x.DepositAmount),
                DepositPayable = g.Sum(x => x.State != ReceiptPositionState.Planned ? x.DepositAmount : 0),
                DepositBooked = g.Sum(x => x.State == ReceiptPositionState.Booked ? x.DepositAmount : 0),
            })
            .FirstOrDefaultAsync(ct) ?? new Totals();

        return new GetFiscalYearTotalAmountsDto
        {
            TotalCashAmount = new TotalAmountsByStateDto
            {
                Planned = totals.CashPlanned,
                Payable = totals.CashPayable,
                Booked = totals.CashBooked,
            },
            TotalBankAmount = new TotalAmountsByStateDto
            {
                Planned = totals.BankPlanned,
                Payable = totals.BankPayable,
                Booked = totals.BankBooked,
            },
            TotalDepositAmount = new TotalAmountsByStateDto
            {
                Planned = totals.DepositPlanned,
                Payable = totals.DepositPayable,
                Booked = totals.DepositBooked,
            },
        };
    }

    private record Totals
    {
        public decimal CashPlanned { get; init; }
        public decimal CashPayable { get; init; }
        public decimal CashBooked { get; init; }
        public decimal BankPlanned { get; init; }
        public decimal BankPayable { get; init; }
        public decimal BankBooked { get; init; }
        public decimal DepositPlanned { get; init; }
        public decimal DepositPayable { get; init; }
        public decimal DepositBooked { get; init; }
    }
}
