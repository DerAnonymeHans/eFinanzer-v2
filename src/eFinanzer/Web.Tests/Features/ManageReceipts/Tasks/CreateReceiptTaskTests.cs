using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Models;
using eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt.Models;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles;
using eFinanzer.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageReceipts.Tasks;

public class CreateReceiptTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private BudgetPots _budgetPots = null!;

    private readonly TemporaryDirectory _storage = new();

    private CreateReceiptTask MyTask
    {
        get
        {
            var context = Database.CreateContext();
            return new CreateReceiptTask(context, new ManageReceiptFilesTask(context, TestFiles.CreateFileStorageTask(_storage.Path),
                NullLogger<ManageReceiptFilesTask>.Instance),
                new FixedTimeProvider(), NullLogger<CreateReceiptTask>.Instance);
        }
    }

    private CreateReceiptCommand ValidCommand => new()
    {
        AccountingUnitKey = "fsr",
        FiscalYearKey = "2026",
        CreatorId = "alice",
        ReceiptAt = new DateOnly(2026, 7, 20),
        BookedAt = new DateOnly(2026, 7, 22),
        Purpose = " Sommerfest ",
        Comment = "Rechnung folgt",
        ApprovalComment = "Freigegeben durch Vorstand",
        PaymentType = PaymentType.Cash,
        Type = ReceiptType.Standard,
        Correspondent = new ReceiptCorrespondentDto { Name = "Getränke Müller", Iban = "DE89 3704 0044 0532 0130 00", Bank = " Sparkasse " },
        BudgetPotKey = _budgetPots.Fsr2026,
        Positions =
        [
            new CreateReceiptPosition { Description = "Sterni Kasten", Amount = -15m, DepositAmount = 4m, State = ReceiptPositionState.Booked },
            new CreateReceiptPosition { Description = "Pfandrückgabe", Comment = "2 Kästen", Amount = 8m, DepositAmount = -8m, State = ReceiptPositionState.Planned },
        ],
    };
    
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _budgetPots = await SeedFiscalYears(Context, TestContext.Current.CancellationToken);
        await SeedCurrentBudgets(Context, _budgetPots, TestContext.Current.CancellationToken);
    }

    public override async ValueTask DisposeAsync()
    {
        _storage.Dispose();
        await base.DisposeAsync();
    }

    [Fact]
    public async Task Create_ValidCommand_StoresReceiptWithPositions()
    {
        // Act
        var result = await MyTask.Create(ValidCommand, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Matches("^[A-Z][0-9][A-Z]$", result.Value.Number);

        var stored = await Context.Receipts.Include(x => x.Positions).SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(result.Value.Number, stored.Number);
        Assert.Equal("fsr", stored.AccountingUnitKey);
        Assert.Equal("2026", stored.FiscalYearKey);
        Assert.Equal("alice", stored.CreatorId);
        Assert.Equal(FixedTimeProvider.DefaultNow, stored.CreatedAt);
        Assert.Equal(FixedTimeProvider.DefaultNow, stored.UpdatedAt);
        Assert.Equal(new DateOnly(2026, 7, 20), stored.ReceiptAt);
        Assert.Equal(new DateOnly(2026, 7, 22), stored.BookedAt);
        // Trimmed like the position descriptions
        Assert.Equal("Sommerfest", stored.Purpose);
        Assert.Equal("Rechnung folgt", stored.Comment);
        Assert.Equal("Freigegeben durch Vorstand", stored.ApprovalComment);
        Assert.Equal(PaymentType.Cash, stored.PaymentType);
        Assert.Equal(ReceiptType.Standard, stored.Type);
        Assert.Equal(_budgetPots.Fsr2026, stored.BudgetPotKey);
        // The IBAN is stored without spaces
        Assert.Equal(new ReceiptCorrespondent { Name = "Getränke Müller", Iban = "DE89370400440532013000", Bank = "Sparkasse" }, stored.Correspondent);

        var positions = stored.Positions!.OrderBy(x => x.Id).ToList();
        Assert.Equal(2, positions.Count);
        Assert.Equal(("Sterni Kasten", -15m, 4m, ReceiptPositionState.Booked, (string?)null),
            (positions[0].Description, positions[0].Amount, positions[0].DepositAmount, positions[0].State, positions[0].Comment));
        Assert.Equal(("Pfandrückgabe", 8m, -8m, ReceiptPositionState.Planned, (string?)"2 Kästen"),
            (positions[1].Description, positions[1].Amount, positions[1].DepositAmount, positions[1].State, positions[1].Comment));
        Assert.All(positions, x => Assert.Equal(FixedTimeProvider.DefaultNow, x.CreatedAt));
    }

    [Fact]
    public async Task Create_WithoutCorrespondentAndPositions_StoresReceipt()
    {
        // Act
        var result = await MyTask.Create(ValidCommand with { Correspondent = null, Positions = [] }, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var stored = await Context.Receipts.Include(x => x.Positions).SingleAsync(TestContext.Current.CancellationToken);
        Assert.Null(stored.Correspondent);
        Assert.Empty(stored.Positions!);
    }

    [Fact]
    public async Task Create_SeveralReceipts_GeneratesDistinctNumbers()
    {
        // Act
        var numbers = new List<string>();
        for (var i = 0; i < 20; i++)
        {
            var result = await MyTask.Create(ValidCommand, CancellationToken.None);
            numbers.Add(result.Value!.Number);
        }

        // Assert
        Assert.Equal(20, numbers.Distinct().Count());
    }

    [Fact]
    public void GenerateNumber_ReturnsLetterDigitLetter()
    {
        Assert.All(Enumerable.Range(0, 1000).Select(_ => CreateReceiptTask.GenerateNumber()),
            x => Assert.Matches("^[A-Z][0-9][A-Z]$", x));
    }

    [Fact]
    public async Task Create_UnknownFiscalYear_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.Create(ValidCommand with { FiscalYearKey = "2030" }, CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(FiscalYear), "fsr/2030"), result.Error);
        Assert.False(await Context.Receipts.AnyAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Create_UnknownBudgetPot_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.Create(ValidCommand with { BudgetPotKey = "XXX" }, CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(BudgetPot), "fsr/2026/XXX"), result.Error);
    }

    [Fact]
    public async Task Create_BudgetPotOnlyInDraftBudget_ReturnsInvalidInput()
    {
        // Arrange
        Context.Add(BudgetPot("fsr", "2026", "NEU"));
        Context.Add(CurrentBudget("fsr", "2026", "NEU") with { Key = "DRAFT", ApprovedAt = null, SetApprovedBy = null });
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Create(ValidCommand with { BudgetPotKey = "NEU" }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("BudgetPotKey", error.Field);
        Assert.False(await Context.Receipts.AnyAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Create_BudgetPotOfOtherFiscalYear_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.Create(ValidCommand with { BudgetPotKey = _budgetPots.Fsr2027 }, CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(BudgetPot), $"fsr/2026/{_budgetPots.Fsr2027}"), result.Error);
    }

    [Fact]
    public async Task Create_BudgetPotOfOtherAccountingUnit_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.Create(ValidCommand with { BudgetPotKey = _budgetPots.Stura2026 }, CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(BudgetPot), $"fsr/2026/{_budgetPots.Stura2026}"), result.Error);
    }

    [Theory]
    [InlineData(ReceiptType.Carryover, CarryOverKey)]
    [InlineData(ReceiptType.BudgetInstallment, BudgetInstallmentsKey)]
    public async Task Create_TypeWithFixedBudgetPot_StoresReceiptOnFixedIncomePot(ReceiptType type, string expectedBudgetPotKey)
    {
        // Act
        var result = await MyTask.Create(ValidCommand with { Type = type, BudgetPotKey = null }, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var stored = await Context.Receipts.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(type, stored.Type);
        Assert.Equal(expectedBudgetPotKey, stored.BudgetPotKey);
    }

    [Theory]
    [InlineData(ReceiptType.Carryover)]
    [InlineData(ReceiptType.BudgetInstallment)]
    public async Task Create_TypeWithFixedBudgetPotWithoutCurrentBudget_ReturnsErrorAndStoresNothing(ReceiptType type)
    {
        // Arrange
        await Context.Budgets
            .Where(x => x.AccountingUnitKey == "fsr" && x.FiscalYearKey == "2026")
            .ExecuteUpdateAsync(x => x.SetProperty(b => b.ApprovedAt, (DateTimeOffset?)null), TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Create(ValidCommand with { Type = type, BudgetPotKey = null }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("BudgetPotKey", error.Field);
        Assert.False(await Context.Receipts.AnyAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(CarryOverKey)]
    [InlineData(BudgetInstallmentsKey)]
    public async Task Create_StandardWithFixedIncomePot_ReturnsInvalidInput(string budgetPotKey)
    {
        // Act
        var result = await MyTask.Create(ValidCommand with { BudgetPotKey = budgetPotKey }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("BudgetPotKey", error.Field);
        Assert.False(await Context.Receipts.AnyAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public async Task Create_StandardWithoutBudgetPot_ReturnsInvalidInput(string? budgetPotKey)
    {
        // Act
        var result = await MyTask.Create(ValidCommand with { BudgetPotKey = budgetPotKey }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("BudgetPotKey", error.Field);
        Assert.False(await Context.Receipts.AnyAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(ReceiptType.Carryover, "P26")]
    [InlineData(ReceiptType.BudgetInstallment, "P26")]
    // Not even the pot the server would choose
    [InlineData(ReceiptType.Carryover, CarryOverKey)]
    [InlineData(ReceiptType.BudgetInstallment, BudgetInstallmentsKey)]
    public async Task Create_TypeWithFixedBudgetPotButBudgetPotGiven_ReturnsInvalidInput(ReceiptType type, string budgetPotKey)
    {
        // Act
        var result = await MyTask.Create(ValidCommand with { Type = type, BudgetPotKey = budgetPotKey }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("BudgetPotKey", error.Field);
        Assert.False(await Context.Receipts.AnyAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(2025, 12, 31)]
    [InlineData(2027, 1, 1)]
    public async Task Create_ReceiptAtOutsideFiscalYear_ReturnsInvalidInput(int year, int month, int day)
    {
        // Act
        var result = await MyTask.Create(ValidCommand with { ReceiptAt = new DateOnly(year, month, day) }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("ReceiptAt", error.Field);
    }

    public static TheoryData<string, Func<CreateReceiptCommand, CreateReceiptCommand>> InvalidCommands => new()
    {
        { "Purpose", x => x with { Purpose = new string('a', 301) } },
        { "Purpose", x => x with { Purpose = " " } },
        { "Purpose", x => x with { Purpose = null! } },
        { "Comment", x => x with { Comment = new string('a', 201) } },
        { "ApprovalComment", x => x with { ApprovalComment = new string('a', 301) } },
        { "PaymentType", x => x with { PaymentType = (PaymentType)42 } },
        { "Type", x => x with { Type = (ReceiptType)42 } },
        { "Correspondent.Name", x => x with { Correspondent = new ReceiptCorrespondentDto { Name = " " } } },
        { "Correspondent.Iban", x => x with { Correspondent = new ReceiptCorrespondentDto { Name = "Müller", Iban = "DE89 3704 0044 0532 0130 01" } } },
        { "Correspondent.Bank", x => x with { Correspondent = new ReceiptCorrespondentDto { Name = "Müller", Bank = new string('a', 101) } } },
        { "Positions", x => x with { Positions = null! } },
        { "Positions[1].Description", x => x with { Positions = [x.Positions[0], x.Positions[1] with { Description = "" }] } },
        { "Positions[0].Amount", x => x with { Positions = [x.Positions[0] with { Amount = 1.005m }] } },
        { "Positions[0].DepositAmount", x => x with { Positions = [x.Positions[0] with { DepositAmount = 0.001m }] } },
        { "Positions[0].State", x => x with { Positions = [x.Positions[0] with { State = (ReceiptPositionState)42 }] } },
    };

    [Theory]
    [MemberData(nameof(InvalidCommands))]
    public async Task Create_InvalidInput_ReturnsInvalidInput(string field, Func<CreateReceiptCommand, CreateReceiptCommand> modify)
    {
        // Act
        var result = await MyTask.Create(modify(ValidCommand), CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal(field, error.Field);
        Assert.False(await Context.Receipts.AnyAsync(TestContext.Current.CancellationToken));
    }
}
