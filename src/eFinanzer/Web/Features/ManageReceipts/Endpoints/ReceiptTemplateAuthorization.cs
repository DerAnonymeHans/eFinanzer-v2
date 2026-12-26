using System.Security.Claims;
using eFinanzer.Common.Auth;

namespace eFinanzer.Features.ManageReceipts.Endpoints;

/// <summary>
/// Access to receipt templates depends on whether the default templates (no accounting unit key) or the ones of an
/// accounting unit are meant
/// </summary>
public static class ReceiptTemplateAuthorization
{
    /// <summary>
    /// Default templates: administrators. Accounting unit templates: administrators and the finance officers of the
    /// unit.
    /// </summary>
    public static void ValidateManage(ClaimsPrincipal user, string? accountingUnitKey)
    {
        var builder = user.CreateClaimBuilder();
        if (accountingUnitKey is null)
            builder.MustBeOneOf(GroupRules.GetManageDefaultReceiptTemplatesGroups());
        else
            builder.ForAccountingUnit(accountingUnitKey)
                .MustBeOneOf(GroupRules.GetManageReceiptTemplatesGroups(accountingUnitKey));
        builder.Validate();
    }

    /// <summary>
    /// Default templates: every logged-in user, so accounting units can start from them. Accounting unit templates:
    /// everyone who may view the receipts of the unit.
    /// </summary>
    public static void ValidateView(ClaimsPrincipal user, string? accountingUnitKey)
    {
        if (accountingUnitKey is null)
            return;

        user.CreateClaimBuilder()
            .ForAccountingUnit(accountingUnitKey)
            .MustBeOneOf(GroupRules.GetViewReceiptsGroups(accountingUnitKey))
            .Validate();
    }
}
