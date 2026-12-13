using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.ApproveBudget.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.ApproveBudget.Models;
using eFinanzer.Features.ManageBudgets.Tasks.UpdateBudget.Errors;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageBudgets.Tasks.ApproveBudget;

public interface IApproveBudgetTask
{
    /// <summary>
    /// Approves a valid budget, after which it can no longer be changed. See <see cref="Validate"/> for the rules.
    /// </summary>
    Task<Result> Approve(ApproveBudgetCommand command, CancellationToken ct);

    /// <summary>
    /// Withdraws the approval of a budget, so it can be changed again and no longer counts as current budget
    /// </summary>
    Task<Result> Unapprove(string accountingUnitKey, string fiscalYearKey, string key, CancellationToken ct);

    /// <summary>
    /// Checks whether a budget could be approved. A budget is valid if
    /// <list type="bullet">
    /// <item>its <see cref="Budget.ValidFrom"/> is today or later,</item>
    /// <item>all of its pots have a name,</item>
    /// <item>it contains every pot of the fiscal year that has receipts, and</item>
    /// <item>the expenditures of its pots add up to its <see cref="Budget.ExpectedAmount"/>.</item>
    /// </list>
    /// </summary>
    Task<Result<BudgetValidationDto>> Validate(string accountingUnitKey, string fiscalYearKey, string key, CancellationToken ct);
}

public class ApproveBudgetTask(
    EFinanzerDbContext context,
    TimeProvider timeProvider,
    ILogger<ApproveBudgetTask> logger
    ) : IApproveBudgetTask
{
    public async Task<Result> Approve(ApproveBudgetCommand command, CancellationToken ct)
    {
        var budget = await context.Budgets
            .AsTracking()
            .FirstOrDefaultAsync(x => x.AccountingUnitKey == command.AccountingUnitKey &&
                                      x.FiscalYearKey == command.FiscalYearKey &&
                                      x.Key == command.Key, ct);
        if (budget is null)
            return new NotFoundError(nameof(Budget), $"{command.AccountingUnitKey}/{command.FiscalYearKey}/{command.Key}");

        if (budget.ApprovedAt is not null)
            return new BudgetAlreadyApprovedError(command.Key, command.AccountingUnitKey, command.FiscalYearKey);

        var problems = await FindProblems(budget, ct);
        if (problems.Length > 0)
            return new BudgetNotApprovableError(command.Key, command.AccountingUnitKey, command.FiscalYearKey, problems);

        budget.SetApprovedBy = command.ApproverId;
        budget.ApprovedAt = timeProvider.GetUtcNow();
        budget.ApprovalComment = command.ApprovalComment;
        await context.SaveChangesAsync(ct);

        logger.LogInformation("Approved budget {BudgetKey} in fiscal year {FiscalYearKey} of accounting unit {AccountingUnitKey}",
            command.Key, command.FiscalYearKey, command.AccountingUnitKey);
        return Result.Ok();
    }

    public async Task<Result> Unapprove(string accountingUnitKey, string fiscalYearKey, string key, CancellationToken ct)
    {
        var budget = await context.Budgets
            .AsTracking()
            .FirstOrDefaultAsync(x => x.AccountingUnitKey == accountingUnitKey &&
                                      x.FiscalYearKey == fiscalYearKey &&
                                      x.Key == key, ct);
        if (budget is null)
            return new NotFoundError(nameof(Budget), $"{accountingUnitKey}/{fiscalYearKey}/{key}");

        if (budget.ApprovedAt is null)
            return new BudgetNotApprovedError(key, accountingUnitKey, fiscalYearKey);

        budget.SetApprovedBy = null;
        budget.ApprovedAt = null;
        budget.ApprovalComment = null;
        await context.SaveChangesAsync(ct);

        logger.LogInformation("Unapproved budget {BudgetKey} in fiscal year {FiscalYearKey} of accounting unit {AccountingUnitKey}",
            key, fiscalYearKey, accountingUnitKey);
        return Result.Ok();
    }

    public async Task<Result<BudgetValidationDto>> Validate(string accountingUnitKey, string fiscalYearKey, string key,
        CancellationToken ct)
    {
        var budget = await context.Budgets
            .FirstOrDefaultAsync(x => x.AccountingUnitKey == accountingUnitKey &&
                                      x.FiscalYearKey == fiscalYearKey &&
                                      x.Key == key, ct);
        if (budget is null)
            return new NotFoundError(nameof(Budget), $"{accountingUnitKey}/{fiscalYearKey}/{key}");

        return new BudgetValidationDto { Problems = await FindProblems(budget, ct) };
    }

    private async Task<BudgetProblemDto[]> FindProblems(Budget budget, CancellationToken ct)
    {
        var problems = new List<BudgetProblemDto>();

        var today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        if (budget.ValidFrom is null)
        {
            problems.Add(new BudgetProblemDto
            {
                Type = BudgetProblemType.ValidFromMissing,
                Message = "The budget has no start date",
            });
        }
        else if (budget.ValidFrom < today)
        {
            problems.Add(new BudgetProblemDto
            {
                Type = BudgetProblemType.ValidFromInPast,
                Message = $"The start date {budget.ValidFrom:yyyy-MM-dd} is in the past",
            });
        }

        var pots = await context.BudgetPotVersions
            .Where(x => x.BudgetGroup!.BudgetId == budget.Id)
            .Select(x => new { x.BudgetPotKey, x.Name, x.ExpenditureAmount })
            .ToListAsync(ct);
        var potKeys = pots.Select(x => x.BudgetPotKey).ToList();

        // Pots must have names
        var unnamedPotKeys = pots
            .Where(x => string.IsNullOrWhiteSpace(x.Name))
            .Select(x => x.BudgetPotKey)
            .Order()
            .ToArray();
        if (unnamedPotKeys.Length > 0)
        {
            problems.Add(new BudgetProblemDto
            {
                Type = BudgetProblemType.PotsWithoutName,
                Message = $"The pots {string.Join(", ", unnamedPotKeys)} have no name",
                PotKeys = unnamedPotKeys,
            });
        }

        // Receipts of pots missing from the budget would no longer belong to any pot of it. Carryover and
        // BudgetInstallment receipts have no pot.
        var missingPotKeys = await context.Receipts
            .Where(x => x.AccountingUnitKey == budget.AccountingUnitKey &&
                        x.FiscalYearKey == budget.FiscalYearKey &&
                        x.BudgetPotKey != null &&
                        !potKeys.Contains(x.BudgetPotKey))
            .Select(x => x.BudgetPotKey!)
            .Distinct()
            .OrderBy(x => x)
            .ToArrayAsync(ct);
        if (missingPotKeys.Length > 0)
        {
            problems.Add(new BudgetProblemDto
            {
                Type = BudgetProblemType.PotsWithReceiptsMissing,
                Message = $"The pots {string.Join(", ", missingPotKeys)} have receipts but are not part of the budget",
                PotKeys = missingPotKeys,
            });
        }

        var potSum = pots.Sum(x => x.ExpenditureAmount);
        if (potSum != budget.ExpectedAmount)
        {
            problems.Add(new BudgetProblemDto
            {
                Type = BudgetProblemType.ExpectedAmountMismatch,
                Message = $"The pot expenditures add up to {potSum} instead of the expected amount {budget.ExpectedAmount}",
            });
        }

        return problems.ToArray();
    }
}
