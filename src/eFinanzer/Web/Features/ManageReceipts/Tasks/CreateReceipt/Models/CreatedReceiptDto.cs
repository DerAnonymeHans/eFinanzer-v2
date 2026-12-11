namespace eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt.Models;

public record CreatedReceiptDto
{
    /// <summary>
    /// Generated number, which identifies the receipt within its accounting unit and fiscal year
    /// </summary>
    public required string Number { get; init; }
}
