import type { PaymentType, ReceiptPositionState, ReceiptType } from '../api/types';

/** Where the money of a receipt is booked from */
export const paymentTypeLabels: Record<PaymentType, string> = {
	Bank: 'Konto',
	Cash: 'Kasse'
};

export const receiptTypeLabels: Record<ReceiptType, string> = {
	Standard: 'Standard',
	BudgetInstallment: 'Haushaltsrate',
	Carryover: 'Übertrag'
};

export const positionStateLabels: Record<ReceiptPositionState, string> = {
	Planned: 'Geplant',
	Payable: 'Offen',
	Completed: 'Erledigt'
};
