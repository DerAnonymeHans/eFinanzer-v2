import { beforeEach, expect, test, vi, type Mock } from 'vitest';
import { page } from 'vitest/browser';
import { render } from 'vitest-browser-svelte';
import apiClient from '#lib/api/client.js';
import type { PaymentType, ReceiptCorrespondentSuggestion } from '#lib/api/types.js';
import { ok } from '../../../../../test-utils';
import CorrespondentFields, { type CorrespondentInput } from './CorrespondentFields.svelte';

vi.mock('#lib/api/client.js', () => ({
	default: { GET: vi.fn() }
}));
const api = apiClient as unknown as Record<'GET', Mock>;

function suggestion(name: string, values: Partial<ReceiptCorrespondentSuggestion> = {}): ReceiptCorrespondentSuggestion {
	return { name, iban: 'DE89370400440532013000', lastReceiptAt: '2027-01-10', receiptsCount: 1, ...values };
}

const emptyCorrespondent = (): CorrespondentInput => ({ name: '', iban: '', bank: '', addressline1: '', addressline2: '' });

function renderFields(paymentType: PaymentType = 'Bank') {
	const props = $state({
		accountingUnitKey: 'fsr-dit',
		correspondent: emptyCorrespondent(),
		label: 'Empfänger',
		paymentType,
		errors: {},
		onSelect: () => {}
	});
	render(CorrespondentFields, props);
	return props;
}

beforeEach(() => {
	api.GET.mockReset();
	api.GET.mockResolvedValue(
		ok({
			items: [
				suggestion('Getränke Müller', { bank: 'Sparkasse Leipzig', addressline1: 'Hauptstraße 1' }),
				suggestion('Druckerei Schmidt')
			],
			totalCount: 2
		})
	);
});

test('fills in the bank of a chosen suggestion and shows its field', async () => {
	const props = renderFields();
	await expect.element(page.getByLabelText('Bank', { exact: true })).not.toBeInTheDocument();

	await page.getByRole('button', { name: 'Empfänger Getränke Müller übernehmen' }).click();

	await expect.element(page.getByLabelText('Bank', { exact: true })).toHaveValue('Sparkasse Leipzig');
	expect(props.correspondent).toMatchObject({ name: 'Getränke Müller', bank: 'Sparkasse Leipzig' });
});

test('clears the bank when a suggestion without one is chosen', async () => {
	const props = renderFields();

	await page.getByRole('button', { name: 'Empfänger Getränke Müller übernehmen' }).click();
	await page.getByRole('button', { name: 'Empfänger Druckerei Schmidt übernehmen' }).click();

	await expect.element(page.getByLabelText('Bank', { exact: true })).toHaveValue('');
	expect(props.correspondent.bank).toBe('');
});

test('adds the bank field next to the IBAN with the button', async () => {
	renderFields();

	await page.getByRole('button', { name: 'Bank' }).click();

	await expect.element(page.getByLabelText('Bank', { exact: true })).toHaveFocus();
	await expect.element(page.getByRole('button', { name: 'Bank' })).not.toBeInTheDocument();
});
