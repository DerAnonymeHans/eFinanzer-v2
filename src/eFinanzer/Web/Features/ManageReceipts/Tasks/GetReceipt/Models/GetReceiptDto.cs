using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Models;
using eFinanzer.Features.ManageReceipts.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.GetReceipt.Models;

public record GetReceiptDto
{
    public required string Number { get; init; }
    public required string AccountingUnitKey { get; init; }
    public required string FiscalYearKey { get; init; }
    public required DateOnly ReceiptAt { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; init; }
    public required string CreatorId { get; init; }
    /// <summary>
    /// Date the money was booked on the account or in the cash box, null while it is not booked yet
    /// </summary>
    public DateOnly? BookedAt { get; init; }
    /// <summary>
    /// Verwendungszweck
    /// </summary>
    public required string Purpose { get; init; }
    public string? Comment { get; init; }
    public required PaymentType PaymentType { get; init; }
    public required ReceiptType Type { get; init; }
    public ReceiptCorrespondentDto? Correspondent { get; init; }
    /// <summary>
    /// Comment of the approval, for pots whose receipts require an approval
    /// </summary>
    public string? ApprovalComment { get; init; }
    /// <summary>
    /// Whether receipts of the budget pot require an approval ("Sperrvermerk"), taken from the current budget, or else
    /// from the latest created budget containing the pot. False if no budget contains it.
    /// </summary>
    public required bool NeedsApproval { get; init; }
    public required ReceiptBudgetPotDto BudgetPot { get; init; }
    public required ReceiptPositionDto[] Positions { get; init; }
    /// <summary>
    /// Without the files of the positions
    /// </summary>
    public required ReceiptFileDto[] Files { get; init; }

    /// <param name="receipt">With its files, its positions and their files loaded</param>
    /// <param name="budgetPotName">See <see cref="ReceiptBudgetPotDto.Name"/></param>
    /// <param name="needsApproval">See <see cref="NeedsApproval"/></param>
    public static GetReceiptDto FromEntity(Receipt receipt, string? budgetPotName, bool needsApproval) => new()
    {
        Number = receipt.Number,
        AccountingUnitKey = receipt.AccountingUnitKey,
        FiscalYearKey = receipt.FiscalYearKey,
        ReceiptAt = receipt.ReceiptAt,
        CreatedAt = receipt.CreatedAt,
        UpdatedAt = receipt.UpdatedAt,
        CreatorId = receipt.CreatorId,
        BookedAt = receipt.BookedAt,
        Purpose = receipt.Purpose,
        Comment = receipt.Comment,
        PaymentType = receipt.PaymentType,
        Type = receipt.Type,
        Correspondent = ReceiptCorrespondentDto.FromEntity(receipt.Correspondent),
        ApprovalComment = receipt.ApprovalComment,
        NeedsApproval = needsApproval,
        BudgetPot = new ReceiptBudgetPotDto
        {
            Key = receipt.BudgetPotKey,
            Name = budgetPotName,
        },
        Positions = receipt.Positions!
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Select(ReceiptPositionDto.FromEntity)
            .ToArray(),
        Files = receipt.Files!
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Select(ReceiptFileDto.FromEntity)
            .ToArray(),
    };
}
