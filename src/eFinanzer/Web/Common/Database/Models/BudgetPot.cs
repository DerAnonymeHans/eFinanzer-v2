using System.ComponentModel.DataAnnotations;

namespace eFinanzer.Common.Database.Models;

public record BudgetPot
{
    public int Id { get; init; }

    public decimal Expenditure { get; init; }

    public required int BudgetGroupId { get; init; }
    public BudgetGroup? BudgetGroup { get; init; }
}
