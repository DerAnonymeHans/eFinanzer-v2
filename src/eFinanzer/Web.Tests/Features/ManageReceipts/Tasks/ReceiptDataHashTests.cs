using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;

namespace eFinanzer.Tests.Features.ManageReceipts.Tasks;

public class ReceiptDataHashTests
{
    /// <summary>
    /// Calculated outside of eFinanzer. If it changes, all existing signatures become invalid.
    /// </summary>
    private const string PinnedHash = "6efdd1f8b3421ec63d76cc4f72144e34b549e592ca642772bff5dd877924098b";

    private static readonly DateTimeOffset Created = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

    // A new instance each time, as the changes below modify it
    private static Receipt CreateReceipt() => new()
    {
        Id = 1,
        Number = "A1B",
        AccountingUnitKey = "fsr",
        FiscalYearKey = "2026",
        CreatorId = "alice",
        CreatedAt = Created,
        UpdatedAt = Created,
        ReceiptAt = new DateOnly(2026, 3, 1),
        BookedAt = new DateOnly(2026, 3, 2),
        Purpose = "Getränke",
        Comment = "Kommentar",
        ApprovalComment = "Freigegeben",
        Type = ReceiptType.Standard,
        PaymentType = PaymentType.Bank,
        BudgetPotKey = "P26",
        Correspondent = new ReceiptCorrespondent
        {
            Name = "Müller",
            Iban = "DE89370400440532013000",
            Bank = "Sparkasse",
            Addressline1 = "Straße 1",
            Addressline2 = "04277 Leipzig",
        },
        Files = [File(1, 'b'), File(2, 'a')],
        // Not in the order they are hashed in
        Positions =
        [
            new ReceiptPosition
            {
                Id = 6, ReceiptId = 1, CreatedAt = Created, UpdatedAt = Created, Description = "Brot", Amount = -2m,
                State = ReceiptPositionState.Planned, Files = [],
            },
            new ReceiptPosition
            {
                Id = 5, ReceiptId = 1, CreatedAt = Created, UpdatedAt = Created, Description = "Bier", Comment = "Kasten",
                Amount = -10.5m, DepositAmount = -3m, State = ReceiptPositionState.Planned, Files = [PositionFile(3, 'c')],
            },
        ],
    };

    private static ReceiptFile File(int id, char hash) => new()
    {
        Id = id, ReceiptId = 1, FileName = $"{id}.pdf", SizeInBytes = 1, Sha256 = new string(hash, 64), CreatorId = "alice",
    };

    private static ReceiptPositionFile PositionFile(int id, char hash) => new()
    {
        Id = id, ReceiptPositionId = 5, FileName = $"{id}.pdf", SizeInBytes = 1, Sha256 = new string(hash, 64), CreatorId = "alice",
    };

    private static ReceiptPosition Bier(Receipt receipt) => receipt.Positions!.Single(x => x.Id == 5);
    private static ReceiptPosition Brot(Receipt receipt) => receipt.Positions!.Single(x => x.Id == 6);

    private static Func<Receipt, Receipt> Do(Action<Receipt> change) => receipt =>
    {
        change(receipt);
        return receipt;
    };

