using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Models;
using eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt.Models;
using eFinanzer.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageReceipts.Tasks;

public class CreateReceiptTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private BudgetPots _budgetPots = null!;

    private CreateReceiptTask MyTask => new(
        Database.CreateContext(),
        new FixedTimeProvider(),
        NullLogger<CreateReceiptTask>.Instance);

    private CreateReceiptCommand ValidCommand => new()
    {
        AccountingUnitKey = "fsr",
        FiscalYearKey = "2026",
        CreatorId = "alice",
        ReceiptAt = new DateOnly(2026, 7, 20),
        Description = "Sommerfest",
        PaymentType = PaymentType.Cash,
        Type = ReceiptType.BudgetInstallment,
        Receiver = new ReceiptReceiverDto { Name = "Getränke Müller", Iban = "DE89 3704 0044 0532 0130 00" },
        BudgetPotId = _budgetPots.Fsr2026,
        Positions =
        [
            new CreateReceiptPosition { Description = "Sterni Kasten", Amount = -15m, DepositAmount = 4m, State = ReceiptPositionState.Completed },
            new CreateReceiptPosition { Description = "Pfandrückgabe", Comment = "2 Kästen", Amount = 8m, DepositAmount = -8m, State = ReceiptPositionState.Planned },
        ],
    };

    /// <summary>
    /// Every possible number, from <c>A0A</c> to <c>Z9Z</c>
    /// </summary>
    private static readonly string[] AllNumbers =
    (
        from first in Letters()
        from digit in Enumerable.Range(0, 10)
        from last in Letters()
        select $"{first}{digit}{last}"
    ).ToArray();

    private static IEnumerable<char> Letters() => Enumerable.Range('A', 26).Select(x => (char)x);

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _budgetPots = await SeedFiscalYears(Context, TestContext.Current.CancellationToken);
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
        Assert.Equal("Sommerfest", stored.Description);
        Assert.Equal(PaymentType.Cash, stored.PaymentType);
        Assert.Equal(ReceiptType.BudgetInstallment, stored.Type);
        Assert.Equal(_budgetPots.Fsr2026, stored.BudgetPotId);
        // The IBAN is stored without spaces
        Assert.Equal(new ReceiptReceiver { Name = "Getränke Müller", Iban = "DE89370400440532013000" }, stored.Receiver);

        var positions = stored.Positions!.OrderBy(x => x.Id).ToList();
        Assert.Equal(2, positions.Count);
        Assert.Equal(("Sterni Kasten", -15m, 4m, ReceiptPositionState.Completed, (string?)null),
            (positions[0].Description, positions[0].Amount, positions[0].DepositAmount, positions[0].State, positions[0].Comment));
        Assert.Equal(("Pfandrückgabe", 8m, -8m, ReceiptPositionState.Planned, (string?)"2 Kästen"),
            (positions[1].Description, positions[1].Amount, positions[1].DepositAmount, positions[1].State, positions[1].Comment));
        Assert.All(positions, x => Assert.Equal(FixedTimeProvider.DefaultNow, x.CreatedAt));
    }

    [Fact]
    public async Task Create_WithoutReceiverAndPositions_StoresReceipt()
    {
        // Act
        var result = await MyTask.Create(ValidCommand with { Receiver = null, Positions = [] }, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var stored = await Context.Receipts.Include(x => x.Positions).SingleAsync(TestContext.Current.CancellationToken);
        Assert.Null(stored.Receiver);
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
    public async Task Create_AllNumbersUsed_ReturnsExhausted()
    {
        // Arrange
        Context.Receipts.AddRange(AllNumbers.Select(x => Receipt(x, _budgetPots.Fsr2026)));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Create(ValidCommand, CancellationToken.None);

        // Assert
        Assert.Equal(new ReceiptNumbersExhaustedError("fsr", "2026"), result.Error);
    }

    [Fact]
    public async Task Create_NumbersUsedInOtherFiscalYear_StoresReceipt()
    {
        // Arrange
        Context.Receipts.AddRange(AllNumbers.Select(x => Receipt(x, _budgetPots.Fsr2027, fiscalYearKey: "2027")));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Create(ValidCommand, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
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
        var result = await MyTask.Create(ValidCommand with { BudgetPotId = -1 }, CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(BudgetPot), "-1"), result.Error);
    }

    [Fact]
    public async Task Create_BudgetPotOfOtherFiscalYear_ReturnsInvalidInput()
    {
        // Act
        var result = await MyTask.Create(ValidCommand with { BudgetPotId = _budgetPots.Fsr2027 }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("BudgetPotId", error.Field);
    }

    [Fact]
    public async Task Create_BudgetPotOfOtherAccountingUnit_ReturnsInvalidInput()
    {
        // Act
        var result = await MyTask.Create(ValidCommand with { BudgetPotId = _budgetPots.Stura2026 }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("BudgetPotId", error.Field);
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
        { "Description", x => x with { Description = new string('a', 501) } },
        { "PaymentType", x => x with { PaymentType = (PaymentType)42 } },
        { "Type", x => x with { Type = (ReceiptType)42 } },
        { "Receiver.Name", x => x with { Receiver = new ReceiptReceiverDto { Name = " " } } },
        { "Receiver.Iban", x => x with { Receiver = new ReceiptReceiverDto { Name = "Müller", Iban = "DE89 3704 0044 0532 0130 01" } } },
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
