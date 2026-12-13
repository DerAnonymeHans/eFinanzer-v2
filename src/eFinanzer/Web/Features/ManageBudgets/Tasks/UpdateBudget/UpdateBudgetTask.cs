using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.UpdateBudget.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.UpdateBudget.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageBudgets.Tasks.UpdateBudget;

public interface IUpdateBudgetTask
{
    /// <summary>
    /// Replaces the content of an unapproved budget. It may be incomplete, it only has to be valid once it gets
    /// approved. Approved budgets can no longer be changed.
    /// </summary>
    Task<Result> Update(UpdateBudgetCommand command, CancellationToken ct);
}

public class UpdateBudgetTask(
    EFinanzerDbContext context,
    ILogger<UpdateBudgetTask> logger
    ) : IUpdateBudgetTask
{
    public async Task<Result> Update(UpdateBudgetCommand command, CancellationToken ct)
    {
        Result[] validations =
        [
            BudgetValidation.ValidateTitle(command.Title),
            BudgetValidation.ValidateGroups(command.IncomeGroups, command.ExpenditureGroups),
        ];
        var failedValidation = validations.FirstOrDefault(x => x.IsError);
        if (failedValidation is not null)
            return failedValidation;

        await using var transaction = await context.Database.BeginTransactionAsync(ct);

        var budget = await context.Budgets
            .AsTracking()
            .Include(x => x.Groups!)
            .ThenInclude(x => x.PotVersions)
            .FirstOrDefaultAsync(x => x.AccountingUnitKey == command.AccountingUnitKey &&
                                      x.FiscalYearKey == command.FiscalYearKey &&
                                      x.Key == command.Key, ct);
        if (budget is null)
            return new NotFoundError(nameof(Budget), $"{command.AccountingUnitKey}/{command.FiscalYearKey}/{command.Key}");

        if (budget.ApprovedAt is not null)
            return new BudgetAlreadyApprovedError(command.Key, command.AccountingUnitKey, command.FiscalYearKey);

        var previousPotKeys = budget.Groups!.SelectMany(x => x.PotVersions!).Select(x => x.BudgetPotKey).ToHashSet();

        budget.Title = command.Title;
        budget.Description = command.Description;
        budget.ValidFrom = command.ValidFrom;

        // The groups and pots are replaced as a whole, their ids are never exposed
        context.BudgetGroups.RemoveRange(budget.Groups!);
        var potsResult = await context.AddMissingPots(command.AccountingUnitKey, command.FiscalYearKey, budget.Id,
            command.IncomeGroups, command.ExpenditureGroups, ct);
        if (potsResult.IsError)
            return potsResult;

        budget.Groups!.AddRange(BudgetMapper.ToEntities(command.IncomeGroups, command.ExpenditureGroups,
            command.AccountingUnitKey, command.FiscalYearKey));
        await context.SaveChangesAsync(ct);

        var removedPotKeys = previousPotKeys
            .Except(command.IncomeGroups.Concat(command.ExpenditureGroups).SelectMany(x => x.Pots).Select(x => x.Key))
            .ToList();
        await context.RemoveUnusedPots(command.AccountingUnitKey, command.FiscalYearKey, removedPotKeys, ct);

        await transaction.CommitAsync(ct);

        logger.LogInformation("Updated budget {BudgetKey} in fiscal year {FiscalYearKey} of accounting unit {AccountingUnitKey}",
            command.Key, command.FiscalYearKey, command.AccountingUnitKey);
        return Result.Ok();
    }
}
