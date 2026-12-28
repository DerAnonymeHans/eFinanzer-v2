import type { AccountingUnitRole, PaymentType, ReceiptDocumentType } from '#lib/api/types.js';

export interface SignatureSlot {
	signatureType: string;
	label: string;
	/** Roles in the accounting unit allowed to sign */
	roles: AccountingUnitRole[];
}

export const documentTitles: Record<ReceiptDocumentType, string> = {
	Receipt: 'Abrechnung',
	CashPaymentOrder: 'Zahlungsanweisung'
};

/** Same as ReceiptSignatureSlot in the backend */
export const signatureSlots: Record<ReceiptDocumentType, SignatureSlot[]> = {
	Receipt: [
		{ signatureType: 'finance-officer', label: 'Finanzer', roles: ['FinanceOfficer'] },
		{
			signatureType: 'second-finance-authorized-user',
			label: 'Zweiter Finanzbevollmächtigter',
			roles: ['FinanceOfficer', 'Treasurer', 'FinanceAuthorizedUser']
		}
	],
	CashPaymentOrder: [{ signatureType: 'finance-officer', label: 'Finanzer', roles: ['FinanceOfficer'] }]
};

/** Only cash receipts have a Zahlungsanweisung */
export function getDocumentTypes(paymentType: PaymentType): ReceiptDocumentType[] {
	return paymentType === 'Cash' ? ['Receipt', 'CashPaymentOrder'] : ['Receipt'];
}

/** E.g. "Abrechnung: Finanzer" */
export function formatSlot(documentType: ReceiptDocumentType, signatureType: string): string {
	const slot = signatureSlots[documentType].find((slot) => slot.signatureType === signatureType);
	return `${documentTitles[documentType]}: ${slot?.label ?? signatureType}`;
}
