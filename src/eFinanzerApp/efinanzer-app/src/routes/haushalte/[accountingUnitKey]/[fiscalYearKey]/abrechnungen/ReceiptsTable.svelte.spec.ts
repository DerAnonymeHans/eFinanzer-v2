import { afterEach, beforeEach, expect, test, vi, type Mock } from 'vitest';
import { page } from 'vitest/browser';
import { render } from 'vitest-browser-svelte';
import { unzipSync } from 'fflate';
import { toast } from 'svelte-sonner';
import apiClient from '#lib/api/client.js';
import type { PaymentType, ReceiptListItem } from '#lib/api/types.js';
import { failed, ok } from '../../../../../test-utils';
import ReceiptsTable, { type ReceiptColumn } from './ReceiptsTable.svelte';

vi.mock('#lib/api/client.js', () => ({
	default: { GET: vi.fn(), DELETE: vi.fn() }
}));
const api = apiClient as unknown as Record<'GET' | 'DELETE', Mock>;

// The table is rendered outside of a SvelteKit app
vi.mock('$app/state', () => ({ page: { url: new URL('http://localhost/haushalte/fsr-dit/2027/abrechnungen') } }));
vi.mock('#lib/navigation/replace-url-params.js', () => ({ replaceUrlParams: vi.fn() }));

const RENDER_PATH = '/api/manage-receipts/render-receipt-document';

function receipt(number: string, paymentType: PaymentType) {
	return {
		number,
		receiptAt: '2027-01-10',
		purpose: `Zweck ${number}`,
		type: 'Standard',
		paymentType,
		state: 'Booked'
	} as unknown as ReceiptListItem;
}

let receipts: ReceiptListItem[];
/** Numbers of the receipts whose document can't be rendered */
let broken: string[];
let downloads: { name: string; url: string }[];

beforeEach(() => {
	receipts = [receipt('A1', 'Bank'), receipt('B2', 'Cash'), receipt('C3', 'Cash')];
	broken = [];
	downloads = [];
	api.GET.mockImplementation(async (path: string, options) => {
		if (path !== RENDER_PATH) return ok({ items: receipts, totalCount: receipts.length });
		const { number, documentType } = options.params.query;
		if (broken.includes(number)) return failed(422, { type: 'TypstCompilationError' });
		return ok(new Blob([`${documentType} ${number}`]));
	});
	vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
		downloads.push({ name: this.download, url: this.href });
	});
	vi.spyOn(toast, 'error');
});

afterEach(() => vi.restoreAllMocks());

function renderTable(columns: ReceiptColumn[] = ['number', 'purpose']) {
	const props = $state({
		accountingUnitKey: 'fsr-dit',
		fiscalYearKey: '2027',
		columns,
		version: 0,
		onSelect: () => {},
		onDeleted: () => {}
	});
	render(ReceiptsTable, props);
	return props;
}

const select = (number: string) => page.getByRole('checkbox', { name: `Abrechnung ${number} auswählen` }).click();
const pdfButton = () => page.getByRole('button', { name: 'PDF', exact: true });
const paymentOrderButton = () => page.getByRole('button', { name: 'Zahlungsanweisung' });

/** File names and contents of the downloaded ZIP file */
async function readZip(url: string) {
	const files = unzipSync(new Uint8Array(await (await fetch(url)).arrayBuffer()));
	return Object.fromEntries(Object.entries(files).map(([name, content]) => [name, new TextDecoder().decode(content)]));
}

test('downloads a single selected receipt as a PDF', async () => {
	renderTable();
	await select('A1');
	await expect.element(page.getByText('1 ausgewählt')).toBeInTheDocument();
	await expect.element(paymentOrderButton()).not.toBeInTheDocument();

	await pdfButton().click();

	await expect.poll(() => downloads.map(({ name }) => name)).toEqual(['Abrechnung-fsr-dit-2027-A1.pdf']);
});

test('downloads several selected receipts as one ZIP file', async () => {
	renderTable();
	await select('A1');
	await select('B2');

	await pdfButton().click();

	await expect.poll(() => downloads.map(({ name }) => name)).toEqual(['Abrechnungen-fsr-dit-2027.zip']);
	expect(await readZip(downloads[0].url)).toEqual({
		'Abrechnung-fsr-dit-2027-A1.pdf': 'Receipt A1',
		'Abrechnung-fsr-dit-2027-B2.pdf': 'Receipt B2'
	});
});

test('downloads the Zahlungsanweisungen of the cash receipts only', async () => {
	renderTable();
	for (const number of ['A1', 'B2', 'C3']) await select(number);

	await paymentOrderButton().click();

	await expect.poll(() => downloads.map(({ name }) => name)).toEqual(['Zahlungsanweisungen-fsr-dit-2027.zip']);
	expect(await readZip(downloads[0].url)).toEqual({
		'Zahlungsanweisung-fsr-dit-2027-B2.pdf': 'CashPaymentOrder B2',
		'Zahlungsanweisung-fsr-dit-2027-C3.pdf': 'CashPaymentOrder C3'
	});
});

test('downloads the other receipts if one cannot be rendered', async () => {
	broken = ['B2'];
	renderTable();
	for (const number of ['A1', 'B2', 'C3']) await select(number);

	await pdfButton().click();

	await expect.poll(() => downloads).toHaveLength(1);
	expect(Object.keys(await readZip(downloads[0].url)).sort()).toEqual([
		'Abrechnung-fsr-dit-2027-A1.pdf',
		'Abrechnung-fsr-dit-2027-C3.pdf'
	]);
	expect(toast.error).toHaveBeenCalledWith(
		'1 von 3 PDFs konnten nicht erstellt werden (B2): Die Vorlage ist fehlerhaft'
	);
});

test('notices when a selected receipt became a cash receipt', async () => {
	const props = renderTable();
	await select('A1');
	await expect.element(paymentOrderButton()).not.toBeInTheDocument();

	receipts = [receipt('A1', 'Cash')];
	props.version++;

	await expect.element(paymentOrderButton()).toBeInTheDocument();
});

test('counts the signatures and lists the missing ones', async () => {
	const slots = (...signed: boolean[]) =>
		[
			{ documentType: 'Receipt', signatureType: 'finance-officer' },
			{ documentType: 'Receipt', signatureType: 'second-finance-authorized-user' }
		].map((slot, index) => ({ ...slot, isSigned: signed[index] }));
	receipts = [
		{ ...receipt('A1', 'Bank'), signatureSlots: slots(true, false) } as ReceiptListItem,
		{ ...receipt('B2', 'Bank'), signatureSlots: slots(true, true) } as ReceiptListItem
	];
	renderTable(['number', 'signatures']);

	const incomplete = page.getByText('1/2');
	await expect.element(incomplete).toHaveAttribute('title', expect.stringContaining('Abrechnung: Zweiter Finanz'));
	await expect.element(incomplete).toHaveClass('text-destructive');
	await expect.element(page.getByText('2/2')).not.toHaveClass('text-destructive');
});
