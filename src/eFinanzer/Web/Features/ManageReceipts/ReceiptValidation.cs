using System.Numerics;
using System.Text.RegularExpressions;
using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets;
using eFinanzer.Features.ManageReceipts.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageReceipts;

/// <summary>
/// Input constraints of a receipt, shared by the create and update tasks
/// </summary>
public static partial class ReceiptValidation
{
    public const int PurposeMaxLength = 300;
    public const int DescriptionMaxLength = 300;
    public const int CommentMaxLength = 200;
    public const int ApprovalCommentMaxLength = 300;
    public const int CorrespondentNameMaxLength = 100;
    public const int CorrespondentBankMaxLength = 100;
    public const int CorrespondentAddresslineMaxLength = 100;
    public const int MaxPositions = 20;
    private const int AmountDecimals = 2;

    /// <summary>
    /// Letter, digit, letter, e.g. <c>A1B</c>
    /// </summary>
    [GeneratedRegex("^[A-Z][0-9][A-Z]$")]
    private static partial Regex NumberRegex();

    /// <summary>
    /// Country code, check digits and 11 to 30 alphanumeric characters of the account
    /// </summary>
    [GeneratedRegex("^[A-Z]{2}[0-9]{2}[A-Z0-9]{11,30}$")]
    private static partial Regex IbanRegex();

    /// <summary>
    /// Numbers are stored in upper case, so clients may send them in any case
    /// </summary>
    public static string NormalizeNumber(string number) => number.Trim().ToUpperInvariant();

    public static bool IsValidNumber(string number) => NumberRegex().IsMatch(number);

    public static string? NormalizeIban(string? iban)
        => string.IsNullOrWhiteSpace(iban) ? null : iban.Replace(" ", "").ToUpperInvariant();

    public static Result ValidatePurpose(string? purpose)
    {
        if (string.IsNullOrWhiteSpace(purpose) || purpose.Trim().Length > PurposeMaxLength)
            return new InvalidInputError("Purpose", $"Purpose must be between 1 and {PurposeMaxLength} characters long");

        return Result.Ok();
    }

    public static Result ValidateComment(string? comment)
    {
        if (comment?.Length > CommentMaxLength)
            return new InvalidInputError("Comment", $"Comment must not be longer than {CommentMaxLength} characters");

        return Result.Ok();
    }

    public static Result ValidateApprovalComment(string? approvalComment)
    {
        if (approvalComment?.Length > ApprovalCommentMaxLength)
            return new InvalidInputError("ApprovalComment", $"ApprovalComment must not be longer than {ApprovalCommentMaxLength} characters");

        return Result.Ok();
    }

    public static Result ValidatePaymentType(PaymentType paymentType)
    {
        if (!Enum.IsDefined(paymentType))
            return new InvalidInputError("PaymentType", $"Payment type '{paymentType}' does not exist");

        return Result.Ok();
    }

    public static Result ValidateType(ReceiptType type)
    {
        if (!Enum.IsDefined(type))
            return new InvalidInputError("Type", $"Receipt type '{type}' does not exist");

        return Result.Ok();
    }

    /// <summary>
    /// Fixed income pot the receipts of the type are booked on, null if the pot is chosen by the client
    /// </summary>
    public static string? GetFixedBudgetPotKey(ReceiptType type) => type switch
    {
        ReceiptType.Carryover => BudgetPot.CarryOverKey,
        ReceiptType.BudgetInstallment => BudgetPot.BudgetInstallmentsKey,
        _ => null,
    };

    /// <summary>
    /// Standard receipts are booked on a pot chosen by the client, which must not be one of the fixed income pots.
    /// Carryover and BudgetInstallment receipts are always booked on their fixed income pot, so no pot may be given.
    /// </summary>
    public static Result ValidateBudgetPot(ReceiptType type, string? budgetPotKey)
    {
        if (GetFixedBudgetPotKey(type) is not null)
        {
            return budgetPotKey is null
                ? Result.Ok()
                : new InvalidInputError("BudgetPotKey", $"BudgetPotKey must not be set for {type} receipts");
        }

        if (string.IsNullOrWhiteSpace(budgetPotKey))
            return new InvalidInputError("BudgetPotKey", $"BudgetPotKey is required for {type} receipts");

        if (BudgetValidation.RequiredIncomePotKeys.Contains(budgetPotKey))
            return new InvalidInputError("BudgetPotKey", $"Budget pot '{budgetPotKey}' can't be used for {type} receipts");

        return Result.Ok();
    }

    /// <summary>
    /// Pot the receipt is booked on. Only valid after <see cref="ValidateBudgetPot"/> succeeded.
    /// </summary>
    public static string ResolveBudgetPotKey(ReceiptType type, string? budgetPotKey)
        => GetFixedBudgetPotKey(type) ?? budgetPotKey!;

