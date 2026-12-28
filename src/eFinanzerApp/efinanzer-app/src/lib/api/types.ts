import type { components } from './schema';

// Short names for the generated API models
type Schemas = components['schemas'];

export type UserAccess = Schemas['UserAccess'];
export type AccountingUnit = Schemas['AccountingUnitDto'];
export type FiscalYear = Schemas['FiscalYearDto'];
export type AccountingUnitRole = Schemas['AccountingUnitRole'];
export type AdministrationRole = Schemas['AdministrationRole'];
export type AccountingUnitListItem = Schemas['GetAccountingUnitManagementListDto'];
export type AccountingUnitDetails = Schemas['GetAccountingUnitManagementDto'];
export type UserRoles = Schemas['UserRoles'];
export type User = Schemas['GetUserDto'];
export type FiscalYearListItem = Schemas['GetFiscalYearManagementListDto'];
export type RoleChangeRequest = Schemas['GetRoleChangeRequestDto'];
export type RoleChangeRequestResolutionStatus = Schemas['ResolutionStatus'];
export type RoleChangeRequestAccountingUnit = Schemas['RoleChangeRequestAccountingUnitDto'];
export type RoleChange = Schemas['RoleChangeDto'];
export type AdministrationUser = Schemas['AdministrationUserDto'];
export type ReceiptListItem = Schemas['GetReceiptListDto'];
export type Receipt = Schemas['GetReceiptDto'];
export type ReceiptPosition = Schemas['ReceiptPositionDto'];
export type ReceiptPositionState = Schemas['ReceiptPositionState'];
export type PaymentType = Schemas['PaymentType'];
export type ReceiptType = Schemas['ReceiptType'];
export type ReceiptDocumentType = Schemas['ReceiptDocumentType'];
export type ReceiptSignature = Schemas['ReceiptSignatureDto'];
export type ReceiptCorrespondentSuggestion = Schemas['GetReceiptCorrespondentDto'];
export type FiscalYearTotalAmounts = Schemas['GetFiscalYearTotalAmountsDto'];
export type TotalAmountsByState = Schemas['TotalAmountsByStateDto'];
export type Budget = Schemas['GetBudgetDto'];
export type BudgetGroup = Schemas['GroupDto'];
export type BudgetPot = Schemas['PotDto'];
export type BudgetGroupInput = Schemas['BudgetGroupInput'];
export type BudgetListItem = Schemas['GetBudgetListDto'];
