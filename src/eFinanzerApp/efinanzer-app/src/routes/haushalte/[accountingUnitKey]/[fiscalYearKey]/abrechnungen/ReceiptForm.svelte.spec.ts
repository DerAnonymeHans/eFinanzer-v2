import { afterEach, beforeEach, expect, test, vi, type Mock } from 'vitest';
import { page } from 'vitest/browser';
import { render } from 'vitest-browser-svelte';
import { toast } from 'svelte-sonner';
import apiClient from '#lib/api/client.js';
import type { PaymentType, Receipt, UserAccess } from '#lib/api/types.js';
import { ok, resetApp } from '../../../../../test-utils';
import TestTooltipProvider from '../../../../../TestTooltipProvider.svelte';
import ReceiptForm from './ReceiptForm.svelte';

vi.mock('#lib/api/client.js', () => ({
	default: { GET: vi.fn(), POST: vi.fn(), PUT: vi.fn() }
}));
const api = apiClient as unknown as Record<'GET' | 'POST' | 'PUT', Mock>;

const RENDER_PATH = '/api/manage-receipts/render-receipt-document';
const SIGNATURES_PATH = '/api/manage-receipts/list-receipt-signatures';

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
		files: [{ id: 3, fileName: 'fsr-dit_2027_A1B_Protokoll.pdf', sizeInBytes: 1536 }],
		positions: [
			{ id: 7, description: 'Getränke', comment: null, amount: -15, depositAmount: 4, state: 'Planned', files: [{ id: 5, fileName: 'scan.pdf', sizeInBytes: 2048 }] }
		]
	} as unknown as Receipt;
}

function renderForm(value?: Receipt) {
	render(TestTooltipProvider, {
		component: ReceiptForm,
		componentProps: {
			accountingUnitKey: 'fsr-dit',
			fiscalYearKey: '2027',
			receipt: value,
			budgetPotGroups: [],
			onSaved: () => {}
		}
	});
}

const pdfButton = () => page.getByRole('button', { name: 'PDF', exact: true });
const paymentOrderButton = () => page.getByRole('button', { name: 'Zahlungsanweisung' });

let renderResponse: unknown;
let downloads: string[];

beforeEach(() => {
	resetApp({ administrationRoles: [], accountingUnits: [] } as unknown as UserAccess);
	downloads = [];
	renderResponse = ok(new Blob(['%PDF'], { type: 'application/pdf' }));
	api.GET.mockImplementation(async (path: string) => {
		if (path === RENDER_PATH) return renderResponse;
		return ok(path === SIGNATURES_PATH ? [] : { items: [], totalCount: 0 });
	});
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
	await expect.element(page.getByText('Unterschriften')).not.toBeInTheDocument();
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
			files: [{ id: 5 }]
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

const pdf = (name: string, size = 4) => new File([new Uint8Array(size)], name, { type: 'application/pdf' });
const invoiceInput = (position: number) => page.getByTestId(`Rechnung zu Position ${position} hinzufügen`);
const sentForm = (call: [string, { body: { data: unknown }; bodySerializer: (body: unknown) => FormData }]) =>
	call[1].bodySerializer(call[1].body);

test('uploads one invoice per position, which makes a planned position payable', async () => {
	api.PUT.mockResolvedValue({ response: new Response(null, { status: 204 }) });
	renderForm(receipt('Bank'));

	await expect.element(invoiceInput(1)).not.toBeInTheDocument();
	await page.getByRole('button', { name: 'Rechnung der Position 1 entfernen' }).click();
	await invoiceInput(1).upload(pdf('Neu.pdf'));
	await expect.element(invoiceInput(1)).not.toBeInTheDocument();
	await expect.element(page.getByLabelText('Status der Position 1')).toHaveTextContent('Erwartet');
	await page.getByTestId('Datei hinzufügen').upload([pdf('A.pdf'), pdf('B.pdf')]);
	await page.getByRole('button', { name: 'fsr-dit_2027_A1B_Protokoll.pdf entfernen' }).click();
	await page.getByRole('button', { name: 'Speichern' }).click();

	await expect.poll(() => api.PUT.mock.calls.length).toBe(1);
	const form = sentForm(api.PUT.mock.calls[0] as never);
	const data = JSON.parse(form.get('data') as string);
	const uploadName = (file: { content: string }) => (form.get(file.content) as File).name;
	expect(data.positions).toHaveLength(1);
	expect(data.positions[0].state).toBe('Payable');
	expect(data.positions[0].files.map(uploadName)).toEqual(['Neu.pdf']);
	expect(data.files.map(uploadName)).toEqual(['A.pdf', 'B.pdf']);
});

test('keeps a booked position booked when an invoice is added', async () => {
	const value = receipt('Bank');
	value.positions[0].state = 'Booked';
	value.positions[0].files = [];
	renderForm(value);

	await invoiceInput(1).upload(pdf('Neu.pdf'));

	await expect.element(invoiceInput(1)).not.toBeInTheDocument();
	await expect.element(page.getByLabelText('Status der Position 1')).toHaveTextContent('Gebucht');
});

test('rejects files the API would not accept', async () => {
	renderForm();

	await invoiceInput(1).upload(pdf('leer.pdf', 0));
	await page.getByTestId('Datei hinzufügen').upload(pdf('gross.pdf', 10 * 1024 * 1024 + 1));

	await expect
		.poll(() => (toast.error as Mock).mock.calls)
		.toEqual([['leer.pdf: Die Datei ist leer'], ['gross.pdf: Höchstens 10 MB']]);
	await expect.element(invoiceInput(1)).toBeInTheDocument();
});

test('a position with only an invoice is not dropped', async () => {
	renderForm();

	await invoiceInput(1).upload(pdf('Neu.pdf'));

	await expect.element(invoiceInput(2)).toBeInTheDocument();
	await page.getByRole('button', { name: 'Erstellen' }).click();
	await expect.element(page.getByLabelText('Beschreibung der Position 1')).toHaveAttribute('aria-invalid', 'true');
	expect(api.POST).not.toHaveBeenCalled();
});
