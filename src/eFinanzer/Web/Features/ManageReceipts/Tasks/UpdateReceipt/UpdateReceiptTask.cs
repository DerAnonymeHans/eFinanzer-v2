using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt;

public interface IUpdateReceiptTask
{
    Task<Result> Update(UpdateReceiptCommand command, CancellationToken ct);
}

public class UpdateReceiptTask(
    EFinanzerDbContext context,
    TimeProvider timeProvider,
    ILogger<UpdateReceiptTask> logger
    ) : IUpdateReceiptTask
{
    public async Task<Result> Update(UpdateReceiptCommand command, CancellationToken ct)
    {
        Result[] validations =
        [
            ReceiptValidation.ValidatePurpose(command.Purpose),
            ReceiptValidation.ValidateComment(command.Comment),
            ReceiptValidation.ValidateApprovalComment(command.ApprovalComment),
            ReceiptValidation.ValidatePaymentType(command.PaymentType),
            ReceiptValidation.ValidateType(command.Type),
            ReceiptValidation.ValidateBudgetPot(command.Type, command.BudgetPotKey),
            ReceiptValidation.ValidateCorrespondent(command.Correspondent),
            ReceiptValidation.ValidatePositionCount(command.Positions?.Length),
            .. command.Positions?.Select((x, i) => ReceiptValidation.ValidatePosition(i, x.Description, x.Comment,
                x.Amount, x.DepositAmount, x.State)) ?? [],
            ValidatePositionIds(command.Positions),
        ];
        var failedValidation = validations.FirstOrDefault(x => x.IsError);
        if (failedValidation is not null)
            return failedValidation;

        var number = ReceiptValidation.NormalizeNumber(command.Number);
        var receipt = await context.Receipts
            .AsTracking()
            .Include(x => x.Positions)
            .FirstOrDefaultAsync(x => x.AccountingUnitKey == command.AccountingUnitKey &&
                                      x.FiscalYearKey == command.FiscalYearKey &&
                                      x.Number == number, ct);
        if (receipt is null)
            return new NotFoundError(nameof(Receipt), $"{command.AccountingUnitKey}/{command.FiscalYearKey}/{number}");

        var today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        var budgetPotKey = ReceiptValidation.ResolveBudgetPotKey(command.Type, command.BudgetPotKey);
        var referenceValidation = await context.ValidateReferences(command.AccountingUnitKey, command.FiscalYearKey,
            command.ReceiptAt, budgetPotKey, receipt.BudgetPotKey, today, ct);
        if (referenceValidation.IsError)
            return referenceValidation;

        // Not null, checked by the validation
        var positions = command.Positions!;
        var existingPositions = receipt.Positions!.ToDictionary(x => x.Id);
        var unknownPositionId = positions
            .Select(x => x.Id)
            .FirstOrDefault(id => id is not null && !existingPositions.ContainsKey(id.Value));
        if (unknownPositionId is not null)
            return new NotFoundError(nameof(ReceiptPosition), unknownPositionId.Value.ToString());

        var now = timeProvider.GetUtcNow();

        receipt.ReceiptAt = command.ReceiptAt;
        receipt.BookedAt = command.BookedAt;
        receipt.Purpose = command.Purpose.Trim();
        receipt.Comment = command.Comment;
        receipt.ApprovalComment = command.ApprovalComment;
        receipt.PaymentType = command.PaymentType;
        receipt.Type = command.Type;
        receipt.Correspondent = command.Correspondent?.ToEntity();
        receipt.BudgetPotKey = budgetPotKey;
        context.Entry(receipt).Property(x => x.UpdatedAt).CurrentValue = now;

        var keptPositionIds = positions.Where(x => x.Id is not null).Select(x => x.Id!.Value).ToHashSet();
        context.ReceiptPositions.RemoveRange(existingPositions.Values.Where(x => !keptPositionIds.Contains(x.Id)));

        foreach (var input in positions)
        {
            if (input.Id is null)
            {
                receipt.Positions!.Add(new ReceiptPosition
                {
                    ReceiptId = receipt.Id,
                    CreatedAt = now,
                    UpdatedAt = now,
                    Description = input.Description.Trim(),
                    Comment = input.Comment,
                    Amount = input.Amount,
                    DepositAmount = input.DepositAmount,
                    State = input.State,
                });
                continue;
            }

            var position = existingPositions[input.Id.Value];
            position.Description = input.Description.Trim();
            position.Comment = input.Comment;
            position.Amount = input.Amount;
            position.DepositAmount = input.DepositAmount;
            position.State = input.State;

            // Only positions that actually changed get a new timestamp
            var positionEntry = context.Entry(position);
            if (positionEntry.State == EntityState.Modified)
                positionEntry.Property(x => x.UpdatedAt).CurrentValue = now;
        }

        await context.SaveChangesAsync(ct);

        logger.LogInformation("Updated receipt {ReceiptNumber} in fiscal year {FiscalYearKey} of accounting unit {AccountingUnitKey}",
            number, command.FiscalYearKey, command.AccountingUnitKey);
        return Result.Ok();
    }

    private static Result ValidatePositionIds(UpdateReceiptPosition[]? positions)
    {
        var duplicateId = positions?
            .Where(x => x.Id is not null)
            .GroupBy(x => x.Id)
            .FirstOrDefault(x => x.Count() > 1);
        if (duplicateId is not null)
            return new InvalidInputError("Positions", $"Position {duplicateId.Key} is listed more than once");

        return Result.Ok();
    }
}
