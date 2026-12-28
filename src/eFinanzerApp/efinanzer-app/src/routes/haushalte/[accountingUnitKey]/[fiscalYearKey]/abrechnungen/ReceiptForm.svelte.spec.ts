import { afterEach, beforeEach, expect, test, vi, type Mock } from 'vitest';
import { page } from 'vitest/browser';
import { render } from 'vitest-browser-svelte';
import { toast } from 'svelte-sonner';
import apiClient from '#lib/api/client.js';
import type { PaymentType, Receipt } from '#lib/api/types.js';
import { ok } from '../../../../../test-utils';
import ReceiptForm from './ReceiptForm.svelte';

vi.mock('#lib/api/client.js', () => ({
	default: { GET: vi.fn(), POST: vi.fn(), PUT: vi.fn() }
}));
const api = apiClient as unknown as Record<'GET' | 'POST' | 'PUT', Mock>;

const RENDER_PATH = '/api/manage-receipts/render-receipt-document';

function receipt(paymentType: PaymentType): Receipt {
	return {
		accountingUnitKey: 'fsr-dit',
		fiscalYearKey: '2027',
		number: 'A1B',
		receiptAt: '2027-01-10',
		bookedAt: null,
		purpose: 'Sommerfest',
		comment: null,
		approvalComment: null,
		needsApproval: false,
		paymentType,
		type: 'Standard',
		budgetPot: { key: '1.1', name: 'Feste' },
		correspondent: null,
		updatedAt: '2027-01-11T10:00:00.123456+00:00',
		files: [{ id: 3, fileName: 'fsr-dit_2027_A1B_Protokoll.pdf' }],
		positions: [
			{ id: 7, description: 'Getränke', comment: null, amount: -15, depositAmount: 4, state: 'Planned', files: [{ id: 5 }, { id: 6 }] }
		]
	} as unknown as Receipt;
}

function renderForm(value?: Receipt) {
	render(ReceiptForm, {
		accountingUnitKey: 'fsr-dit',
		fiscalYearKey: '2027',
		receipt: value,
		budgetPotGroups: [],
		onSaved: () => {}
	});
}

const pdfButton = () => page.getByRole('button', { name: 'PDF', exact: true });
const paymentOrderButton = () => page.getByRole('button', { name: 'Zahlungsanweisung' });

let renderResponse: unknown;
let downloads: string[];

beforeEach(() => {
	downloads = [];
	renderResponse = ok(new Blob(['%PDF'], { type: 'application/pdf' }));
	api.GET.mockImplementation(async (path: string) =>
		path === RENDER_PATH ? renderResponse : ok({ items: [], totalCount: 0 })
	);
	vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
		downloads.push(this.download);
	});
	vi.spyOn(toast, 'error');
	vi.spyOn(toast, 'warning');
});

afterEach(() => vi.restoreAllMocks());

test('downloads the PDF of a bank receipt, which has no Zahlungsanweisung', async () => {
	renderForm(receipt('Bank'));
	await expect.element(paymentOrderButton()).not.toBeInTheDocument();
	await expect.element(page.getByRole('button', { name: 'Abbrechen' })).not.toBeInTheDocument();

	await pdfButton().click();

	await expect.poll(() => downloads).toEqual(['Abrechnung-fsr-dit-2027-A1B.pdf']);
	expect(api.GET).toHaveBeenCalledWith(RENDER_PATH, {
		params: {
			query: { accountingUnitKey: 'fsr-dit', fiscalYearKey: '2027', number: 'A1B', documentType: 'Receipt' }
		},
		parseAs: 'blob'
	});
	expect(toast.warning).not.toHaveBeenCalled();
});

test('downloads the Zahlungsanweisung of a cash receipt', async () => {
	renderForm(receipt('Cash'));

	await paymentOrderButton().click();

	await expect.poll(() => downloads).toEqual(['Zahlungsanweisung-fsr-dit-2027-A1B.pdf']);
	expect(api.GET.mock.calls.find(([path]) => path === RENDER_PATH)?.[1].params.query.documentType).toBe(
		'CashPaymentOrder'
	);
});

test('warns that unsaved changes are missing in the PDF', async () => {
	renderForm(receipt('Bank'));
	await page.getByLabelText('Verwendungszweck').fill('Winterfest');

	await pdfButton().click();

	await expect.poll(() => (toast.warning as Mock).mock.calls.length).toBe(1);
	expect(downloads).toHaveLength(1);
});

test('tells that the template is missing', async () => {
	renderResponse = {
		response: new Response(null, { status: 404 }),
		error: { type: 'NotFoundError', entity: 'ReceiptTemplate' }
	};
	renderForm(receipt('Cash'));

	await paymentOrderButton().click();

	await expect
		.poll(() => (toast.error as Mock).mock.calls)
		.toEqual([['PDF konnte nicht erstellt werden: Für dieses Dokument ist keine Vorlage hinterlegt']]);
	expect(downloads).toEqual([]);
});

test('offers no documents for a new receipt', async () => {
	renderForm();

	await expect.element(page.getByRole('button', { name: 'Erstellen' })).toBeInTheDocument();
	await expect.element(pdfButton()).not.toBeInTheDocument();
	await expect.element(paymentOrderButton()).not.toBeInTheDocument();
});

test('still sends the ids of the positions and files when saving', async () => {
	api.PUT.mockResolvedValue({ response: new Response(null, { status: 204 }) });
	renderForm(receipt('Bank'));

	await page.getByRole('button', { name: 'Speichern' }).click();

	await expect.poll(() => api.PUT.mock.calls.length).toBe(1);
	const { data } = api.PUT.mock.calls[0][1].body;
	expect(data.positions).toEqual([
		{
			id: 7,
			description: 'Getränke',
			comment: null,
			amount: -15,
			depositAmount: 4,
			state: 'Planned',
			files: [{ id: 5 }, { id: 6 }]
		}
	]);
	expect(data.files).toEqual([{ id: 3 }]);
	expect(data.updatedAt).toBe('2027-01-11T10:00:00.123456+00:00');
});

test('tells that the receipt was changed by someone else', async () => {
	api.PUT.mockResolvedValue({ response: new Response(null, { status: 409 }) });
	renderForm(receipt('Bank'));

	await page.getByRole('button', { name: 'Speichern' }).click();

	await expect.poll(() => (toast.error as Mock).mock.calls[0]?.[0]).toContain('inzwischen von jemand anderem geändert');
});
