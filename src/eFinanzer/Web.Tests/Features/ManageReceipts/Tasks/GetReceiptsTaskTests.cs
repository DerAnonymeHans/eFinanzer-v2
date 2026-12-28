using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Common.Pagination;
using eFinanzer.Common.Pagination.Errors;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Models;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipts;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipts.Models;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures.Models;
using eFinanzer.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static eFinanzer.Tests.Features.ManageReceipts.ReceiptTestData;

namespace eFinanzer.Tests.Features.ManageReceipts.Tasks;

public class GetReceiptsTaskTests(DatabaseFixture database) : DatabaseTest(database)
{
    private static readonly OffsetPagination AllItems = new(100);

    private BudgetPots _budgetPots = null!;
    private const string OtherBudgetPotKey = "P2";

    private readonly TemporaryDirectory _storage = new();

    private GetReceiptsTask MyTask => new(Database.CreateContext(), new FixedTimeProvider());

    private ManageReceiptSignaturesTask CreateSignaturesTask(eFinanzer.Common.Database.EFinanzerDbContext context)
        => new(context,
            new ManageReceiptFilesTask(context, TestFiles.CreateFileStorageTask(_storage.Path), NullLogger<ManageReceiptFilesTask>.Instance),
            TestReceiptSigner.Create(), new FixedTimeProvider(), NullLogger<ManageReceiptSignaturesTask>.Instance);

    public override async ValueTask DisposeAsync()
    {
        _storage.Dispose();
        await base.DisposeAsync();
    }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _budgetPots = await SeedFiscalYears(Context, TestContext.Current.CancellationToken);

        Context.BudgetPots.Add(BudgetPot("fsr", "2026", OtherBudgetPotKey));

