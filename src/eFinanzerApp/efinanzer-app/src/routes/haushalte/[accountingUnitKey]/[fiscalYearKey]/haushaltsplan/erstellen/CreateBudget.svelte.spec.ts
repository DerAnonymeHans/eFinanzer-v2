import { beforeEach, expect, test, vi, type Mock } from 'vitest';
import { page, userEvent } from 'vitest/browser';
import { render } from 'vitest-browser-svelte';
import { toast } from 'svelte-sonner';
import { goto } from '$app/navigation';
import apiClient from '#lib/api/client.js';
import type { Budget, BudgetListItem, UserAccess } from '#lib/api/types.js';
import { confirmState } from '#lib/components/confirm-dialog/confirmDialog.svelte.js';
import { failed, ok, renderAppOverlays, resetApp } from '../../../../../../test-utils';
import CreatePage from './+page.svelte';

vi.mock('#lib/api/client.js', () => ({
	default: { GET: vi.fn(), POST: vi.fn() }
}));
const api = apiClient as unknown as Record<'GET' | 'POST', Mock>;

const fiscalYear = {
	key: '2027',
	name: 'HJ 2027',
	startDate: '2027-01-01',
	endDate: '2027-12-31'
};
const previousFiscalYear = {
	key: '2026',
	name: 'HJ 2026',
	startDate: '2026-01-01',
	endDate: '2026-12-31'
};
const financeOfficer: UserAccess = {
	administrationRoles: [],
	accountingUnits: [
		{
			key: 'fsr-dit',
			name: 'FSR DIT',
			accountingUnitRoles: ['FinanceOfficer'],
			manageBudgets: true,
			fiscalYears: [fiscalYear, previousFiscalYear]
		}
	]
};

function listItem(fiscalYearKey: string, key: string, title: string | null): BudgetListItem {
	return {
		key,
		accountingUnitKey: 'fsr-dit',
		fiscalYearKey,
		title,
		creatorId: 'mmuster',
		createdAt: '2026-11-01T10:00:00Z',
		expectedAmount: 700
	};
}

const budgetsByFiscalYear: Record<string, BudgetListItem[]> = {
	'2027': [listItem('2027', 'HP', 'Haushaltsplan 2027')],
	'2026': [listItem('2026', 'HP26', null), listItem('2026', 'N1', 'Nachtrag')]
};

function template(fiscalYearKey: string, key: string): Budget {
	return {
		...listItem(fiscalYearKey, key, 'Vorlage'),
		description: 'Beschlossen im StuRa',
		validFrom: '2026-01-01',
		groups: [
			{
				key: 'G0000',
				pots: [
					{
						key: 'BUER',
						name: 'Büro',
						expenditureAmount: 200,
						isDefault: false,
						plannedBalance: -50,
						payableBalance: 0,
						completedBalance: 0
					}
				]
			},
			{
				key: 'VER',
				name: 'Veranstaltungen',
				pots: [
					{
						key: 'SOMM',
						name: 'Sommerfest',
						expenditureAmount: 500,
						isDefault: true,
						plannedBalance: 0,
						payableBalance: 0,
						completedBalance: 0
					}
				]
			}
		]
	};
}
const treasurer: UserAccess = {
	administrationRoles: [],
	accountingUnits: [
		{
			key: 'fsr-dit',
			name: 'FSR DIT',
			accountingUnitRoles: ['Treasurer'],
			manageBudgets: false,
			fiscalYears: [fiscalYear]
		}
	]
};
const params = { accountingUnitKey: 'fsr-dit', fiscalYearKey: '2027' };

beforeEach(async () => {
	resetApp(financeOfficer);
	toast.dismiss();
	vi.mocked(goto).mockClear();
	confirmState.open = false;
	api.POST.mockReset();
	api.GET.mockImplementation((path: string, options: { params: { query: Record<string, string> } }) => {
		const query = options.params.query;
		if (path === '/api/manage-budgets/list-budgets') {
			const items = budgetsByFiscalYear[query.FiscalYearKey] ?? [];
			return Promise.resolve(ok({ items, totalCount: items.length }));
		}
		if (path === '/api/manage-budgets/get-budget') return Promise.resolve(ok(template(query.fiscalYearKey, query.key)));
		return Promise.resolve(failed(404));
	});
	await page.viewport(1280, 800);
});

