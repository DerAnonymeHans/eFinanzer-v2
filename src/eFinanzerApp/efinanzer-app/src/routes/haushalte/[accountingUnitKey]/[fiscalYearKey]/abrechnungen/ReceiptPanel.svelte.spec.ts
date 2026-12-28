import { afterEach, beforeEach, expect, test, vi, type Mock } from 'vitest';
import { page, userEvent } from 'vitest/browser';
import { render } from 'vitest-browser-svelte';
import apiClient from '#lib/api/client.js';
import type { UserAccess } from '#lib/api/types.js';
import { ok, resetApp } from '../../../../../test-utils';
import TestTooltipProvider from '../../../../../TestTooltipProvider.svelte';
// The panels are placed by the styles
import '../../../../layout.css';
import ReceiptPanel from './ReceiptPanel.svelte';

vi.mock('#lib/api/client.js', () => ({
	default: { GET: vi.fn(), POST: vi.fn(), PUT: vi.fn() }
}));
const get = apiClient.GET as unknown as Mock;

const FILE_PATH = '/api/manage-receipts/get-receipt-file';
const receipt = {
	accountingUnitKey: 'fsr-dit',
	fiscalYearKey: '2027',
	number: 'A1B',
	receiptAt: '2027-01-10',
	purpose: 'Sommerfest',
	needsApproval: false,
	paymentType: 'Bank',
	type: 'Standard',
	budgetPot: { key: '1.1', name: 'Feste' },
	correspondent: null,
	updatedAt: '2027-01-11T10:00:00.123456+00:00',
	files: [{ id: 5, fileName: 'Foto.png', sizeInBytes: 1536 }],
	positions: [
		{ id: 7, description: 'Getränke', amount: -15, depositAmount: 4, state: 'Payable', files: [{ id: 5, fileName: 'scan.pdf', sizeInBytes: 2048 }] }
	]
};

let fileResponse: () => unknown;
let downloads: string[];

beforeEach(async () => {
	resetApp({ administrationRoles: [], accountingUnits: [] } as unknown as UserAccess);
	await page.viewport(1440, 900);
	downloads = [];
	fileResponse = () => ({
		data: new Blob(['%PDF']),
		// Without a Content-Disposition header, browsers hide it from other origins
		response: new Response()
	});
	get.mockImplementation(async (path: string) => {
		if (path === FILE_PATH) return fileResponse();
		if (path === '/api/manage-receipts/list-receipt-signatures') return ok([]);
		return ok(path === '/api/manage-receipts/get-receipt' ? receipt : { items: [], totalCount: 0 });
	});
	vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
		downloads.push(this.download);
	});
});

afterEach(() => vi.restoreAllMocks());

function renderPanel() {
	render(TestTooltipProvider, {
		component: ReceiptPanel,
		componentProps: {
			open: true,
			accountingUnitKey: 'fsr-dit',
			fiscalYearKey: '2027',
			number: 'A1B',
			budgetPotGroups: [],
			version: 0,
			onSaved: () => {}
		}
	});
}

const invoice = () => page.getByRole('button', { name: 'scan.pdf öffnen' });
const viewer = (name = 'scan.pdf') => page.getByRole('dialog', { name });
const receiptPanel = () => page.getByLabelText('Verwendungszweck');

test('a click opens the file left of the receipt instead of downloading it', async () => {
	renderPanel();
	await invoice().click();

	await expect.element(viewer()).toBeInTheDocument();
	expect(downloads).toEqual([]);
	await expect
		.poll(() => {
			const receiptDialog = receiptPanel().element().closest('[role=dialog]')!;
			// Slightly underneath the receipt, so there is no gap
			return Math.round(viewer().element().getBoundingClientRect().right - receiptDialog.getBoundingClientRect().left);
		})
		.toBe(1);

	await page.getByRole('button', { name: 'Datei herunterladen' }).click();
	expect(downloads).toEqual(['fsr-dit_2027_A1B_Rechnung_Getraenke.pdf']);
});

test('shows a PDF without the toolbar of the browser', async () => {
	vi.spyOn(navigator, 'pdfViewerEnabled', 'get').mockReturnValue(true);
	renderPanel();
	await invoice().click();

	await expect.poll(() => document.querySelector('iframe')?.src).toMatch(/^blob:.*#toolbar=0$/);
});

test('shift + click downloads the file, which the tooltip tells', async () => {
	renderPanel();
	await invoice().hover();
	await expect.element(page.getByText('Umschalt + Klick zum Herunterladen')).toBeInTheDocument();

	await invoice().click({ modifiers: ['Shift'] });

	await expect.poll(() => downloads).toEqual(['fsr-dit_2027_A1B_Rechnung_Getraenke.pdf']);
	await expect.element(viewer()).not.toBeInTheDocument();
});

test('a tap on a small screen downloads the file', async () => {
	await page.viewport(400, 800);
	renderPanel();

	await page.getByRole('button', { name: 'scan.pdf herunterladen' }).click();

	await expect.poll(() => downloads).toEqual(['fsr-dit_2027_A1B_Rechnung_Getraenke.pdf']);
	await expect.element(viewer()).not.toBeInTheDocument();
});

test('Escape closes the file first and then the receipt', async () => {
	renderPanel();
	await invoice().click();
	await expect.element(viewer()).toBeInTheDocument();

	await userEvent.keyboard('{Escape}');
	await expect.element(viewer()).not.toBeInTheDocument();
	await expect.element(receiptPanel()).toBeInTheDocument();

	await userEvent.keyboard('{Escape}');
	await expect.element(receiptPanel()).not.toBeInTheDocument();
});

test('removing the shown file closes it, removing another one does not', async () => {
	renderPanel();
	await invoice().click();
	await page.getByRole('button', { name: 'Foto.png entfernen' }).click();
	await expect.element(page.getByRole('button', { name: 'Foto.png öffnen' })).not.toBeInTheDocument();
	await expect.element(viewer()).toBeInTheDocument();

	await page.getByRole('button', { name: 'Rechnung der Position 1 entfernen' }).click();
	await expect.element(viewer()).not.toBeInTheDocument();
});

test('shows a new file without the API', async () => {
	renderPanel();
	const upload = new File([new Uint8Array(4)], 'Neu.png', { type: 'image/png' });
	await page.getByTestId('Datei hinzufügen').upload(upload);

	await page.getByRole('button', { name: 'Neu.png öffnen' }).click();

	await expect.element(viewer('Neu.png').getByRole('img')).toBeInTheDocument();
	expect(get.mock.calls.filter(([path]) => path === FILE_PATH)).toEqual([]);
});

test('a file that could not be loaded can be loaded again', async () => {
	const success = fileResponse;
	fileResponse = () => ({ response: new Response(null, { status: 500 }) });
	renderPanel();
	await invoice().click();
	await expect.element(page.getByText('Die Datei konnte nicht geladen werden (HTTP 500)')).toBeInTheDocument();

	fileResponse = success;
	await page.getByRole('button', { name: 'Erneut versuchen' }).click();

	await expect.element(page.getByRole('button', { name: 'Datei herunterladen' })).toBeEnabled();
});
