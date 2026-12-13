using System.Text.RegularExpressions;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Models;

namespace eFinanzer.Features.ManageBudgets;

/// <summary>
/// Input constraints of a budget, shared by the create and update tasks. Budgets may be incomplete until they are
/// approved, so apart from the fixed income pots only what the database needs is checked here.
/// </summary>
public static partial class BudgetValidation
{
    public const int KeyMaxLength = 10;
    public const int TitleMaxLength = 50;
    public const int GroupKeyMaxLength = 5;
    public const int GroupNameMaxLength = 150;
    public const int PotKeyMaxLength = 5;
    public const int PotNameMaxLength = 150;

    [GeneratedRegex("^[a-zA-Z0-9_-]+$")]
    private static partial Regex KeyRegex();

    public static Result ValidateKey(string? key) => ValidateKey("Key", key, KeyMaxLength);

    public static Result ValidateTitle(string? title)
    {
        if (title?.Length > TitleMaxLength)
            return new InvalidInputError("Title", $"Title must not be longer than {TitleMaxLength} characters");

        return Result.Ok();
    }

    /// <summary>
    /// Pots every budget has to contain on its income side, as the Carryover and BudgetInstallment receipts are booked
    /// on them
    /// </summary>
    public static readonly string[] RequiredIncomePotKeys = [BudgetPot.CarryOverKey, BudgetPot.BudgetInstallmentsKey];

    public static Result ValidateGroups(BudgetGroupInput[]? incomeGroups, BudgetGroupInput[]? expenditureGroups)
    {
        // A pot can only be in one group of a budget, otherwise its data in the budget would be ambiguous
        var potKeys = new HashSet<string>();

        var incomeValidation = ValidateGroups("IncomeGroups", incomeGroups, potKeys);
        if (incomeValidation.IsError)
            return incomeValidation;

        // Checked before the expenditure groups, so that a fixed pot on the wrong side is reported as missing income
        // pot instead of as duplicate
        var missingIncomePotKey = RequiredIncomePotKeys.FirstOrDefault(x => !potKeys.Contains(x));
        if (missingIncomePotKey is not null)
            return new InvalidInputError("IncomeGroups", $"The income pot '{missingIncomePotKey}' is required");

        return ValidateGroups("ExpenditureGroups", expenditureGroups, potKeys);
    }

    /// <param name="field">Name of the validated side, used in the field name of errors</param>
    /// <param name="groups">Groups of the validated side</param>
    /// <param name="potKeys">Pot keys of the sides validated so far, extended by the ones of this side</param>
    private static Result ValidateGroups(string field, BudgetGroupInput[]? groups, HashSet<string> potKeys)
    {
        if (groups is null)
            return new InvalidInputError(field, $"{field} must be given, an empty list is allowed");

        // Both sides may use the same group keys
        var groupKeys = new HashSet<string>();
        for (var i = 0; i < groups.Length; i++)
        {
            var group = groups[i];
            var groupField = $"{field}[{i}]";

            var keyValidation = ValidateKey($"{groupField}.Key", group.Key, GroupKeyMaxLength);
            if (keyValidation.IsError)
                return keyValidation;

            if (!groupKeys.Add(group.Key))
                return new InvalidInputError($"{groupField}.Key", $"Group '{group.Key}' is listed more than once");

            if (group.Name?.Length > GroupNameMaxLength)
                return new InvalidInputError($"{groupField}.Name", $"Name must not be longer than {GroupNameMaxLength} characters");

            if (group.Pots is null)
                return new InvalidInputError($"{groupField}.Pots", "Pots must be given, an empty list is allowed");

            for (var j = 0; j < group.Pots.Length; j++)
            {
                var pot = group.Pots[j];
                var potField = $"{groupField}.Pots[{j}]";

                var potKeyValidation = ValidateKey($"{potField}.Key", pot.Key, PotKeyMaxLength);
                if (potKeyValidation.IsError)
                    return potKeyValidation;

                if (!potKeys.Add(pot.Key))
                    return new InvalidInputError($"{potField}.Key", $"Pot '{pot.Key}' is listed more than once in the budget");

                if (pot.Name?.Length > PotNameMaxLength)
                    return new InvalidInputError($"{potField}.Name", $"Name must not be longer than {PotNameMaxLength} characters");
            }
        }

        return Result.Ok();
    }

    private static Result ValidateKey(string field, string? key, int maxLength)
    {
        if (string.IsNullOrEmpty(key) || key.Length > maxLength)
            return new InvalidInputError(field, $"Key must be between 1 and {maxLength} characters long");

        if (!KeyRegex().IsMatch(key))
            return new InvalidInputError(field, "Key may only contain the characters a-z, A-Z, 0-9, '_' and '-'");

        return Result.Ok();
    }
}
