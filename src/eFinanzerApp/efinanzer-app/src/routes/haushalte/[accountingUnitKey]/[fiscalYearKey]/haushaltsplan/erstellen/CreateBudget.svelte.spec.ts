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

// The page is rendered outside of a SvelteKit app, so the current page is set by the tests
const appState = vi.hoisted(() => ({
	page: {
		url: new URL('http://localhost/haushalte/fsr-dit/2027/haushaltsplan/erstellen')
	}
}));
vi.mock('$app/state', () => appState);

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
		totalIncome: 700,
		totalExpenditure: 700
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
		incomeGroups: [
			{
				key: 'G0000',
				pots: [
					{ key: 'Ueber', name: 'Übertrag', amount: 0, plannedBalance: 0, payableBalance: 0, completedBalance: 0 },
					{
						key: 'HRate',
						name: 'Haushaltsrate',
						amount: 700,
						plannedBalance: 350,
						payableBalance: 350,
						completedBalance: 350
					}
				]
			}
		],
		expenditureGroups: [
			{
				key: 'G0000',
				pots: [
					{
						key: 'BUER',
						name: 'Büro',
						amount: 200,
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
						amount: 500,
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
	appState.page.url = new URL('http://localhost/haushalte/fsr-dit/2027/haushaltsplan/erstellen');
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

/** The tables of both sides have the same buttons */
const expenditure = page.getByRole('region', { name: 'Ausgaben' });

async function fillBudget() {
	await userEvent.type(page.getByLabelText('Schlüssel', { exact: true }), 'HP2027');
	// The income pots every budget has are there already
	await userEvent.type(page.getByLabelText('Betrag von Einnahme 2'), '700');
	// The first pot has no group
	await userEvent.type(page.getByLabelText('Schlüssel von Ausgabe 1', { exact: true }), 'BUER');
	await userEvent.type(page.getByLabelText('Name von Ausgabe 1', { exact: true }), 'Büro');
	await userEvent.type(page.getByLabelText('Betrag von Ausgabe 1', { exact: true }), '100');

	await expenditure.getByRole('button', { name: 'Gruppe hinzufügen', exact: true }).click();
	await userEvent.fill(page.getByLabelText('Schlüssel der Gruppe 1'), 'VER');
	await userEvent.type(page.getByLabelText('Name der Gruppe 1'), 'Veranstaltungen');
	await userEvent.type(page.getByLabelText('Schlüssel von Ausgabe 1 der Gruppe 1'), 'SOMM');
	await userEvent.type(page.getByLabelText('Name von Ausgabe 1 der Gruppe 1'), 'Sommerfest');
	await userEvent.type(page.getByLabelText('Betrag von Ausgabe 1 der Gruppe 1'), '400');
	await page.getByRole('button', { name: 'Ausgabe zur Gruppe 1 hinzufügen' }).click();
	await userEvent.type(page.getByLabelText('Schlüssel von Ausgabe 2 der Gruppe 1'), 'WEIH');
	await userEvent.type(page.getByLabelText('Betrag von Ausgabe 2 der Gruppe 1'), '200');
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
		incomeGroups: [
			{
				key: 'G0000',
				name: null,
				pots: [
					{ key: 'Ueber', name: 'Übertrag', amount: 0 },
					{ key: 'HRate', name: 'Haushaltsrate', amount: 700 }
				]
			}
		],
		expenditureGroups: [
			{
				key: 'G0000',
				name: null,
				pots: [{ key: 'BUER', name: 'Büro', amount: 100 }]
			},
			{
				key: 'VER',
				name: 'Veranstaltungen',
				pots: [
					{ key: 'SOMM', name: 'Sommerfest', amount: 400 },
					{ key: 'WEIH', name: null, amount: 200 }
				]
			}
		]
	});
	await expect.element(page.getByText('Haushaltsplan HP2027 wurde erstellt')).toBeInTheDocument();
	expect(goto).toHaveBeenCalledWith('/haushalte/fsr-dit/2027/haushaltsplan/HP2027');
});

test('shows the difference of income and expenditure, but saves the unbalanced budget as draft', async () => {
	api.POST.mockResolvedValue(ok(undefined, 201));
	render(CreatePage, { params } as never);

	await fillBudget();
	await expect.element(page.getByTestId('budget-balance')).toHaveTextContent('0,00 €');
	await expect.element(page.getByText(/müssen gleich hoch sein/)).not.toBeInTheDocument();

	await userEvent.fill(page.getByLabelText('Betrag von Einnahme 2'), '800');
	await expect.element(page.getByTestId('budget-income-sum')).toHaveTextContent('800,00 €');
	await expect.element(page.getByTestId('budget-expenditure-sum')).toHaveTextContent('700,00 €');
	await expect.element(page.getByTestId('budget-balance')).toHaveTextContent('+100,00 €');
	await expect.element(page.getByText(/müssen gleich hoch sein/)).toBeInTheDocument();

	await page.getByRole('button', { name: 'Erstellen' }).click();
	await expect.poll(() => api.POST.mock.calls.length).toBe(1);
});

test('resolves the difference of income and expenditure by adjusting a chosen pot', async () => {
	renderAppOverlays();
	render(CreatePage, { params } as never);

	await fillBudget();
	await userEvent.fill(page.getByLabelText('Betrag von Einnahme 2'), '800');
	await page.getByRole('button', { name: 'Differenz lösen' }).click();

	const dialog = page.getByRole('dialog');
	await expect.element(dialog.getByRole('button', { name: 'Betrag anpassen' })).toBeDisabled();
	await dialog.getByLabelText('Topf').click();
	// Pots of both sides are offered, the surplus of income is added to the chosen expenditure
	await expect.element(page.getByRole('option', { name: 'T-HRate (Haushaltsrate)' })).toBeInTheDocument();
	await page.getByRole('option', { name: 'T-BUER (Büro)' }).click();
	await expect.element(dialog).toHaveTextContent('Neuer Betrag: 200,00 €');
	await dialog.getByRole('button', { name: 'Betrag anpassen' }).click();

	await expect.element(page.getByLabelText('Betrag von Ausgabe 1', { exact: true })).toHaveValue('200,00');
	await expect.element(page.getByTestId('budget-balance')).toHaveTextContent('0,00 €');
	await expect.element(page.getByRole('button', { name: 'Differenz lösen' })).not.toBeInTheDocument();
});

test('adds further income next to the fixed pots, which can not be removed', async () => {
	api.POST.mockResolvedValue(ok(undefined, 201));
	render(CreatePage, { params } as never);

	await fillBudget();
	// The fixed pots show the badge of their receipt type instead of a key
	await expect.element(page.getByLabelText('Schlüssel von Einnahme 1', { exact: true })).not.toBeInTheDocument();
	await expect.element(page.getByText('Haushaltsrate', { exact: true })).toBeInTheDocument();
	await expect.element(page.getByRole('button', { name: 'Einnahme 1 entfernen' })).not.toBeInTheDocument();

	await page.getByRole('button', { name: 'Einnahme ohne Gruppe hinzufügen' }).click();
	await userEvent.type(page.getByLabelText('Schlüssel von Einnahme 3', { exact: true }), 'SPEN');
	await userEvent.type(page.getByLabelText('Betrag von Einnahme 3', { exact: true }), '50');
	await page.getByRole('button', { name: 'Erstellen' }).click();

	await expect.poll(() => api.POST.mock.calls.length).toBe(1);
	expect(api.POST.mock.calls[0][1].body.incomeGroups[0].pots).toMatchObject([
		{ key: 'Ueber', amount: 0 },
		{ key: 'HRate', amount: 700 },
		{ key: 'SPEN', amount: 50 }
	]);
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
	await expect.element(page.getByLabelText('Betrag von Einnahme 2')).toHaveValue('700,00');
	await expect.element(page.getByLabelText('Name der Gruppe 1')).toHaveValue('Veranstaltungen');
	await expect.element(page.getByLabelText('Name von Ausgabe 1', { exact: true })).toHaveValue('Büro');
	await expect.element(page.getByLabelText('Betrag von Ausgabe 1 der Gruppe 1')).toHaveValue('500,00');
	// The pots exist in this Haushaltsjahr, so they are continued with their keys
	await expect.element(page.getByLabelText('Schlüssel von Ausgabe 1 der Gruppe 1')).toHaveAttribute('readonly');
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

	const key = page.getByLabelText('Schlüssel von Ausgabe 1 der Gruppe 1');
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
	await userEvent.type(page.getByLabelText('Name von Ausgabe 1', { exact: true }), 'Druckkosten');

	await page.getByRole('button', { name: /Haushaltsplan 2027/ }).click();
	await page.getByRole('button', { name: 'Als Vorlage nutzen' }).click();
	await expect.element(page.getByRole('alertdialog')).toHaveTextContent('als Vorlage nutzen?');
	await expect.element(page.getByLabelText('Name von Ausgabe 1', { exact: true })).toHaveValue('Druckkosten');

	await page.getByRole('button', { name: 'Ersetzen' }).click();
	await expect.element(page.getByLabelText('Name von Ausgabe 1', { exact: true })).toHaveValue('Büro');
});

test('compares the new budget with existing ones', async () => {
	render(CreatePage, { params } as never);

	await page.getByRole('button', { name: 'Vergleichen' }).first().click();
	const popup = page.getByRole('dialog');
	await popup.getByLabelText('Haushaltsjahr').click();
	await page.getByRole('option', { name: 'HJ 2026' }).click();
	await popup.getByRole('button', { name: 'Nachtrag' }).click();

	// Budgets of another Haushaltsjahr are labeled with it
	// It is added to the tables of both sides
	await expect.element(page.getByText('Vorlage (HJ 2026)')).toHaveLength(2);
	// Its pots are shown next to the new budget, which does not have them
	const summerParty = page.getByRole('row').filter({ hasText: 'Sommerfest' });
	await expect.element(summerParty).toHaveTextContent('500,00 €');
	await expect.element(summerParty).toHaveTextContent('nicht enthalten');
	// The difference to the new budget is shown by default, which plans nothing for the pot
	await expect.element(summerParty).toHaveTextContent('-500,00 € (-100 %)');

	// The comparison is kept in the URL: the plan with its Haushaltsjahr, the default columns are left out
	const comparisonParam = btoa('{"p":[["N1","","2026"]]}').replace(/=+$/, '');
	expect(goto).toHaveBeenLastCalledWith(
		`/haushalte/fsr-dit/2027/haushaltsplan/erstellen?vergleich=${comparisonParam}`,
		{ replace: true, reset: false }
	);

	// A compared budget can't be added again
	await page.getByRole('button', { name: 'Vergleichen' }).first().click();
	await expect.element(page.getByRole('dialog').getByRole('button', { name: 'Nachtrag' })).toBeDisabled();
	await userEvent.keyboard('{Escape}');

	await page.getByRole('button', { name: 'Vergleich mit Vorlage (HJ 2026) entfernen' }).first().click();
	await expect.element(page.getByText('Vorlage (HJ 2026)')).not.toBeInTheDocument();
	await expect.element(page.getByText('Sommerfest')).not.toBeInTheDocument();
});
