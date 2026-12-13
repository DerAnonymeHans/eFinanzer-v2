using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Common.Database.Models;

[Index(nameof(Key), nameof(BudgetId), IsUnique = true)]
public record BudgetGroup
{
    public const string DefaultGroupKey = "G0000";
    
    public int Id { get; init; }
    
    [MaxLength(5)]
    public required string Key { get; init; }
    
    [Length(0, 150)]
    public string? Name { get; init; }
    
    public string? Description { get; init; }

    public required int BudgetId { get; init; }
    public Budget? Budget { get; init; }

    public List<BudgetPotVersion>? PotVersions { get; init; }
}
