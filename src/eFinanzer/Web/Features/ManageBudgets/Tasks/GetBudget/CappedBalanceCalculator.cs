namespace eFinanzer.Features.ManageBudgets.Tasks.GetBudget;

/// <summary>
/// Calculates the balances of expenditure pots with capping ("Deckelung"). A capped pot never shows more spending than
/// its amount, the overspend is added to its capping pot instead, which may again pass on its own overspend. A pot
/// without capping pot keeps all of its overspend, so the sum of all balances is the same with and without capping.
/// </summary>
public static class CappedBalanceCalculator
{
    /// <param name="Balance">Balance without capping, negative for spending as expenditure receipts are negative</param>
    /// <param name="CappedByKey">Has to reference a pot of the same calculation, capping must not be cyclic</param>
    public record Pot(string Key, string? CappedByKey, decimal Amount, decimal Balance);

    /// <returns>Balance with capping by pot key</returns>
    public static Dictionary<string, decimal> Calculate(IReadOnlyCollection<Pot> pots)
    {
        var cappedPotsByPotKey = pots
            .Where(x => x.CappedByKey is not null)
            .ToLookup(x => x.CappedByKey!);
        var totals = new Dictionary<string, decimal>();

        // Own balance plus the overspend passed on by the capped pots, both negative for spending
        decimal Total(Pot pot)
        {
            if (totals.TryGetValue(pot.Key, out var total))
                return total;

            total = pot.Balance + cappedPotsByPotKey[pot.Key].Sum(x => GetOverspendAmount(Total(x), x.Amount));
            totals[pot.Key] = total;
            return total;
        }

        return pots.ToDictionary(
            x => x.Key,
            x => x.CappedByKey is null ? Total(x) : Math.Max(Total(x), -x.Amount));
    }

    /// <returns>Spending beyond the amount as negative number, or 0</returns>
    private static decimal GetOverspendAmount(decimal total, decimal amount) => Math.Min(0m, total + amount);
}