        Context.Receipts.AddRange(
            Receipt("A1A", _budgetPots.Fsr2026,
                positions: [Position("Sterni Kasten", -15m) with { DepositAmount = 4m }, Position("Pfandrückgabe", 4m, ReceiptPositionState.Planned) with { DepositAmount = -4m }]) with
            {
                ReceiptAt = new DateOnly(2026, 2, 1),
                CreatedAt = new DateTimeOffset(2026, 2, 1, 10, 0, 0, TimeSpan.Zero),
                CreatorId = "alice",
                PaymentType = PaymentType.Bank,
                Purpose = "Sommerfest Getränke",
                Correspondent = new ReceiptCorrespondent { Name = "Getränke Müller", Iban = "DE89370400440532013000" },
            },
            Receipt("B2B", _budgetPots.Fsr2026, positions: [Position("Flyer", -30m, ReceiptPositionState.Payable)]) with
            {
                ReceiptAt = new DateOnly(2026, 5, 10),
                CreatedAt = new DateTimeOffset(2026, 5, 10, 10, 0, 0, TimeSpan.Zero),
                CreatorId = "bob",
                PaymentType = PaymentType.Cash,
                Type = ReceiptType.BudgetInstallment,
                Purpose = "Druckkosten",
                Correspondent = new ReceiptCorrespondent { Name = "Copyshop" },
            },
            Receipt("C3C", OtherBudgetPotKey) with
            {
                ReceiptAt = new DateOnly(2026, 9, 15),
                CreatedAt = new DateTimeOffset(2026, 9, 15, 10, 0, 0, TimeSpan.Zero),
                CreatorId = "alice",
                PaymentType = PaymentType.Cash,
                Purpose = "100%_sicher",
            },
            // Same texts in other fiscal years, which must never show up
            Receipt("A1A", _budgetPots.Fsr2027, fiscalYearKey: "2027", positions: [Position("Sterni Kasten")]) with { Purpose = "Sommerfest Getränke" },
            Receipt("A1A", _budgetPots.Stura2026, accountingUnitKey: "stura", positions: [Position("Sterni Kasten")]) with { Purpose = "Sommerfest Getränke" });
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<string[]> GetNumbers(GetReceiptsFilter filter)
    {
        var result = await MyTask.GetAll("fsr", "2026", filter, AllItems, CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value.Items.Select(x => x.Number).ToArray();
    }

    [Fact]
    public async Task GetAll_NoFilter_ReturnsReceiptsOfFiscalYearLatestFirst()
    {
        // Act
        var result = await MyTask.GetAll("fsr", "2026", new GetReceiptsFilter(), AllItems, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(["C3C", "B2B", "A1A"], result.Value.Items.Select(x => x.Number));
        Assert.Equal(3, result.Value.TotalCount);
    }

    [Fact]
    public async Task GetAll_PotsInBudget_ReturnsPotKeysAndNames()
    {
        // Arrange
        // Only the pot of A1A and B2B is in a budget, the pot of C3C is in none
        Context.Budgets.Add(new Budget
        {
            Key = "HH26",
            AccountingUnitKey = "fsr",
            FiscalYearKey = "2026",
            CreatorId = "alice",
            ValidFrom = new DateOnly(2026, 1, 1),
            ApprovedAt = FixedTimeProvider.DefaultNow,
            Groups =
            [
                new BudgetGroup
                {
                    Key = "G1",
                    Type = BudgetPotType.Expenditure,
                    BudgetId = 0,
                    PotVersions =
                    [
                        new BudgetPotVersion
                        {
                            BudgetPotKey = _budgetPots.Fsr2026, AccountingUnitKey = "fsr", FiscalYearKey = "2026",
                            Name = "Veranstaltungen", BudgetGroupId = 0,
                        },
                    ],
                },
            ],
        });
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await MyTask.GetAll("fsr", "2026", new GetReceiptsFilter(), AllItems, CancellationToken.None);

        // Assert
        Assert.Equal(
        [
            new ReceiptBudgetPotDto { Key = OtherBudgetPotKey, Name = null },
            new ReceiptBudgetPotDto { Key = _budgetPots.Fsr2026, Name = "Veranstaltungen" },
            new ReceiptBudgetPotDto { Key = _budgetPots.Fsr2026, Name = "Veranstaltungen" },
        ], result.Value.Items.Select(x => x.BudgetPot));
    }

    [Fact]
    public async Task GetAll_Receipts_ReturnsEarliestPositionState()
    {
        // Act
        var result = await MyTask.GetAll("fsr", "2026", new GetReceiptsFilter(), AllItems, CancellationToken.None);

        // Assert
        var states = result.Value!.Items.ToDictionary(x => x.Number, x => x.State);
        // Booked and Planned: Planned comes first, although "booked" sorts before "planned" in the database
        Assert.Equal(ReceiptPositionState.Planned, states["A1A"]);
        Assert.Equal(ReceiptPositionState.Payable, states["B2B"]);
        Assert.Null(states["C3C"]);
    }

    private async Task<Dictionary<string, (decimal Bank, decimal Cash, decimal Deposit)>> GetRunningTotals(
        GetReceiptsFilter filter, OffsetPagination? pagination = null)
    {
        var result = await MyTask.GetAll("fsr", "2026", filter, pagination ?? AllItems, CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value.Items.ToDictionary(x => x.Number,
            x => (x.RunningBankAmount, x.RunningCashAmount, x.RunningDepositAmount));
    }

    [Fact]
    public async Task GetAll_WithoutRunningTotalStates_SumsAllPositionsOldestFirst()
    {
        // Act
        var totals = await GetRunningTotals(new GetReceiptsFilter());

        // Assert
        // A1A (bank): -15 booked and +4 planned, deposits +4 and -4. B2B (cash): -30 payable. C3C (cash): no positions
        Assert.Equal((-11m, 0m, 0m), totals["A1A"]);
        Assert.Equal((-11m, -30m, 0m), totals["B2B"]);
        Assert.Equal((-11m, -30m, 0m), totals["C3C"]);
    }

    [Fact]
    public async Task GetAll_RunningTotalStates_OnlySumsReceiptsInThem()
    {
        // Act
        var planned = await GetRunningTotals(new GetReceiptsFilter { RunningTotalStates = [ReceiptPositionState.Planned] });
        var booked = await GetRunningTotals(new GetReceiptsFilter { RunningTotalStates = [ReceiptPositionState.Booked] });

        // Assert
        // A1A is planned as a whole, so its booked position is summed up as well
        Assert.Equal((-11m, 0m, 0m), planned["A1A"]);
        // B2B is payable and C3C has no state, so they are neither summed up nor get running totals
        Assert.Equal((0m, 0m, 0m), planned["B2B"]);
        Assert.Equal((0m, 0m, 0m), planned["C3C"]);
        // No receipt is booked as a whole, although A1A has a booked position
        Assert.All(booked.Values, x => Assert.Equal((0m, 0m, 0m), x));
    }

    [Fact]
    public async Task GetAll_FilterAndPagination_RunningTotalsIncludeHiddenReceipts()
    {
        // Act
        var filtered = await GetRunningTotals(new GetReceiptsFilter { PaymentType = PaymentType.Cash });
        var secondPage = await GetRunningTotals(new GetReceiptsFilter(), new OffsetPagination(1, 1));

        // Assert
        // A1A is not shown, but its bank amount is still part of the balances after it
        Assert.Equal((-11m, -30m, 0m), filtered["B2B"]);
        Assert.Equal((-11m, -30m, 0m), Assert.Single(secondPage).Value);
    }

    [Fact]
    public async Task GetAll_ReceiptsOnSameDay_RunningTotalsFollowTheOrderOfTheList()
    {
        // Arrange
        var receiptAt = new DateOnly(2026, 10, 1);
        var createdAt = new DateTimeOffset(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);
        await using (var context = Database.CreateContext())
        {
            context.Receipts.AddRange(
                Receipt("D1D", _budgetPots.Fsr2026, positions: [Position("Erste", -1m)]) with
                    { ReceiptAt = receiptAt, CreatedAt = createdAt, PaymentType = PaymentType.Bank },
                Receipt("D2D", _budgetPots.Fsr2026, positions: [Position("Zweite", -2m)]) with
                    { ReceiptAt = receiptAt, CreatedAt = createdAt, PaymentType = PaymentType.Bank },
                Receipt("D3D", _budgetPots.Fsr2026, positions: [Position("Dritte", -4m)]) with
                    { ReceiptAt = receiptAt, CreatedAt = createdAt.AddMinutes(1), PaymentType = PaymentType.Bank });
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Act
        var result = await MyTask.GetAll("fsr", "2026", new GetReceiptsFilter(), AllItems, CancellationToken.None);

        // Assert
        // Latest first, the same date and time sorted by number: each balance is the one below it plus its own amount
        var items = result.Value!.Items.ToList();
        Assert.Equal(["D3D", "D1D", "D2D", "C3C", "B2B", "A1A"], items.Select(x => x.Number));
        Assert.Equal([-18m, -14m, -13m, -11m, -11m, -11m], items.Select(x => x.RunningBankAmount));
    }

    [Fact]
    public async Task GetAll_UndefinedRunningTotalState_ReturnsInvalidInput()
    {
        // Act
        var result = await MyTask.GetAll("fsr", "2026", new GetReceiptsFilter { RunningTotalStates = [(ReceiptPositionState)42] },
            AllItems, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("RunningTotalStates", error.Field);
    }

    [Fact]
    public async Task GetAll_ReceiptWithPositions_ReturnsTotals()
    {
        // Act
        var result = await MyTask.GetAll("fsr", "2026", new GetReceiptsFilter(), AllItems, CancellationToken.None);

        // Assert
        var receipt = result.Value!.Items.Single(x => x.Number == "A1A");
        Assert.Equal(2, receipt.PositionsCount);
        Assert.Equal(-11m, receipt.TotalAmount);
        Assert.Equal(0m, receipt.TotalDepositAmount);
        Assert.Equal("Getränke Müller", receipt.Correspondent?.Name);
        Assert.Equal("Sommerfest Getränke", receipt.Purpose);
        Assert.Equal(ReceiptType.Standard, receipt.Type);
        Assert.Equal(ReceiptType.BudgetInstallment, result.Value.Items.Single(x => x.Number == "B2B").Type);

        var withoutPositions = result.Value.Items.Single(x => x.Number == "C3C");
        Assert.Equal(0, withoutPositions.PositionsCount);
        Assert.Equal(0m, withoutPositions.TotalAmount);
        Assert.Null(withoutPositions.Correspondent);
    }

    public static TheoryData<string, GetReceiptsFilter, string[]> Filters => new()
    {
        { "payment type", new GetReceiptsFilter { PaymentType = PaymentType.Cash }, ["C3C", "B2B"] },
        { "one position state", new GetReceiptsFilter { PositionStates = [ReceiptPositionState.Planned] }, ["A1A"] },
        // A1A has deposits of +4 and -4, which count even though they cancel out
        { "with deposit amount", new GetReceiptsFilter { HasDepositAmount = true }, ["A1A"] },
        { "without deposit amount", new GetReceiptsFilter { HasDepositAmount = false }, ["C3C", "B2B"] },
        { "receipt state planned", new GetReceiptsFilter { States = [ReceiptPositionState.Planned] }, ["A1A"] },
        { "receipt state payable", new GetReceiptsFilter { States = [ReceiptPositionState.Payable] }, ["B2B"] },
        // A1A has a booked position, but its state is planned
        { "receipt state booked", new GetReceiptsFilter { States = [ReceiptPositionState.Booked] }, [] },
        { "several receipt states", new GetReceiptsFilter { States = [ReceiptPositionState.Payable, ReceiptPositionState.Planned] }, ["B2B", "A1A"] },
        { "several position states", new GetReceiptsFilter { PositionStates = [ReceiptPositionState.Payable, ReceiptPositionState.Planned] }, ["B2B", "A1A"] },
        { "empty position states", new GetReceiptsFilter { PositionStates = [] }, ["C3C", "B2B", "A1A"] },
        { "receipt at from", new GetReceiptsFilter { ReceiptAtFrom = new DateOnly(2026, 5, 10) }, ["C3C", "B2B"] },
        { "receipt at to", new GetReceiptsFilter { ReceiptAtTo = new DateOnly(2026, 5, 10) }, ["B2B", "A1A"] },
        { "receipt at range", new GetReceiptsFilter { ReceiptAtFrom = new DateOnly(2026, 3, 1), ReceiptAtTo = new DateOnly(2026, 6, 1) }, ["B2B"] },
        { "created at from", new GetReceiptsFilter { CreatedAtFrom = new DateTimeOffset(2026, 5, 10, 10, 0, 0, TimeSpan.Zero) }, ["C3C", "B2B"] },
        // 12:00 at +02:00 is 10:00 UTC
        { "created at to with offset", new GetReceiptsFilter { CreatedAtTo = new DateTimeOffset(2026, 5, 10, 12, 0, 0, TimeSpan.FromHours(2)) }, ["B2B", "A1A"] },
        { "creator", new GetReceiptsFilter { CreatorId = "alice" }, ["C3C", "A1A"] },
        { "purpose", new GetReceiptsFilter { Purpose = "sommerFEST" }, ["A1A"] },
        { "purpose with wildcards", new GetReceiptsFilter { Purpose = "0%_" }, ["C3C"] },
        { "wildcard matches literally", new GetReceiptsFilter { Purpose = "%" }, ["C3C"] },
        { "position description", new GetReceiptsFilter { PositionDescription = "kasten" }, ["A1A"] },
        { "correspondent name", new GetReceiptsFilter { Correspondent = "copy" }, ["B2B"] },
        { "correspondent iban with spaces", new GetReceiptsFilter { Correspondent = "3704 0044" }, ["A1A"] },
        { "search in receipt number", new GetReceiptsFilter { Search = "c3c" }, ["C3C"] },
        { "search in part of receipt number", new GetReceiptsFilter { Search = "B2" }, ["B2B"] },
        { "search in purpose", new GetReceiptsFilter { Search = "druck" }, ["B2B"] },
        { "search in position description", new GetReceiptsFilter { Search = "flyer" }, ["B2B"] },
        { "search in correspondent", new GetReceiptsFilter { Search = "müller" }, ["A1A"] },
        { "search without match", new GetReceiptsFilter { Search = "nichts" }, [] },
        { "blank search", new GetReceiptsFilter { Search = "  " }, ["C3C", "B2B", "A1A"] },
        { "combined filters", new GetReceiptsFilter { CreatorId = "alice", PaymentType = PaymentType.Bank, Search = "getränke" }, ["A1A"] },
    };

    [Theory]
    [MemberData(nameof(Filters))]
    public async Task GetAll_Filter_ReturnsMatchingReceipts(string name, GetReceiptsFilter filter, string[] expected)
    {
        // Act
        var numbers = await GetNumbers(filter);

        // Assert
        Assert.True(expected.SequenceEqual(numbers), $"{name}: expected [{string.Join(", ", expected)}], got [{string.Join(", ", numbers)}]");
    }

    [Fact]
    public async Task GetAll_BudgetPotFilter_ReturnsReceiptsOfBudgetPot()
    {
        // Act
        var numbers = await GetNumbers(new GetReceiptsFilter { BudgetPotKey = OtherBudgetPotKey });

        // Assert
        Assert.Equal(["C3C"], numbers);
    }

    [Fact]
    public async Task GetAll_Page_ReturnsPageAndTotalCount()
    {
        // Act
        var result = await MyTask.GetAll("fsr", "2026", new GetReceiptsFilter(), new OffsetPagination(1, 1), CancellationToken.None);

        // Assert
        Assert.Equal(["B2B"], result.Value!.Items.Select(x => x.Number));
        Assert.Equal(3, result.Value.TotalCount);
    }

    [Fact]
    public async Task GetAll_FilteredPage_CountsOnlyMatchingReceipts()
    {
        // Act
        var result = await MyTask.GetAll("fsr", "2026", new GetReceiptsFilter { CreatorId = "alice" },
            new OffsetPagination(1), CancellationToken.None);

        // Assert
        Assert.Equal(["C3C"], result.Value!.Items.Select(x => x.Number));
        Assert.Equal(2, result.Value.TotalCount);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(101, 0)]
    [InlineData(10, -1)]
    public async Task GetAll_InvalidPagination_ReturnsError(int pageSize, int offset)
    {
        // Act
        var result = await MyTask.GetAll("fsr", "2026", new GetReceiptsFilter(), new OffsetPagination(pageSize, offset), CancellationToken.None);

        // Assert
        Assert.IsType<InvalidOffsetPaginationError>(result.Error);
    }

    [Fact]
    public async Task GetAll_UndefinedPositionState_ReturnsInvalidInput()
    {
        // Act
        var result = await MyTask.GetAll("fsr", "2026", new GetReceiptsFilter { PositionStates = [(ReceiptPositionState)42] },
            AllItems, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("PositionStates", error.Field);
    }

    [Fact]
    public async Task GetAll_UndefinedReceiptState_ReturnsInvalidInput()
    {
        // Act
        var result = await MyTask.GetAll("fsr", "2026", new GetReceiptsFilter { States = [(ReceiptPositionState)42] },
            AllItems, CancellationToken.None);

        // Assert
        var error = Assert.IsType<InvalidInputError>(result.Error);
        Assert.Equal("States", error.Field);
    }

    private async Task Sign(string number, string userId, string signatureType,
        ReceiptDocumentType documentType = ReceiptDocumentType.Receipt)
    {
        await using var context = Database.CreateContext();
        var receipt = await context.Receipts.SingleAsync(
            x => x.AccountingUnitKey == "fsr" && x.FiscalYearKey == "2026" && x.Number == number, CancellationToken.None);
        var result = await CreateSignaturesTask(context).Sign(new SignReceiptCommand
        {
            AccountingUnitKey = "fsr",
            FiscalYearKey = "2026",
            Number = number,
            DocumentType = documentType,
            SignatureType = signatureType,
            UpdatedAt = receipt.UpdatedAt,
            UserId = userId,
            UserName = $"{userId} Test",
            UserRoles = [AccountingUnitRole.FinanceOfficer],
        }, CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Message);
    }

    private async Task<(ReceiptDocumentType, string, bool)[]> GetSlots(string number)
    {
        var result = await MyTask.GetAll("fsr", "2026", new GetReceiptsFilter(), AllItems, CancellationToken.None);
        return result.Value!.Items.Single(x => x.Number == number).SignatureSlots
            .Select(x => (x.DocumentType, x.SignatureType, x.IsSigned)).ToArray();
    }

    [Fact]
    public async Task GetAll_SignedReceipts_ReturnsSignedAndUnsignedSlots()
    {
        // Arrange
        await Sign("A1A", "carol", ReceiptSignatureSlot.FinanceOfficer);
        await Sign("A1A", "erin", ReceiptSignatureSlot.SecondFinanceAuthorizedUser);
        await Sign("B2B", "carol", ReceiptSignatureSlot.FinanceOfficer, ReceiptDocumentType.CashPaymentOrder);

        // Act & Assert
        Assert.Equal(
            [
                (ReceiptDocumentType.Receipt, ReceiptSignatureSlot.FinanceOfficer, true),
                (ReceiptDocumentType.Receipt, ReceiptSignatureSlot.SecondFinanceAuthorizedUser, true),
            ], await GetSlots("A1A"));
        Assert.Equal(
            [
                (ReceiptDocumentType.Receipt, ReceiptSignatureSlot.FinanceOfficer, false),
                (ReceiptDocumentType.Receipt, ReceiptSignatureSlot.SecondFinanceAuthorizedUser, false),
                (ReceiptDocumentType.CashPaymentOrder, ReceiptSignatureSlot.FinanceOfficer, true),
            ], await GetSlots("B2B"));
        Assert.All(await GetSlots("C3C"), x => Assert.False(x.Item3));
    }

    [Fact]
    public async Task GetAll_RevokedSignature_SlotIsUnsigned()
    {
        // Arrange
        await Sign("A1A", "carol", ReceiptSignatureSlot.FinanceOfficer);
        await Context.ReceiptSignatures.ExecuteUpdateAsync(
            x => x.SetProperty(s => s.RevokedAt, FixedTimeProvider.DefaultNow), TestContext.Current.CancellationToken);

        // Act & Assert
        Assert.All(await GetSlots("A1A"), x => Assert.False(x.Item3));
    }

    [Fact]
    public async Task GetAll_UnknownFiscalYear_ReturnsNotFound()
    {
        // Act
        var result = await MyTask.GetAll("fsr", "2030", new GetReceiptsFilter(), AllItems, CancellationToken.None);

        // Assert
        Assert.Equal(new NotFoundError(nameof(FiscalYear), "fsr/2030"), result.Error);
    }
}
