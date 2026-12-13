using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.UpdateBudget.Errors;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageBudgets.Tasks.DeleteBudget;

public interface IDeleteBudgetTask
{
    /// <summary>
    /// Deletes an unapproved budget with its groups and pots. Approved budgets can no longer be deleted.
    /// </summary>
    Task<Result> Delete(string accountingUnitKey, string fiscalYearKey, string key, CancellationToken ct);
}

public class DeleteBudgetTask(
    EFinanzerDbContext context,
    ILogger<DeleteBudgetTask> logger
    ) : IDeleteBudgetTask
{
    public async Task<Result> Delete(string accountingUnitKey, string fiscalYearKey, string key, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);

        var budget = await context.Budgets
            .AsTracking()
            .Include(x => x.Groups!)
            .ThenInclude(x => x.PotVersions)
            .FirstOrDefaultAsync(x => x.AccountingUnitKey == accountingUnitKey &&
                                      x.FiscalYearKey == fiscalYearKey &&
                                      x.Key == key, ct);
        if (budget is null)
            return new NotFoundError(nameof(Budget), $"{accountingUnitKey}/{fiscalYearKey}/{key}");

        if (budget.ApprovedAt is not null)
            return new BudgetAlreadyApprovedError(key, accountingUnitKey, fiscalYearKey);

        var potKeys = budget.Groups!.SelectMany(x => x.PotVersions!).Select(x => x.BudgetPotKey).ToList();

        // Groups and pot versions are deleted with the budget
        context.Budgets.Remove(budget);
        await context.SaveChangesAsync(ct);
        await context.RemoveUnusedPots(accountingUnitKey, fiscalYearKey, potKeys, ct);

        await transaction.CommitAsync(ct);

        logger.LogInformation("Deleted budget {BudgetKey} in fiscal year {FiscalYearKey} of accounting unit {AccountingUnitKey}",
            key, fiscalYearKey, accountingUnitKey);
        return Result.Ok();
    }
}
