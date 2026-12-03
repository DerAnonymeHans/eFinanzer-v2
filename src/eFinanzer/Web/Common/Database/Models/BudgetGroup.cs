using System.ComponentModel.DataAnnotations;

namespace eFinanzer.Common.Database.Models;

public record BudgetGroup
{
    public int Id { get; init; }

    public required int BudgetId { get; init; }
    public Budget? Budget { get; init; }
}