async function fillBudget() {
	await userEvent.type(page.getByLabelText('Schlüssel', { exact: true }), 'HP2027');
	await userEvent.type(page.getByLabelText('Gesamtbetrag'), '700');
	// The first pot has no group
	await userEvent.type(page.getByLabelText('Schlüssel von Topf 1', { exact: true }), 'BUER');
	await userEvent.type(page.getByLabelText('Name von Topf 1', { exact: true }), 'Büro');
	await userEvent.type(page.getByLabelText('Ausgaben von Topf 1', { exact: true }), '100');

	await page.getByRole('button', { name: 'Gruppe hinzufügen', exact: true }).click();
	await userEvent.fill(page.getByLabelText('Schlüssel der Gruppe 1'), 'VER');
	await userEvent.type(page.getByLabelText('Name der Gruppe 1'), 'Veranstaltungen');
	await userEvent.type(page.getByLabelText('Schlüssel von Topf 1 der Gruppe 1'), 'SOMM');
	await userEvent.type(page.getByLabelText('Name von Topf 1 der Gruppe 1'), 'Sommerfest');
	await userEvent.type(page.getByLabelText('Ausgaben von Topf 1 der Gruppe 1'), '400');
	await page.getByRole('button', { name: 'Topf zur Gruppe 1 hinzufügen' }).click();
	await userEvent.type(page.getByLabelText('Schlüssel von Topf 2 der Gruppe 1'), 'WEIH');
	await userEvent.type(page.getByLabelText('Ausgaben von Topf 2 der Gruppe 1'), '200');
}

test('creates the budget and opens it', async () => {
	renderAppOverlays();
	api.POST.mockResolvedValue(ok(undefined, 201));
	render(CreatePage, { params } as never);

	await fillBudget();
	await page.getByRole('button', { name: 'Erstellen' }).click();

	await expect.poll(() => api.POST.mock.calls.length).toBe(1);
	const [path, { body }] = api.POST.mock.calls[0];
	expect(path).toBe('/api/manage-budgets/create-budget');
	expect(body).toMatchObject({
		accountingUnitKey: 'fsr-dit',
		fiscalYearKey: '2027',
		key: 'HP2027',
		title: null,
		validFrom: null,
		expectedAmount: 700,
		groups: [
			{
				key: 'G0000',
				name: null,
				pots: [{ key: 'BUER', name: 'Büro', expenditure: 100 }]
			},
			{
				key: 'VER',
				name: 'Veranstaltungen',
				pots: [
					{ key: 'SOMM', name: 'Sommerfest', expenditure: 400 },
					{ key: 'WEIH', name: null, expenditure: 200 }
				]
			}
		]
	});
	await expect.element(page.getByText('Haushaltsplan HP2027 wurde erstellt')).toBeInTheDocument();
	expect(goto).toHaveBeenCalledWith('/haushalte/fsr-dit/2027/haushaltsplan/HP2027');
});

test('does not send a budget whose pots do not add up to the total', async () => {
	render(CreatePage, { params } as never);

	await fillBudget();
	await userEvent.clear(page.getByLabelText('Gesamtbetrag'));
	await userEvent.type(page.getByLabelText('Gesamtbetrag'), '800');
	await page.getByRole('button', { name: 'Erstellen' }).click();

	await expect.element(page.getByText('Muss der Summe der Töpfe entsprechen (700,00 €)')).toBeInTheDocument();
	expect(api.POST).not.toHaveBeenCalled();
});

test('shows a taken key at the key', async () => {
	api.POST.mockResolvedValue(failed(409, { type: 'BudgetAlreadyExistsError' }));
	render(CreatePage, { params } as never);

	await fillBudget();
	await page.getByRole('button', { name: 'Erstellen' }).click();

	await expect.element(page.getByText('Dieser Schlüssel ist bereits vergeben')).toBeInTheDocument();
});

test('is only shown to users who may manage budgets', async () => {
	resetApp(treasurer);
	render(CreatePage, { params } as never);

	await expect.element(page.getByText('Kein Zugriff')).toBeInTheDocument();
});

