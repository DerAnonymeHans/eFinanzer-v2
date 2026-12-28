import { afterEach, beforeEach, expect, test, vi, type Mock } from 'vitest';
import { page, userEvent } from 'vitest/browser';
import { render } from 'vitest-browser-svelte';
import apiClient from '#lib/api/client.js';
import type { AccountingUnitRole, PaymentType, Receipt, ReceiptSignature, UserAccess } from '#lib/api/types.js';
import { failed, ok, renderAppOverlays, resetApp } from '../../../../../test-utils';
import '../../../../layout.css';
import ReceiptSignaturesSection from './ReceiptSignaturesSection.svelte';

vi.mock('#lib/api/client.js', () => ({
	default: { GET: vi.fn(), POST: vi.fn() }
}));
const api = apiClient as unknown as Record<'GET' | 'POST', Mock>;

const SIGN_PATH = '/api/manage-receipts/sign-receipt';
const WITHDRAW_PATH = '/api/manage-receipts/withdraw-receipt-signature';
const query = { accountingUnitKey: 'fsr-dit', fiscalYearKey: '2027', number: 'A1B' };
const updatedAt = '2027-01-11T10:00:00.123456+00:00';

const signature = (values: Partial<ReceiptSignature> = {}): ReceiptSignature => ({
	documentType: 'Receipt',
	signatureType: 'finance-officer',
	userId: 'efischer',
	userName: 'Erika Fischer',
	signedAt: new Date(2027, 0, 12, 9, 5).toISOString(),
	isValid: true,
	...values
});

let signatures: ReceiptSignature[];
const onChanged = vi.fn();

beforeEach(() => {
	signatures = [];
	api.GET.mockImplementation(async () => ok(signatures));
});

afterEach(() => vi.restoreAllMocks());

function renderSection(roles: AccountingUnitRole[], paymentType: PaymentType = 'Bank', hasUnsavedChanges = false) {
	resetApp({
		administrationRoles: [],
		accountingUnits: [{ key: 'fsr-dit', accountingUnitRoles: roles, fiscalYears: [] }]
	} as unknown as UserAccess);
	renderAppOverlays();
	render(ReceiptSignaturesSection, {
		accountingUnitKey: 'fsr-dit',
		fiscalYearKey: '2027',
		receipt: { number: 'A1B', paymentType, updatedAt } as Receipt,
		hasUnsavedChanges,
		onChanged
	});
}

const box = (title: string) => page.getByRole('group', { name: `Unterschriften ${title}` });
const slot = (title: string, label: string) => box(title).getByRole('group', { name: label });
const signButtons = () => page.getByRole('button', { name: /unterschreiben$/ });
const dialog = () => page.getByRole('alertdialog');

test('shows by whom and when a slot was signed', async () => {
	signatures = [signature()];
	renderSection([]);

	const signed = slot('Abrechnung', 'Finanzer');
	await expect.element(signed).toHaveTextContent('Erika Fischer');
	await expect.element(signed).toHaveTextContent('12.01.2027, 09:05 Uhr');
	await expect
		.element(slot('Abrechnung', 'Zweiter Finanzbevollmächtigter'))
		.toHaveTextContent('Unterschrift fehlt');
	await expect.element(box('Zahlungsanweisung')).not.toBeInTheDocument();
	await expect.element(signButtons()).not.toBeInTheDocument();
});

test('a cash receipt has a box for the Zahlungsanweisung too', async () => {
	renderSection(['FinanceOfficer'], 'Cash');

	await expect.element(slot('Zahlungsanweisung', 'Finanzer')).toHaveTextContent('Unterschrift fehlt');
	await expect.poll(() => signButtons().elements().length).toBe(3);
});

test('offers only the slots of the own roles', async () => {
	renderSection(['Treasurer'], 'Cash');

	await expect
		.element(page.getByRole('button', { name: 'Abrechnung als Zweiter Finanzbevollmächtigter unterschreiben' }))
		.toBeEnabled();
	expect(signButtons().elements()).toHaveLength(1);
});

