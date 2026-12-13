using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageBudgets.Models;
using eFinanzer.Features.ManageBudgets.Tasks.ApproveBudget;
using eFinanzer.Features.ManageBudgets.Tasks.ApproveBudget.Errors;
using eFinanzer.Features.ManageBudgets.Tasks.ApproveBudget.Models;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget.Models;
using eFinanzer.Features.ManageBudgets.Tasks.UpdateBudget.Errors;
using eFinanzer.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static eFinanzer.Tests.Features.ManageBudgets.BudgetTestData;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageBudgets.Tasks;

public class ApproveBudgetTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    // FixedTimeProvider.DefaultNow is 2026-10-19
    private static readonly DateOnly Today = new(2026, 10, 19);

    private ApproveBudgetTask MyTask => new(Database.CreateContext(), new FixedTimeProvider(),
        NullLogger<ApproveBudgetTask>.Instance);

    private static ApproveBudgetCommand ValidCommand => new()
    {
        AccountingUnitKey = "fsr",
        FiscalYearKey = "2026",
        Key = "HH26",
        ApproverId = "bob",
        ApprovalComment = "Beschlossen in der Sitzung vom 18.10.",
    };

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await SeedFiscalYears(Context, TestContext.Current.CancellationToken);

        var created = await new CreateBudgetTask(Database.CreateContext(), new FixedTimeProvider(),
            NullLogger<CreateBudgetTask>.Instance).Create(new CreateBudgetCommand
        {
            AccountingUnitKey = "fsr",
            FiscalYearKey = "2026",
            Key = "HH26",
            CreatorId = "alice",
            Title = "Haushalt 2026",
            ValidFrom = new DateOnly(2026, 11, 1),
            IncomeGroups = [FixedIncomeGroup(carryOver: 200m, budgetInstallments: 500m)],
            ExpenditureGroups =
            [
                new BudgetGroupInput
                {
                    Key = "G1",
                    Pots =
                    [
                        new BudgetPotInput { Key = "SOMM", Name = "Sommerfest", Amount = 500m },
                        new BudgetPotInput { Key = "P26", Name = "Büro", Amount = 200m },
                    ],
                },
            ],
        }, TestContext.Current.CancellationToken);
        Assert.True(created.IsSuccess);
    }

    private async Task UpdateBudget(Func<Budget, Budget> update)
    {
        var budget = await Context.Budgets.AsTracking()
            .SingleAsync(x => x.Key == "HH26", TestContext.Current.CancellationToken);
        Context.Entry(budget).CurrentValues.SetValues(update(budget));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task SetPotAmount(string potKey, decimal amount) => await Context.BudgetPotVersions
        .Where(x => x.BudgetPotKey == potKey)
        .ExecuteUpdateAsync(x => x.SetProperty(p => p.Amount, amount), TestContext.Current.CancellationToken);

    private async Task<Budget> LoadBudget() => await Context.Budgets
        .SingleAsync(x => x.Key == "HH26", TestContext.Current.CancellationToken);

    [Fact]
    public async Task Validate_ValidBudget_HasNoProblems()
    {
        // Act
        var result = await MyTask.Validate("fsr", "2026", "HH26", CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.True(result.Value.IsValid);
        Assert.Empty(result.Value.Problems);
    }

    [Fact]
    public async Task Validate_ValidFromToday_IsValid()
    {
        // Arrange
        await UpdateBudget(x => x with { ValidFrom = Today });

        // Act
        var result = await MyTask.Validate("fsr", "2026", "HH26", CancellationToken.None);

        // Assert
        Assert.True(result.Value.IsValid);
    }

    [Fact]
    public async Task Validate_ValidFromInPast_ReportsProblem()
    {
        // Arrange
        await UpdateBudget(x => x with { ValidFrom = Today.AddDays(-1) });

        // Act
        var result = await MyTask.Validate("fsr", "2026", "HH26", CancellationToken.None);

        // Assert
        var problem = Assert.Single(result.Value.Problems);
        Assert.Equal(BudgetProblemType.ValidFromInPast, problem.Type);
    }

    [Fact]
    public async Task Validate_ValidFromMissing_ReportsProblem()
    {
        // Arrange
        await UpdateBudget(x => x with { ValidFrom = null });

        // Act
        var result = await MyTask.Validate("fsr", "2026", "HH26", CancellationToken.None);

        // Assert
        var problem = Assert.Single(result.Value.Problems);
        Assert.Equal(BudgetProblemType.ValidFromMissing, problem.Type);
    }

    [Fact]
    public async Task Validate_PotWithReceiptsMissing_ReportsOnlyMissingPotsOfFiscalYear()
    {
        // Arrange
        Context.Receipts.AddRange(
            // Pot PA1A is not part of the budget
            ReceiptWithBudgetPot("fsr", "2026", "A1A"),
            Receipt("A1B", "PA1A"),
            // Pot P26 is part of the budget
            Receipt("A1C", "P26"),
            // Other fiscal year and accounting unit
            ReceiptWithBudgetPot("fsr", "2027", "A1D"),
            ReceiptWithBudgetPot("stura", "2026", "A1E"));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Validate("fsr", "2026", "HH26", CancellationToken.None);

        // Assert
        var problem = Assert.Single(result.Value.Problems);
        Assert.Equal(BudgetProblemType.PotsWithReceiptsMissing, problem.Type);
        Assert.Equal(["PA1A"], problem.PotKeys);
    }

    [Fact]
    public async Task Validate_ReceiptsOnFixedIncomePots_HasNoProblems()
    {
        // Arrange
        Context.Receipts.AddRange(
            Receipt("A1A", CarryOverKey) with { Type = ReceiptType.Carryover },
            Receipt("A1B", BudgetInstallmentsKey) with { Type = ReceiptType.BudgetInstallment });
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Validate("fsr", "2026", "HH26", CancellationToken.None);

        // Assert
        Assert.Empty(result.Value.Problems);
    }

    [Fact]
    public async Task Validate_PotWithoutName_ReportsProblem()
    {
        // Arrange
        await Context.BudgetPotVersions
            .Where(x => x.BudgetPotKey == "SOMM")
            .ExecuteUpdateAsync(x => x.SetProperty(p => p.Name, " "), TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Validate("fsr", "2026", "HH26", CancellationToken.None);

        // Assert
        var problem = Assert.Single(result.Value.Problems);
        Assert.Equal(BudgetProblemType.PotsWithoutName, problem.Type);
        Assert.Equal(["SOMM"], problem.PotKeys);
    }

    [Theory]
    [InlineData("SOMM")]
    [InlineData(BudgetInstallmentsKey)]
    public async Task Validate_IncomeNotMatchingExpenditure_ReportsProblem(string potKey)
    {
        // Arrange
        await SetPotAmount(potKey, 600m);

        // Act
        var result = await MyTask.Validate("fsr", "2026", "HH26", CancellationToken.None);

        // Assert
        var problem = Assert.Single(result.Value.Problems);
        Assert.Equal(BudgetProblemType.IncomeExpenditureMismatch, problem.Type);
    }

    [Fact]
    public async Task Validate_IncomeAndExpenditureChangedByTheSameAmount_HasNoProblems()
    {
        // Arrange
        await SetPotAmount("SOMM", 600m);
        await SetPotAmount(CarryOverKey, 300m);

        // Act
        var result = await MyTask.Validate("fsr", "2026", "HH26", CancellationToken.None);

        // Assert
        Assert.True(result.Value.IsValid);
    }

    [Fact]
    public async Task Validate_SeveralProblems_ReportsAll()
    {
        // Arrange
        await UpdateBudget(x => x with { ValidFrom = null });
        await SetPotAmount("SOMM", 600m);

        // Act
        var result = await MyTask.Validate("fsr", "2026", "HH26", CancellationToken.None);

        // Assert
        Assert.Equal([BudgetProblemType.ValidFromMissing, BudgetProblemType.IncomeExpenditureMismatch],
            result.Value.Problems.Select(x => x.Type));
    }

    [Fact]
    public async Task Validate_UnknownBudget_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.Validate("fsr", "2026", "NOPE", CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(Budget), "fsr/2026/NOPE"), result.Error);
    }

    [Fact]
    public async Task Approve_ValidBudget_StoresApproval()
    {
        // Act
        var result = await MyTask.Approve(ValidCommand, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var budget = await LoadBudget();
        Assert.Equal("bob", budget.SetApprovedBy);
        Assert.Equal(FixedTimeProvider.DefaultNow, budget.ApprovedAt);
        Assert.Equal("Beschlossen in der Sitzung vom 18.10.", budget.ApprovalComment);
    }

    [Fact]
    public async Task Approve_InvalidBudget_ReturnsProblemsAndKeepsBudgetUnapproved()
    {
        // Arrange
        await SetPotAmount("SOMM", 600m);

        // Act
        var result = await MyTask.Approve(ValidCommand, CancellationToken.None);

        // Assert
        var error = Assert.IsType<BudgetNotApprovableError>(result.Error);
        Assert.Equal(BudgetProblemType.IncomeExpenditureMismatch, Assert.Single(error.Problems).Type);
        var budget = await LoadBudget();
        Assert.Null(budget.ApprovedAt);
        Assert.Null(budget.SetApprovedBy);
    }

    [Fact]
    public async Task Approve_AlreadyApproved_ReturnsConflict()
    {
        // Arrange
        Assert.True((await MyTask.Approve(ValidCommand, CancellationToken.None)).IsSuccess);

        // Act
        var result = await MyTask.Approve(ValidCommand with { ApproverId = "carol" }, CancellationToken.None);

        // Assert
        Assert.Equal(new BudgetAlreadyApprovedError("HH26", "fsr", "2026"), result.Error);
        Assert.Equal("bob", (await LoadBudget()).SetApprovedBy);
    }

    [Fact]
    public async Task Approve_UnknownBudget_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.Approve(ValidCommand with { FiscalYearKey = "2027" }, CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(Budget), "fsr/2027/HH26"), result.Error);
    }

    [Fact]
    public async Task Unapprove_ApprovedBudget_RemovesApproval()
    {
        // Arrange
        Assert.True((await MyTask.Approve(ValidCommand, CancellationToken.None)).IsSuccess);

        // Act
        var result = await MyTask.Unapprove("fsr", "2026", "HH26", CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var budget = await LoadBudget();
        Assert.Null(budget.ApprovedAt);
        Assert.Null(budget.SetApprovedBy);
        Assert.Null(budget.ApprovalComment);
    }

    [Fact]
    public async Task Unapprove_UnapprovedBudget_ReturnsConflict()
    {
        // Act
        var result = await MyTask.Unapprove("fsr", "2026", "HH26", CancellationToken.None);

        // Assert
        Assert.Equal(new BudgetNotApprovedError("HH26", "fsr", "2026"), result.Error);
    }

    [Fact]
    public async Task Unapprove_UnknownBudget_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.Unapprove("fsr", "2026", "NOPE", CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(Budget), "fsr/2026/NOPE"), result.Error);
    }
}
