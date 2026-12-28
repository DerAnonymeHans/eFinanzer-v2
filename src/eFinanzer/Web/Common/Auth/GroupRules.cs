using eFinanzer.Common.Integrations.Keycloak.Constants;
using eFinanzer.Common.Models;

namespace eFinanzer.Common.Auth;

public static class GroupRules
{
    private static readonly string[] AdministrationGroups = Enum.GetValues<AdministrationRole>().Select(KeycloakGroups.GetAdministrationRoleGroup).ToArray();
    public static  IReadOnlyList<string> GetAdministrationRoleGroups() => AdministrationGroups;
    
    private static readonly string[] ManageAccountingUnitsGroups =
    [
        KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.FinanceAdministrator),
        KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.HeadFinanceOfficer),
    ];
    public static IReadOnlyList<string> GetManageAccountingUnitGroups() => ManageAccountingUnitsGroups;

    
    private static readonly AccountingUnitRole[] ManageFiscalYearAccountingUnitRoles = [AccountingUnitRole.FinanceOfficer];
    private static readonly string[] ManageFiscalYearGroups =
    [
        KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.FinanceAdministrator),
        KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.HeadFinanceOfficer),
    ];
    public static IReadOnlyList<string> GetManageFiscalYearGroups(string accountingUnitKey) =>
    [
        .. ManageFiscalYearGroups,
        .. ManageFiscalYearAccountingUnitRoles.Select(role => KeycloakGroups.GetAccountingUnitRoleGroup(accountingUnitKey, role))
    ];
    
    
    private static readonly AccountingUnitRole[] ViewReceiptsAccountingUnitRoles = Enum.GetValues<AccountingUnitRole>();
    public static IReadOnlyList<string> GetViewReceiptsGroups(string accountingUnitKey) =>
    [
        .. AdministrationGroups,
        .. ViewReceiptsAccountingUnitRoles.Select(role => KeycloakGroups.GetAccountingUnitRoleGroup(accountingUnitKey, role))
    ];

    private static readonly AccountingUnitRole[] ViewBudgetsAccountingUnitRoles = Enum.GetValues<AccountingUnitRole>();
    public static IReadOnlyList<string> GetViewBudgetsGroups(string accountingUnitKey) =>
    [
        .. AdministrationGroups,
        .. ViewBudgetsAccountingUnitRoles.Select(role => KeycloakGroups.GetAccountingUnitRoleGroup(accountingUnitKey, role))
    ];

    private static readonly AccountingUnitRole[] ManageBudgetsAccountingUnitRoles = [AccountingUnitRole.FinanceOfficer];
    private static readonly string[] ManageBudgetsGroups =
    [
        KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.FinanceAdministrator),
        KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.HeadFinanceOfficer),
    ];
    public static IReadOnlyList<string> GetManageBudgetsGroups(string accountingUnitKey) =>
    [
        .. ManageBudgetsGroups,
        .. ManageBudgetsAccountingUnitRoles.Select(role => KeycloakGroups.GetAccountingUnitRoleGroup(accountingUnitKey, role))
    ];

    private static readonly AccountingUnitRole[] ManageReceiptsAccountingUnitRoles = [AccountingUnitRole.FinanceOfficer, AccountingUnitRole.Treasurer];
    private static readonly string[] ManageReceiptsGroups =
    [
        KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.FinanceAdministrator),
        KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.HeadFinanceOfficer),
    ];
    public static IReadOnlyList<string> GetManageReceiptsGroups(string accountingUnitKey) =>
    [
        .. ManageReceiptsGroups,
        .. ManageReceiptsAccountingUnitRoles.Select(role => KeycloakGroups.GetAccountingUnitRoleGroup(accountingUnitKey, role))
    ];


    /// <summary>
    /// Signatures are personal, so administration roles alone are not enough
    /// </summary>
    public static IReadOnlyList<string> GetSignReceiptGroups(string accountingUnitKey, ReceiptSignatureSlot slot) =>
    [
        .. slot.Roles.Select(role => KeycloakGroups.GetAccountingUnitRoleGroup(accountingUnitKey, role))
    ];


    private static readonly string[] ManageDefaultReceiptTemplatesGroups =
    [
        KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.FinanceAdministrator),
        KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.HeadFinanceOfficer),
    ];
    /// <summary>
    /// Default templates apply to all accounting units, so only administrators may change them
    /// </summary>
    public static IReadOnlyList<string> GetManageDefaultReceiptTemplatesGroups() => ManageDefaultReceiptTemplatesGroups;

    private static readonly AccountingUnitRole[] ManageReceiptTemplatesAccountingUnitRoles = [AccountingUnitRole.FinanceOfficer];
    public static IReadOnlyList<string> GetManageReceiptTemplatesGroups(string accountingUnitKey) =>
    [
        .. ManageDefaultReceiptTemplatesGroups,
        .. ManageReceiptTemplatesAccountingUnitRoles.Select(role => KeycloakGroups.GetAccountingUnitRoleGroup(accountingUnitKey, role))
    ];


    private static readonly string[] ResolveRoleChangeRequestsGroups =
    [
        KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.FinanceAdministrator),
        KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.HeadFinanceOfficer),
    ];
    public static IReadOnlyList<string> GetResolveRoleChangeRequestsGroups() => ResolveRoleChangeRequestsGroups;


    private static readonly string[] ManageAdministrationRolesGroups =
    [
        KeycloakGroups.GetAdministrationRoleGroup(AdministrationRole.FinanceAdministrator)
    ];
    public static IReadOnlyList<string> GetManageAdministrationRolesGroups() => ManageAdministrationRolesGroups;
}