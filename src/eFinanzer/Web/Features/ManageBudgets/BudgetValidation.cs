using System.Text.RegularExpressions;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Models;

namespace eFinanzer.Features.ManageBudgets;

/// <summary>
/// Input constraints of a budget, shared by the create and update tasks. Budgets may be incomplete until they are
/// approved, so apart from the amounts only what the database needs is checked here.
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

    public static Result ValidateGroups(BudgetGroupInput[]? groups)
    {
        if (groups is null)
            return new InvalidInputError("Groups", "Groups must be given, an empty list is allowed");

        var groupKeys = new HashSet<string>();
        // A pot can only be in one group of a budget, otherwise its data in the budget would be ambiguous
        var potKeys = new HashSet<string>();
        string? defaultPotKey = null;
        for (var i = 0; i < groups.Length; i++)
        {
            var group = groups[i];
            var groupField = $"Groups[{i}]";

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

                if (pot.IsDefault)
                {
                    if (defaultPotKey is not null)
                        return new InvalidInputError($"{potField}.IsDefault",
                            $"Only one pot of a budget may be the default, pot '{defaultPotKey}' already is");
                    defaultPotKey = pot.Key;
                }
            }
        }

        return Result.Ok();
    }

    /// <summary>
    /// The expenditures of all pots have to add up to the expected amount of the budget
    /// </summary>
    public static Result ValidateExpectedAmount(decimal expectedAmount, BudgetGroupInput[]? groups)
    {
        // Missing groups or pots are reported by ValidateGroups
        var potSum = groups?.SelectMany(x => x.Pots ?? []).Sum(x => x.Expenditure) ?? 0m;
        if (potSum != expectedAmount)
            return new InvalidInputError("ExpectedAmount",
                $"Expected amount {expectedAmount} does not match the sum of the pot expenditures {potSum}");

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