test('signs a slot after confirming, then the document can not be signed again', async () => {
	api.POST.mockImplementation(async () => {
		signatures = [signature({ userId: 'mmuster', userName: 'Max Muster' })];
		return ok(undefined, 204);
	});
	renderSection(['FinanceOfficer']);

	await page.getByRole('button', { name: 'Abrechnung als Finanzer unterschreiben' }).click();
	expect(api.POST).not.toHaveBeenCalled();
	await dialog().getByRole('button', { name: 'Unterschreiben' }).click();

	await expect.element(slot('Abrechnung', 'Finanzer')).toHaveTextContent('Max Muster');
	expect(api.POST).toHaveBeenCalledWith(SIGN_PATH, {
		params: { query },
		body: { documentType: 'Receipt', signatureType: 'finance-officer', updatedAt }
	});
	expect(onChanged).toHaveBeenCalledOnce();
	await expect.element(signButtons()).not.toBeInTheDocument();
});

test('withdraws only the own signature', async () => {
	signatures = [
		signature(),
		signature({ signatureType: 'second-finance-authorized-user', userId: 'mmuster', userName: 'Max Muster' })
	];
	api.POST.mockImplementation(async () => {
		signatures = [signature()];
		return ok(undefined, 204);
	});
	renderSection(['Treasurer']);

	// Strict, so it fails with a second button
	await page.getByRole('button', { name: 'Zurückziehen' }).click();
	await dialog().getByRole('button', { name: 'Zurückziehen' }).click();

	await expect
		.element(slot('Abrechnung', 'Zweiter Finanzbevollmächtigter'))
		.toHaveTextContent('Unterschrift fehlt');
	expect(api.POST).toHaveBeenCalledWith(WITHDRAW_PATH, {
		params: { query },
		body: { documentType: 'Receipt', signatureType: 'second-finance-authorized-user' }
	});
});

test('unsaved changes have to be saved before signing', async () => {
	renderSection(['FinanceOfficer'], 'Bank', true);

	await expect.element(page.getByText('bitte zuerst die Änderungen speichern')).toBeInTheDocument();
	await expect.element(signButtons().first()).toBeDisabled();
});

test('marks an invalid signature', async () => {
	signatures = [signature({ isValid: false })];
	renderSection([]);

	await expect.element(slot('Abrechnung', 'Finanzer')).toHaveTextContent('Ungültig');
});

test('shows the signature of someone who was faster', async () => {
	api.POST.mockImplementation(async () => {
		signatures = [signature()];
		return failed(409, { type: 'SignatureSlotTakenError' });
	});
	renderSection(['FinanceOfficer']);

	await page.getByRole('button', { name: 'Abrechnung als Finanzer unterschreiben' }).click();
	await dialog().getByRole('button', { name: 'Unterschreiben' }).click();

	await expect.element(page.getByText('Hier hat inzwischen schon jemand unterschrieben')).toBeInTheDocument();
	await expect.element(slot('Abrechnung', 'Finanzer')).toHaveTextContent('Erika Fischer');
});

test('Escape only closes the dialog', async () => {
	const defaultPrevented: boolean[] = [];
	const listener = (event: KeyboardEvent) => defaultPrevented.push(event.defaultPrevented);
	renderSection(['FinanceOfficer']);
	await page.getByRole('button', { name: 'Abrechnung als Finanzer unterschreiben' }).click();
	await expect.element(dialog()).toBeInTheDocument();
	window.addEventListener('keydown', listener);

	await userEvent.keyboard('{Escape}');

	await expect.element(dialog()).not.toBeInTheDocument();
	window.removeEventListener('keydown', listener);
	// The panel stays open for handled events
	expect(defaultPrevented).toEqual([true]);
});