    private static readonly Dictionary<string, Func<Receipt, Receipt>> IncludedChanges = new()
    {
        ["Number"] = x => x with { Number = "A1C" },
        ["AccountingUnitKey"] = x => x with { AccountingUnitKey = "stura" },
        ["FiscalYearKey"] = x => x with { FiscalYearKey = "2027" },
        ["ReceiptAt"] = Do(x => x.ReceiptAt = new DateOnly(2026, 3, 2)),
        ["Purpose"] = Do(x => x.Purpose = "Essen"),
        ["Comment"] = Do(x => x.Comment = null),
        ["ApprovalComment"] = Do(x => x.ApprovalComment = "Abgelehnt"),
        ["Type"] = Do(x => x.Type = ReceiptType.Carryover),
        ["PaymentType"] = Do(x => x.PaymentType = PaymentType.Cash),
        ["BudgetPotKey"] = Do(x => x.BudgetPotKey = "P27"),
        ["Correspondent"] = Do(x => x.Correspondent = null),
        ["Correspondent.Name"] = Do(x => x.Correspondent!.Name = "Meier"),
        ["Correspondent.Iban"] = Do(x => x.Correspondent!.Iban = null),
        ["Correspondent.Bank"] = Do(x => x.Correspondent!.Bank = "Postbank"),
        ["Correspondent.Addressline1"] = Do(x => x.Correspondent!.Addressline1 = "Straße 2"),
        ["Correspondent.Addressline2"] = Do(x => x.Correspondent!.Addressline2 = "Halle"),
        ["Position.Description"] = Do(x => Bier(x).Description = "Wein"),
        ["Position.Comment"] = Do(x => Bier(x).Comment = "Fass"),
        ["Position.Amount"] = Do(x => Bier(x).Amount = -10.51m),
        ["Position.DepositAmount"] = Do(x => Bier(x).DepositAmount = 3m),
        ["Position removed"] = Do(x => x.Positions!.Remove(Brot(x))),
        ["Position order"] = Do(x => (Bier(x).Description, Brot(x).Description) = (Brot(x).Description, Bier(x).Description)),
        ["File content"] = Do(x => x.Files![0].Sha256 = new string('d', 64)),
        ["File removed"] = Do(x => x.Files!.RemoveAt(0)),
        ["Position file content"] = Do(x => Bier(x).Files![0].Sha256 = new string('d', 64)),
        ["File moved to other position"] = Do(x =>
        {
            Brot(x).Files!.AddRange(Bier(x).Files!);
            Bier(x).Files!.Clear();
        }),
        ["File moved to receipt"] = Do(x =>
        {
            Bier(x).Files!.Clear();
            x.Files!.Add(File(3, 'c'));
        }),
    };

    private static readonly Dictionary<string, Func<Receipt, Receipt>> ExcludedChanges = new()
    {
        ["Nothing"] = x => x,
        ["Id"] = x => x with { Id = 2 },
        ["BookedAt"] = Do(x => x.BookedAt = null),
        ["CreatorId"] = x => x with { CreatorId = "bob" },
        ["CreatedAt"] = x => x with { CreatedAt = Created.AddDays(1) },
        ["UpdatedAt"] = x => x with { UpdatedAt = Created.AddDays(1) },
        ["Position.State"] = Do(x => Bier(x).State = ReceiptPositionState.Booked),
        ["Position.UpdatedAt"] = Do(x => x.Positions![0] = x.Positions[0] with { UpdatedAt = Created.AddDays(1) }),
        ["Position list order"] = Do(x => x.Positions!.Reverse()),
        ["File names"] = Do(x => x.Files![0].FileName = Bier(x).Files![0].FileName = "andere.pdf"),
        ["File order"] = Do(x => x.Files!.Reverse()),
        ["Amount scale"] = Do(x => (Bier(x).Amount, Bier(x).DepositAmount) = (-10.500m, -3.00m)),
        // Clients may send either
        ["Empty comment"] = Do(x => Brot(x).Comment = ""),
    };

    public static TheoryData<string> IncludedChangeNames => new(IncludedChanges.Keys);
    public static TheoryData<string> ExcludedChangeNames => new(ExcludedChanges.Keys);

    [Theory]
    [MemberData(nameof(IncludedChangeNames))]
    public void Compute_IncludedField_ChangesHash(string change)
        => Assert.NotEqual(PinnedHash, ReceiptDataHash.Compute(IncludedChanges[change](CreateReceipt())));

    [Theory]
    [MemberData(nameof(ExcludedChangeNames))]
    public void Compute_ExcludedField_KeepsPinnedHash(string change)
        => Assert.Equal(PinnedHash, ReceiptDataHash.Compute(ExcludedChanges[change](CreateReceipt())));

    [Fact]
    public void Compute_ValueImitatingOtherField_ChangesHash()
    {
        // Arrange
        var receipt = CreateReceipt();
        receipt.Purpose = "a\nComment=1:b";
        receipt.Comment = null;
        var other = CreateReceipt();
        other.Purpose = "a";
        other.Comment = "b";

        // Act & Assert
        Assert.NotEqual(ReceiptDataHash.Compute(receipt), ReceiptDataHash.Compute(other));
    }

    [Fact]
    public void Compute_OtherCulture_KeepsPinnedHash()
    {
        // Arrange
        var culture = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("ar-SA");
        try
        {
            // Act & Assert
            Assert.Equal(PinnedHash, ReceiptDataHash.Compute(CreateReceipt()));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = culture;
        }
    }

    [Fact]
    public void Compute_UnknownVersion_ReturnsNull()
        => Assert.Null(ReceiptDataHash.Compute(CreateReceipt(), 99));
}
