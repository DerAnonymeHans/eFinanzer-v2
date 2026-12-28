using eFinanzer.Common.Database.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Common.Database;

public class EFinanzerDbContext(DbContextOptions<EFinanzerDbContext> options) : DbContext(options)
{
    public DbSet<AccountingUnit> AccountingUnits => Set<AccountingUnit>();
    public DbSet<FiscalYear> FiscalYears => Set<FiscalYear>();

    public DbSet<Budget> Budgets => Set<Budget>();

    public DbSet<BudgetGroup> BudgetGroups => Set<BudgetGroup>();

    public DbSet<BudgetPot> BudgetPots => Set<BudgetPot>();

    public DbSet<BudgetPotVersion> BudgetPotVersions => Set<BudgetPotVersion>();

    public DbSet<Receipt> Receipts => Set<Receipt>();

    public DbSet<ReceiptPosition> ReceiptPositions => Set<ReceiptPosition>();

    public DbSet<ReceiptFile> ReceiptFiles => Set<ReceiptFile>();

    public DbSet<ReceiptPositionFile> ReceiptPositionFiles => Set<ReceiptPositionFile>();

    public DbSet<ReceiptSignature> ReceiptSignatures => Set<ReceiptSignature>();

    public DbSet<RoleChangeRequest> RoleChangeRequests => Set<RoleChangeRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<AccountingUnit>(entity =>
        {
            entity.HasKey(a => a.Key);

            entity
                .HasMany(a => a.FiscalYears)
                .WithOne(f => f.AccountingUnit)
                .HasForeignKey(f => f.AccountingUnitKey)
                .OnDelete(DeleteBehavior.Restrict);

            entity
                .HasMany(a => a.Receipts)
                .WithOne(r => r.AccountingUnit)
                .HasForeignKey(r => r.AccountingUnitKey)
                .OnDelete(DeleteBehavior.Restrict);

            entity
                .HasMany(x => x.Budgets)
                .WithOne(x => x.AccountingUnit)
                .HasForeignKey(x => x.AccountingUnitKey)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<FiscalYear>(entity =>
        {
            entity.HasKey(f => new { f.AccountingUnitKey, f.Key });

            entity
                .HasMany(f => f.Budgets)
                .WithOne(b => b.FiscalYear)
                .HasForeignKey(b => new { b.AccountingUnitKey, b.FiscalYearKey })
                .OnDelete(DeleteBehavior.Restrict);

            entity
                .HasMany(f => f.Receipts)
                .WithOne(r => r.FiscalYear)
                .HasForeignKey(r => new { r.AccountingUnitKey, r.FiscalYearKey })
                .OnDelete(DeleteBehavior.Restrict);

            entity
                .HasMany<BudgetPot>()
                .WithOne(p => p.FiscalYear)
                .HasForeignKey(p => new { p.AccountingUnitKey, p.FiscalYearKey })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Budget>(entity =>
        {
            entity
                .HasMany(b => b.Groups)
                .WithOne(g => g.Budget)
                .HasForeignKey(g => g.BudgetId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BudgetGroup>(entity =>
        {
            entity
                .HasMany(g => g.PotVersions)
                .WithOne(v => v.BudgetGroup)
                .HasForeignKey(v => v.BudgetGroupId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BudgetPot>(entity =>
        {
            entity.HasKey(p => new { p.AccountingUnitKey, p.FiscalYearKey, p.Key });

            entity
                .HasOne(p => p.AccountingUnit)
                .WithMany()
                .HasForeignKey(p => p.AccountingUnitKey)
                .OnDelete(DeleteBehavior.Restrict);

            entity
                .HasMany(p => p.Versions)
                .WithOne(v => v.BudgetPot)
                .HasForeignKey(v => new { v.AccountingUnitKey, v.FiscalYearKey, Key = v.BudgetPotKey })
                .OnDelete(DeleteBehavior.Restrict);

            entity
                .HasMany(p => p.Receipts)
                .WithOne(r => r.BudgetPot)
                .HasForeignKey(r => new { r.AccountingUnitKey, r.FiscalYearKey, r.BudgetPotKey })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BudgetPotVersion>(entity =>
        {
            entity
                .HasOne(v => v.AccountingUnit)
                .WithMany()
                .HasForeignKey(v => v.AccountingUnitKey)
                .OnDelete(DeleteBehavior.Restrict);

            entity
                .HasOne(v => v.FiscalYear)
                .WithMany()
                .HasForeignKey(v => new { v.AccountingUnitKey, v.FiscalYearKey })
                .OnDelete(DeleteBehavior.Restrict);

            // Only checks that the pot exists in the fiscal year, that it is part of the same budget is validated when
            // storing the budget. Not checked by Postgres while CappedByBudgetPotKey is null. Restrict, as the key
            // columns are shared with the other foreign keys and must not be set to null.
            entity
                .HasOne(v => v.CappedByBudgetPot)
                .WithMany()
                .HasForeignKey(v => new { v.AccountingUnitKey, v.FiscalYearKey, v.CappedByBudgetPotKey })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RoleChangeRequest>(entity =>
        {
            entity.ComplexCollection(r => r.RoleChanges, roleChanges => roleChanges.ToJson());

            entity.HasIndex(r => r.RequestedBy);
        });

        modelBuilder.Entity<Receipt>(entity =>
        {
            entity.ComplexProperty(r => r.Correspondent, correspondent => correspondent.ToJson());
        });

        modelBuilder.Entity<ReceiptSignature>(entity =>
        {
            const string isActive = $"\"{nameof(ReceiptSignature.RevokedAt)}\" IS NULL";

            entity
                .HasOne(s => s.Receipt)
                .WithMany()
                .HasForeignKey(s => s.ReceiptId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(s => new { s.ReceiptId, s.DocumentType, s.SignatureType }).IsUnique().HasFilter(isActive);

            // Every signature of a document needs another user
            entity.HasIndex(s => new { s.ReceiptId, s.DocumentType, s.UserId }).IsUnique().HasFilter(isActive);
        });
    }
}
