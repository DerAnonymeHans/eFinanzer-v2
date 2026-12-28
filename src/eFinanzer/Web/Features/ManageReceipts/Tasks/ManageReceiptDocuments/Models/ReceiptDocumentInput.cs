using System.Security.Claims;
using eFinanzer.Common.Auth;
using eFinanzer.Common.Models;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipt.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptDocuments.Models;

/// <summary>
/// Input of every receipt template, the same for all <see cref="ReceiptDocumentType"/>s. Passed to Typst as JSON
/// (camelCase, enums as strings) and read with <c>#let data = json(bytes(sys.inputs.jsonInput))</c>.
/// </summary>
public record ReceiptDocumentInput
{
    public required GetReceiptDto Receipt { get; init; }

    /// <summary>
    /// Side of the budget the pot of the receipt is on
    /// </summary>
    public required BudgetPotType BudgetPotType { get; init; }

    public required ReceiptDocumentAccountingUnitDto AccountingUnit { get; init; }
    public required ReceiptDocumentFiscalYearDto FiscalYear { get; init; }

    /// <summary>
    /// The user who requested the document
    /// </summary>
    public required ReceiptDocumentUserDto User { get; init; }

    /// <summary>
    /// When the document was rendered
    /// </summary>
    public required DateTimeOffset Now { get; init; }

    // Both are part of the signed content
    public required int ReceiptId { get; init; }
    public required ReceiptDocumentType DocumentType { get; init; }

    /// <summary>
    /// Active signatures of this document, oldest first. Empty if nobody signed it.
    /// </summary>
    public required ReceiptDocumentSignatureDto[] Signatures { get; init; }
}

public record ReceiptDocumentAccountingUnitDto
{
    public required string Key { get; init; }
    public string? Name { get; init; }
    public string? Description { get; init; }

    /// <summary>
    /// Path of the logo in the Typst project root, e.g. <c>/accounting-unit-logo.png</c>, for
    /// <c>image(data.accountingUnit.logoPath)</c>. Null if the accounting unit has no logo.
    /// </summary>
    public string? LogoPath { get; init; }
}

public record ReceiptDocumentFiscalYearDto
{
    public required string Key { get; init; }
    public string? Name { get; init; }
    public required DateOnly StartDate { get; init; }
    public required DateOnly EndDate { get; init; }
}

/// <summary>
/// Taken from the Keycloak token, which may lack name and email depending on the client scopes
/// </summary>
public record ReceiptDocumentUserDto
{
    public required string Username { get; init; }
    public string? Name { get; init; }
    public string? GivenName { get; init; }
    public string? FamilyName { get; init; }
    public string? Email { get; init; }

    public static ReceiptDocumentUserDto FromClaims(ClaimsPrincipal user) => new()
    {
        Username = user.GetUsername(),
        Name = user.FindFirst(UserClaims.NameClaimType)?.Value,
        GivenName = user.FindFirst("given_name")?.Value,
        FamilyName = user.FindFirst("family_name")?.Value,
        Email = user.FindFirst("email")?.Value,
    };
}
