import type { PaymentType, ReceiptPositionState } from '../api/types';

/** Where the money of a receipt is booked from */
export const paymentTypeLabels: Record<PaymentType, string> = {
	Bank: 'Konto',
	Cash: 'Kasse'
};

export const positionStateLabels: Record<ReceiptPositionState, string> = {
	Planned: 'Geplant',
	Payable: 'Offen',
	Completed: 'Erledigt'
};