test('fills in everything but key, title and start date from a template of the same Haushaltsjahr', async () => {
	renderAppOverlays();
	render(CreatePage, { params } as never);
	await userEvent.type(page.getByLabelText('Titel'), 'Nachtrag 1');

	await page.getByRole('button', { name: /Haushaltsplan 2027/ }).click();
	await page.getByRole('button', { name: 'Als Vorlage nutzen' }).click();

	await expect.element(page.getByLabelText('Beschreibung (optional)')).toHaveValue('Beschlossen im StuRa');
	await expect.element(page.getByLabelText('Gesamtbetrag')).toHaveValue('700,00');
	await expect.element(page.getByLabelText('Name der Gruppe 1')).toHaveValue('Veranstaltungen');
	await expect.element(page.getByLabelText('Name von Topf 1', { exact: true })).toHaveValue('Büro');
	await expect.element(page.getByLabelText('Ausgaben von Topf 1 der Gruppe 1')).toHaveValue('500,00');
	// The pots exist in this Haushaltsjahr, so they are continued with their keys
	await expect.element(page.getByLabelText('Schlüssel von Topf 1 der Gruppe 1')).toHaveAttribute('readonly');
	await expect.element(page.getByLabelText('Schlüssel', { exact: true })).toHaveValue('');
	await expect.element(page.getByLabelText('Titel')).toHaveValue('Nachtrag 1');
	await expect.element(page.getByLabelText('Gültig ab')).toHaveValue('');
});

test('keeps the pot keys of a template of another Haushaltsjahr editable', async () => {
	render(CreatePage, { params } as never);

	await page.getByLabelText('Haushaltsjahr').click();
	await page.getByRole('option', { name: 'HJ 2026' }).click();
	await page.getByRole('button', { name: 'Nachtrag' }).click();
	await page.getByRole('button', { name: 'Als Vorlage nutzen' }).click();

	const key = page.getByLabelText('Schlüssel von Topf 1 der Gruppe 1');
	await expect.element(key).toHaveValue('SOMM');
	await expect.element(key).not.toHaveAttribute('readonly');
	expect(api.GET).toHaveBeenCalledWith('/api/manage-budgets/get-budget', {
		params: {
			query: { accountingUnitKey: 'fsr-dit', fiscalYearKey: '2026', key: 'N1' }
		}
	});
});

test('asks before a template replaces entered pots', async () => {
	renderAppOverlays();
	render(CreatePage, { params } as never);
	await userEvent.type(page.getByLabelText('Name von Topf 1', { exact: true }), 'Druckkosten');

	await page.getByRole('button', { name: /Haushaltsplan 2027/ }).click();
	await page.getByRole('button', { name: 'Als Vorlage nutzen' }).click();
	await expect.element(page.getByRole('alertdialog')).toHaveTextContent('als Vorlage nutzen?');
	await expect.element(page.getByLabelText('Name von Topf 1', { exact: true })).toHaveValue('Druckkosten');

	await page.getByRole('button', { name: 'Ersetzen' }).click();
	await expect.element(page.getByLabelText('Name von Topf 1', { exact: true })).toHaveValue('Büro');
});

test('compares the new budget with existing ones', async () => {
	render(CreatePage, { params } as never);

	await page.getByRole('button', { name: 'Vergleichen' }).click();
	const popup = page.getByRole('dialog');
	await popup.getByLabelText('Haushaltsjahr').click();
	await page.getByRole('option', { name: 'HJ 2026' }).click();
	await popup.getByRole('button', { name: 'Nachtrag' }).click();

	// Budgets of another Haushaltsjahr are labeled with it
	await expect.element(page.getByText('Vorlage (HJ 2026)')).toBeInTheDocument();
	await expect.element(page.getByText('Ist-Stand Geplant')).toBeInTheDocument();
	// Its pots are shown next to the new budget, which does not have them
	const summerParty = page.getByRole('row').filter({ hasText: 'Sommerfest' });
	await expect.element(summerParty).toHaveTextContent('500,00 €');
	await expect.element(summerParty).toHaveTextContent('nicht enthalten');

	// A compared budget can't be added again
	await page.getByRole('button', { name: 'Vergleichen' }).click();
	await expect.element(page.getByRole('dialog').getByRole('button', { name: 'Nachtrag' })).toBeDisabled();
	await userEvent.keyboard('{Escape}');

	await page.getByRole('button', { name: 'Vergleich mit Vorlage (HJ 2026) entfernen' }).click();
	await expect.element(page.getByText('Vorlage (HJ 2026)')).not.toBeInTheDocument();
	await expect.element(page.getByText('Sommerfest')).not.toBeInTheDocument();
});
