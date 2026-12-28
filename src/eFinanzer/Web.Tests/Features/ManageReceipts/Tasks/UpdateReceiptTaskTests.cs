using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Models;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;
using eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt.Models;
using eFinanzer.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageReceipts.Tasks;

public class UpdateReceiptTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private static readonly DateTimeOffset Created = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

    private BudgetPots _budgetPots = null!;
    private Receipt _receipt = null!;

    private readonly TemporaryDirectory _storage = new();

    private UpdateReceiptTask MyTask
    {
        get
        {
            var context = Database.CreateContext();
            var time = new FixedTimeProvider();
            var filesTask = new ManageReceiptFilesTask(context, TestFiles.CreateFileStorageTask(_storage.Path),
                NullLogger<ManageReceiptFilesTask>.Instance);
            var signaturesTask = new ManageReceiptSignaturesTask(context, filesTask, TestReceiptSigner.Create(), time,
                NullLogger<ManageReceiptSignaturesTask>.Instance);
            return new UpdateReceiptTask(context, filesTask, signaturesTask, time, NullLogger<UpdateReceiptTask>.Instance);
        }
    }

    private UpdateReceiptCommand ValidCommand => new()
    {
        AccountingUnitKey = "fsr",
        FiscalYearKey = "2026",
        Number = "A1B",
        UserId = "carol",
        UpdatedAt = Created,
        ReceiptAt = new DateOnly(2026, 8, 1),
        BookedAt = new DateOnly(2026, 8, 3),
        Purpose = "Neue Beschreibung",
        Comment = "Neuer Kommentar",
        ApprovalComment = "Freigegeben",
        PaymentType = PaymentType.Cash,
        Type = ReceiptType.Standard,
        Correspondent = new ReceiptCorrespondentDto { Name = "Müller", Addressline1 = "Straße 1" },
        BudgetPotKey = _budgetPots.Fsr2026,
        Files = [],
        Positions = _receipt.Positions!
            .Select(x => new UpdateReceiptPosition
            {
                Id = x.Id,
                Description = x.Description,
                Amount = x.Amount,
                DepositAmount = x.DepositAmount,
                State = x.State,
                Files = [],
            })
            .ToArray(),
    };

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _budgetPots = await SeedFiscalYears(Context, TestContext.Current.CancellationToken);
        await SeedCurrentBudgets(Context, _budgetPots, TestContext.Current.CancellationToken);
        _receipt = Receipt("A1B", _budgetPots.Fsr2026, positions: [Position("Bier"), Position("Brot")]);
        Context.Receipts.Add(_receipt);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<Receipt> LoadReceipt(string number = "A1B")
        => await Context.Receipts.Include(x => x.Positions).SingleAsync(x => x.Number == number, TestContext.Current.CancellationToken);

    public override async ValueTask DisposeAsync()
    {
        _storage.Dispose();
        await base.DisposeAsync();
    }

    [Fact]
    public async Task Update_WithoutBookedAt_RemovesBookingDate()
    {
        // Arrange
        Assert.True((await MyTask.Update(ValidCommand, CancellationToken.None)).IsSuccess);

        // Act
        var result = await MyTask.Update(ValidCommand with { BookedAt = null, UpdatedAt = FixedTimeProvider.DefaultNow }, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Null((await LoadReceipt()).BookedAt);
    }

    [Fact]
    public async Task Update_ValidCommand_UpdatesFieldsAndKeepsCreation()
    {
        // Act
        var result = await MyTask.Update(ValidCommand, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var stored = await LoadReceipt();
        Assert.Equal(new DateOnly(2026, 8, 1), stored.ReceiptAt);
        Assert.Equal(new DateOnly(2026, 8, 3), stored.BookedAt);
        Assert.Equal("Neue Beschreibung", stored.Purpose);
        Assert.Equal("Neuer Kommentar", stored.Comment);
        Assert.Equal("Freigegeben", stored.ApprovalComment);
        Assert.Equal(PaymentType.Cash, stored.PaymentType);
        Assert.Equal(ReceiptType.Standard, stored.Type);
        Assert.Equal(new ReceiptCorrespondent { Name = "Müller", Addressline1 = "Straße 1" }, stored.Correspondent);
        Assert.Equal(FixedTimeProvider.DefaultNow, stored.UpdatedAt);
        Assert.Equal(Created, stored.CreatedAt);
        Assert.Equal("alice", stored.CreatorId);
    }

    [Fact]
    public async Task Update_Positions_UpdatesAddsAndDeletes()
    {
        // Arrange
        var bier = _receipt.Positions!.Single(x => x.Description == "Bier");
        var command = ValidCommand with
        {
            Positions =
            [
                new UpdateReceiptPosition { Id = bier.Id, Description = "Bier", Amount = -20m, State = ReceiptPositionState.Payable, Files = [] },
                new UpdateReceiptPosition { Description = "Chips", Amount = -3.5m, State = ReceiptPositionState.Planned, Files = [] },
            ],
        };

        // Act
        var result = await MyTask.Update(command, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var positions = (await LoadReceipt()).Positions!.OrderBy(x => x.Id).ToList();
        Assert.Equal(["Bier", "Chips"], positions.Select(x => x.Description));
        Assert.Equal(bier.Id, positions[0].Id);
        Assert.Equal(-20m, positions[0].Amount);
        Assert.Equal(ReceiptPositionState.Payable, positions[0].State);
        Assert.Equal(Created, positions[0].CreatedAt);
        Assert.Equal(FixedTimeProvider.DefaultNow, positions[0].UpdatedAt);
        Assert.Equal(-3.5m, positions[1].Amount);
        Assert.Equal(FixedTimeProvider.DefaultNow, positions[1].CreatedAt);
    }

    [Fact]
    public async Task Update_UnchangedPosition_KeepsItsTimestamp()
    {
        // Act
        var result = await MyTask.Update(ValidCommand, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.All((await LoadReceipt()).Positions!, x => Assert.Equal(Created, x.UpdatedAt));
    }

    [Fact]
    public async Task Update_LowerCaseNumber_UpdatesReceipt()
    {
        // Act
        var result = await MyTask.Update(ValidCommand with { Number = "a1b" }, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal("Neue Beschreibung", (await LoadReceipt()).Purpose);
    }

    [Fact]
    public async Task Update_UnknownReceipt_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.Update(ValidCommand with { Number = "Z9Z" }, CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(Receipt), "fsr/2026/Z9Z"), result.Error);
    }

    [Fact]
    public async Task Update_SameNumberInOtherFiscalYear_OnlyUpdatesGivenReceipt()
    {
        // Arrange
        Context.Receipts.Add(Receipt("A1B", _budgetPots.Fsr2027, fiscalYearKey: "2027"));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Update(ValidCommand, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var other = await Context.Receipts.SingleAsync(x => x.FiscalYearKey == "2027", TestContext.Current.CancellationToken);
        Assert.Equal("Einkauf", other.Purpose);
    }

    [Fact]
    public async Task Update_PositionOfOtherReceipt_ReturnsNotFoundAndKeepsReceipt()
    {
        // Arrange
        var other = Receipt("C2D", _budgetPots.Fsr2026, positions: [Position("Fremd")]);
        Context.Receipts.Add(other);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var otherPositionId = other.Positions!.Single().Id;
        var command = ValidCommand with
        {
            Positions = [new UpdateReceiptPosition { Id = otherPositionId, Description = "Fremd", Amount = 1m, State = ReceiptPositionState.Planned, Files = [] }],
        };

        // Act
        var result = await MyTask.Update(command, CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(ReceiptPosition), otherPositionId.ToString()), result.Error);
        Assert.Equal(2, (await LoadReceipt()).Positions!.Count);
        Assert.Single((await LoadReceipt("C2D")).Positions!);
    }

    [Fact]
    public async Task Update_DuplicatePositionIds_ReturnsInvalidInput()
    {
        // Arrange
        var command = ValidCommand with { Positions = [ValidCommand.Positions[0], ValidCommand.Positions[0]] };

        // Act
        var result = await MyTask.Update(command, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("Positions", error.Field);
    }

    [Fact]
    public async Task Update_BudgetPotOfOtherFiscalYear_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.Update(ValidCommand with { BudgetPotKey = _budgetPots.Fsr2027 }, CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(BudgetPot), $"fsr/2026/{_budgetPots.Fsr2027}"), result.Error);
    }

    [Fact]
    public async Task Update_ToBudgetPotOutsideCurrentBudget_ReturnsInvalidInputAndKeepsBudgetPot()
    {
        // Arrange
        Context.Add(BudgetPot("fsr", "2026", "ALT"));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Update(ValidCommand with { BudgetPotKey = "ALT" }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("BudgetPotKey", error.Field);
        Assert.Equal(_budgetPots.Fsr2026, (await LoadReceipt()).BudgetPotKey);
    }

    [Fact]
    public async Task Update_KeepingBudgetPotOutsideCurrentBudget_UpdatesReceipt()
    {
        // Arrange
        Context.Add(BudgetPot("fsr", "2026", "ALT"));
        Context.Receipts.Add(Receipt("C2D", "ALT"));
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.Update(ValidCommand with { Number = "C2D", BudgetPotKey = "ALT", Positions = [] },
            CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var stored = await LoadReceipt("C2D");
        Assert.Equal("ALT", stored.BudgetPotKey);
        Assert.Equal("Neue Beschreibung", stored.Purpose);
    }

    [Theory]
    [InlineData(ReceiptType.Carryover, CarryOverKey)]
    [InlineData(ReceiptType.BudgetInstallment, BudgetInstallmentsKey)]
    public async Task Update_ToTypeWithFixedBudgetPot_MovesReceiptToFixedIncomePot(ReceiptType type, string expectedBudgetPotKey)
    {
        // Act
        var result = await MyTask.Update(ValidCommand with { Type = type, BudgetPotKey = null }, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        var stored = await LoadReceipt();
        Assert.Equal(type, stored.Type);
        Assert.Equal(expectedBudgetPotKey, stored.BudgetPotKey);
    }

    [Theory]
    [InlineData(CarryOverKey)]
    [InlineData(BudgetInstallmentsKey)]
    public async Task Update_StandardWithFixedIncomePot_ReturnsInvalidInputAndKeepsBudgetPot(string budgetPotKey)
    {
        // Act
        var result = await MyTask.Update(ValidCommand with { BudgetPotKey = budgetPotKey }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("BudgetPotKey", error.Field);
        Assert.Equal(_budgetPots.Fsr2026, (await LoadReceipt()).BudgetPotKey);
    }

    [Fact]
    public async Task Update_StandardWithoutBudgetPot_ReturnsInvalidInput()
    {
        // Act
        var result = await MyTask.Update(ValidCommand with { BudgetPotKey = null }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("BudgetPotKey", error.Field);
        Assert.Equal(_budgetPots.Fsr2026, (await LoadReceipt()).BudgetPotKey);
    }

    [Theory]
    [InlineData(ReceiptType.Carryover, "P26")]
    [InlineData(ReceiptType.BudgetInstallment, "P26")]
    // Not even the pot the server would choose
    [InlineData(ReceiptType.Carryover, CarryOverKey)]
    [InlineData(ReceiptType.BudgetInstallment, BudgetInstallmentsKey)]
    public async Task Update_TypeWithFixedBudgetPotButBudgetPotGiven_ReturnsInvalidInput(ReceiptType type, string budgetPotKey)
    {
        // Act
        var result = await MyTask.Update(ValidCommand with { Type = type, BudgetPotKey = budgetPotKey }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("BudgetPotKey", error.Field);
        var stored = await LoadReceipt();
        Assert.Equal(ReceiptType.Standard, stored.Type);
        Assert.Equal(_budgetPots.Fsr2026, stored.BudgetPotKey);
    }

    [Fact]
    public async Task Update_ReceiptAtOutsideFiscalYear_ReturnsInvalidInput()
    {
        // Act
        var result = await MyTask.Update(ValidCommand with { ReceiptAt = new DateOnly(2027, 1, 1) }, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("ReceiptAt", error.Field);
        Assert.Equal(new DateOnly(2026, 3, 1), (await LoadReceipt()).ReceiptAt);
    }
}