    public static Result ValidateCorrespondent(ReceiptCorrespondentDto? correspondent)
    {
        if (correspondent is null)
            return Result.Ok();

        if (string.IsNullOrWhiteSpace(correspondent.Name) || correspondent.Name.Trim().Length > CorrespondentNameMaxLength)
            return new InvalidInputError("Correspondent.Name", $"Name must be between 1 and {CorrespondentNameMaxLength} characters long");

        if (correspondent.Bank?.Trim().Length > CorrespondentBankMaxLength)
            return new InvalidInputError("Correspondent.Bank", $"Bank must not be longer than {CorrespondentBankMaxLength} characters");

        if (correspondent.Addressline1?.Length > CorrespondentAddresslineMaxLength)
            return new InvalidInputError("Correspondent.Addressline1", $"Addressline1 must not be longer than {CorrespondentAddresslineMaxLength} characters");

        if (correspondent.Addressline2?.Length > CorrespondentAddresslineMaxLength)
            return new InvalidInputError("Correspondent.Addressline2", $"Addressline2 must not be longer than {CorrespondentAddresslineMaxLength} characters");

        var iban = NormalizeIban(correspondent.Iban);
        if (iban is not null && !IsValidIban(iban))
            return new InvalidInputError("Correspondent.Iban", $"'{correspondent.Iban}' is not a valid IBAN");

        return Result.Ok();
    }

    /// <summary>
    /// The JSON deserialization does not enforce non-nullable references, so missing positions are checked here
    /// </summary>
    public static Result ValidatePositionCount(int? count)
    {
        if (count is null)
            return new InvalidInputError("Positions", "Positions are required");

        if (count > MaxPositions)
            return new InvalidInputError("Positions", $"A receipt must not have more than {MaxPositions} positions");

        return Result.Ok();
    }

    /// <param name="index">Index of the position within the receipt, used in the field name of errors</param>
    public static Result ValidatePosition(int index, string? description, string? comment, decimal amount,
        decimal depositAmount, ReceiptPositionState state)
    {
        var field = $"Positions[{index}]";

        if (string.IsNullOrWhiteSpace(description) || description.Trim().Length > DescriptionMaxLength)
            return new InvalidInputError($"{field}.Description", $"Description must be between 1 and {DescriptionMaxLength} characters long");

        if (comment?.Length > CommentMaxLength)
            return new InvalidInputError($"{field}.Comment", $"Comment must not be longer than {CommentMaxLength} characters");

        if (decimal.Round(amount, AmountDecimals) != amount)
            return new InvalidInputError($"{field}.Amount", $"Amount must not have more than {AmountDecimals} decimal places");

        if (decimal.Round(depositAmount, AmountDecimals) != depositAmount)
            return new InvalidInputError($"{field}.DepositAmount", $"DepositAmount must not have more than {AmountDecimals} decimal places");

        if (!Enum.IsDefined(state))
            return new InvalidInputError($"{field}.State", $"State '{state}' does not exist");

        return Result.Ok();
    }

    /// <summary>
    /// The receipt must lie within its fiscal year and its budget pot must be part of the current budget of that
    /// fiscal year. Pots of drafts and of budgets that are not current yet or anymore can't be booked on, so a fiscal
    /// year without current budget has no receipts.
    /// </summary>
    /// <param name="existingBudgetPotKey">
    /// Pot the receipt is booked on already, which it may keep even if the current budget no longer contains it
    /// </param>
    public static async Task<Result> ValidateReferences(this EFinanzerDbContext context, string accountingUnitKey,
        string fiscalYearKey, DateOnly receiptAt, string budgetPotKey, string? existingBudgetPotKey, DateOnly today,
        CancellationToken ct)
    {
        var fiscalYear = await context.FiscalYears
            .Where(x => x.AccountingUnitKey == accountingUnitKey && x.Key == fiscalYearKey)
            .Select(x => new { x.StartDate, x.EndDate })
            .FirstOrDefaultAsync(ct);
        if (fiscalYear is null)
            return new NotFoundError(nameof(FiscalYear), $"{accountingUnitKey}/{fiscalYearKey}");

        if (receiptAt < fiscalYear.StartDate || receiptAt > fiscalYear.EndDate)
            return new InvalidInputError("ReceiptAt", $"ReceiptAt must be within the fiscal year ({fiscalYear.StartDate:yyyy-MM-dd} to {fiscalYear.EndDate:yyyy-MM-dd})");

        if (budgetPotKey == existingBudgetPotKey)
            return Result.Ok();

        var currentBudgetId = await context.GetCurrentBudgets(accountingUnitKey, fiscalYearKey, today)
            .Select(x => (int?)x.Id)
            .FirstOrDefaultAsync(ct);
        var isInCurrentBudget = currentBudgetId is not null && await context.BudgetPotVersions
            .AnyAsync(x => x.BudgetGroup!.BudgetId == currentBudgetId && x.BudgetPotKey == budgetPotKey, ct);
        if (isInCurrentBudget)
            return Result.Ok();

        var budgetPotExists = await context.BudgetPots
            .AnyAsync(x => x.AccountingUnitKey == accountingUnitKey &&
                           x.FiscalYearKey == fiscalYearKey &&
                           x.Key == budgetPotKey, ct);
        if (!budgetPotExists)
            return new NotFoundError(nameof(BudgetPot), $"{accountingUnitKey}/{fiscalYearKey}/{budgetPotKey}");

        return new InvalidInputError("BudgetPotKey", $"Budget pot '{budgetPotKey}' is not part of the current budget");
    }

    /// <summary>
    /// ISO 13616 check: the IBAN with its first four characters moved to the end and letters replaced by 10 to 35
    /// must leave a remainder of 1 when divided by 97
    /// </summary>
    private static bool IsValidIban(string iban)
    {
        if (!IbanRegex().IsMatch(iban))
            return false;

        var digits = string.Concat((iban[4..] + iban[..4]).Select(c => char.IsLetter(c) ? (c - 'A' + 10).ToString() : c.ToString()));
        return BigInteger.Parse(digits) % 97 == 1;
    }
}
