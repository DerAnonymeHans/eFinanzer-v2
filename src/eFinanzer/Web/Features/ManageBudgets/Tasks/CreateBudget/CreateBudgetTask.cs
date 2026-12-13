using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace eFinanzer.Features.ManageBudgets.Tasks.CreateBudget;

public interface ICreateBudgetTask
{
    /// <summary>
    /// Creates an unapproved budget. It may be incomplete, it only has to be valid once it gets approved.
    /// </summary>
    Task<Result> Create(CreateBudgetCommand command, CancellationToken ct);
}

public class CreateBudgetTask(
    EFinanzerDbContext context,
    TimeProvider timeProvider,
    ILogger<CreateBudgetTask> logger
    ) : ICreateBudgetTask
{
    public async Task<Result> Create(CreateBudgetCommand command, CancellationToken ct)
    {
        Result[] validations =
        [
            BudgetValidation.ValidateKey(command.Key),
            BudgetValidation.ValidateTitle(command.Title),
            BudgetValidation.ValidateGroups(command.IncomeGroups, command.ExpenditureGroups),
        ];
        var failedValidation = validations.FirstOrDefault(x => x.IsError);
        if (failedValidation is not null)
            return failedValidation;

        var fiscalYearExists = await context.FiscalYears
            .AnyAsync(x => x.AccountingUnitKey == command.AccountingUnitKey && x.Key == command.FiscalYearKey, ct);
        if (!fiscalYearExists)
            return new NotFoundError(nameof(FiscalYear), $"{command.AccountingUnitKey}/{command.FiscalYearKey}");

        if (await BudgetExists(command, ct))
            return new BudgetAlreadyExistsError(command.Key, command.AccountingUnitKey, command.FiscalYearKey);

        var potsResult = await context.AddMissingPots(command.AccountingUnitKey, command.FiscalYearKey, budgetId: null,
            command.IncomeGroups, command.ExpenditureGroups, ct);
        if (potsResult.IsError)
            return potsResult;

        context.Budgets.Add(new Budget
        {
            Key = command.Key,
            AccountingUnitKey = command.AccountingUnitKey,
            FiscalYearKey = command.FiscalYearKey,
            CreatorId = command.CreatorId,
            CreatedAt = timeProvider.GetUtcNow(),
            Title = command.Title,
            Description = command.Description,
            ValidFrom = command.ValidFrom,
            Groups = BudgetMapper.ToEntities(command.IncomeGroups, command.ExpenditureGroups,
                command.AccountingUnitKey, command.FiscalYearKey),
        });
        
        await context.SaveChangesAsync(ct);

        logger.LogInformation("Created budget {BudgetKey} in fiscal year {FiscalYearKey} of accounting unit {AccountingUnitKey}",
            command.Key, command.FiscalYearKey, command.AccountingUnitKey);
        return Result.Ok();
        
    }

    private Task<bool> BudgetExists(CreateBudgetCommand command, CancellationToken ct)
        => context.Budgets.AnyAsync(x => x.AccountingUnitKey == command.AccountingUnitKey &&
                                         x.FiscalYearKey == command.FiscalYearKey &&
                                         x.Key == command.Key, ct);
}
