using static eFinanzer.Features.ManageBudgets.Tasks.GetBudget.CappedBalanceCalculator;

namespace eFinanzer.Tests.Features.ManageBudgets;

public class CappedBalanceCalculatorTests
{
    [Fact]
    public void Calculate_NoCapping_ReturnsOwnBalances()
    {
        // Act
        var result = Calculate([new Pot("A", null, 100m, -150m), new Pot("B", null, 100m, -20m)]);

        // Assert
        Assert.Equal(new Dictionary<string, decimal> { ["A"] = -150m, ["B"] = -20m }, result);
    }

    [Fact]
    public void Calculate_CappedPotOverspent_MovesOverspendToCappingPot()
    {
        // Act
        var result = Calculate([new Pot("A", "B", 100m, -150m), new Pot("B", null, 200m, -80m)]);

        // Assert
        Assert.Equal(new Dictionary<string, decimal> { ["A"] = -100m, ["B"] = -130m }, result);
    }

    [Fact]
    public void Calculate_CappedPotWithinAmount_KeepsBalances()
    {
        // Act
        var result = Calculate([new Pot("A", "B", 100m, -60m), new Pot("B", null, 200m, -80m)]);

        // Assert
        Assert.Equal(new Dictionary<string, decimal> { ["A"] = -60m, ["B"] = -80m }, result);
    }

    [Fact]
    public void Calculate_UncappedCappingPotOverspent_KeepsOverspend()
    {
        // Act
        var result = Calculate([new Pot("A", "B", 100m, -150m), new Pot("B", null, 100m, -80m)]);

        // Assert
        Assert.Equal(new Dictionary<string, decimal> { ["A"] = -100m, ["B"] = -130m }, result);
    }

    [Fact]
    public void Calculate_Chain_PassesOverspendAlongChain()
    {
        // Act
        var result = Calculate(
        [
            new Pot("A", "B", 100m, -150m),
            // 40 own + 50 from A, 10 beyond its amount
            new Pot("B", "C", 80m, -40m),
            new Pot("C", null, 500m, -100m),
        ]);

        // Assert
        Assert.Equal(new Dictionary<string, decimal> { ["A"] = -100m, ["B"] = -80m, ["C"] = -110m }, result);
    }

    [Fact]
    public void Calculate_SeveralCappedPots_SumsOverspend()
    {
        // Act
        var result = Calculate(
        [
            new Pot("A", "C", 100m, -150m),
            new Pot("B", "C", 50m, -70m),
            // Underspent pots do not pass anything on
            new Pot("D", "C", 50m, -10m),
            new Pot("C", null, 500m, 0m),
        ]);

        // Assert
        Assert.Equal(new Dictionary<string, decimal> { ["A"] = -100m, ["B"] = -50m, ["D"] = -10m, ["C"] = -70m }, result);
    }

    [Fact]
    public void Calculate_RefundOnCappedPot_IsNotPassedOn()
    {
        // Act
        var result = Calculate([new Pot("A", "B", 100m, 30m), new Pot("B", null, 200m, -80m)]);

        // Assert
        Assert.Equal(new Dictionary<string, decimal> { ["A"] = 30m, ["B"] = -80m }, result);
    }
}
