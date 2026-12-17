import { beforeEach, expect, test, vi, type Mock } from 'vitest';
import { page, userEvent } from 'vitest/browser';
import { render } from 'vitest-browser-svelte';
import { toast } from 'svelte-sonner';
import { goto } from '$app/navigation';
import apiClient from '#lib/api/client.js';
import type { Budget, BudgetListItem, UserAccess } from '#lib/api/types.js';
import { failed, ok, renderAppOverlays, resetApp } from '../../../../../test-utils';
import OverviewPage from './+page.svelte';
import BudgetPage from './[budgetKey]/+page.svelte';
import { potBalances } from '#lib/components/budget-table/budget-test-data.js';

vi.mock('#lib/api/client.js', () => ({
	default: { GET: vi.fn(), POST: vi.fn(), PUT: vi.fn() }
}));
const api = apiClient as unknown as Record<'GET' | 'POST' | 'PUT', Mock>;

// The pages are rendered outside of a SvelteKit app, so the current page is set by the tests
const appState = vi.hoisted(() => ({
	page: {
		url: new URL('http://localhost/haushalte/fsr-dit/2027/haushaltsplan')
	}
}));
vi.mock('$app/state', () => appState);

const fiscalYear = {
	key: '2027',
	name: 'HJ 2027',
	startDate: '2027-01-01',
	endDate: '2027-12-31'
};
function access(role: 'FinanceOfficer' | 'Treasurer'): UserAccess {
	return {
		administrationRoles: [],
		accountingUnits: [
			{
				key: 'fsr-dit',
				name: 'FSR DIT',
				accountingUnitRoles: [role],
				manageBudgets: role === 'FinanceOfficer',
				fiscalYears: [fiscalYear]
			}
		]
	};
}

function listItem(key: string, title: string, approved: boolean): BudgetListItem {
	return {
		key,
		accountingUnitKey: 'fsr-dit',
		fiscalYearKey: '2027',
		title,
		creatorId: 'mmuster',
		createdAt: '2026-11-01T10:00:00Z',
		approvedAt: approved ? '2026-12-01T10:00:00Z' : null,
		setApprovedBy: approved ? 'mmuster' : null,
		validFrom: '2027-01-01',
		totalIncome: 700,
		totalExpenditure: 700
	};
}

function budget(key: string, title: string, approved: boolean): Budget {
	return {
		...listItem(key, title, approved),
		approvalComment: approved ? 'Beschluss StuRa 12/2026' : null,
		incomeGroups: [
			{
				key: 'G0000',
				pots: [
					{ key: 'Ueber', name: 'Übertrag', amount: 0, ...potBalances(0, 0, 0) },
					{
						key: 'HRate',
						name: 'Haushaltsrate',
						amount: 700,
						...potBalances(350, 350, 350)
					}
				]
			}
		],
		expenditureGroups: [
			{
				key: 'G0000',
				pots: [
					{
						key: 'SOMM',
						name: 'Sommerfest',
						amount: 700,
						...potBalances(-160, -60, -20)
					}
				]
			}
		]
	};
}

let budgets: Record<string, Budget>;
let problems: { type: string; message: string; potKeys?: string[] }[];
let currentKey: string | undefined;

beforeEach(async () => {
	resetApp(access('FinanceOfficer'));
	toast.dismiss();
	vi.mocked(goto).mockClear();
	api.PUT.mockReset();
	currentKey = 'HP';
	appState.page.url = new URL('http://localhost/haushalte/fsr-dit/2027/haushaltsplan');
	budgets = {
		HP: budget('HP', 'Haushaltsplan 2027', true),
		N1: budget('N1', 'Nachtrag 1', false)
	};
	problems = [];
	api.POST.mockReset();
	api.PUT.mockResolvedValue(ok(undefined, 204));
	api.GET.mockImplementation((path: string, options: { params: { query: Record<string, string> } }) => {
		const query = options.params.query;
		if (path === '/api/manage-budgets/get-current-budget') {
			return Promise.resolve(
				currentKey
					? ok(budgets[currentKey])
					: failed(404, {
							type: 'NotFoundError',
							entity: 'Budget',
							key: 'current'
						})
			);
		}
		if (path === '/api/manage-budgets/list-budgets') {
			const items = [listItem('N1', 'Nachtrag 1', false), listItem('HP', 'Haushaltsplan 2027', true)];
			return Promise.resolve(ok({ items, totalCount: items.length }));
		}
		if (path === '/api/manage-budgets/get-budget') {
			const found = budgets[query.key];
			return Promise.resolve(found ? ok(found) : failed(404));
		}
		if (path === '/api/manage-budgets/validate-budget')
			return Promise.resolve(ok({ isValid: problems.length === 0, problems }));
		if (path === '/api/get-users/get-user')
			return Promise.resolve(ok({ username: 'mmuster', firstName: 'Max', lastName: 'Muster' }));
		return Promise.resolve(failed(404));
	});
	await page.viewport(1280, 800);
});

const overviewParams = {
	params: { accountingUnitKey: 'fsr-dit', fiscalYearKey: '2027' }
} as never;
const budgetParams = (budgetKey: string) =>
	({
		params: { accountingUnitKey: 'fsr-dit', fiscalYearKey: '2027', budgetKey }
	}) as never;

test('shows the current budget read only with its balances', async () => {
	render(OverviewPage, overviewParams);

	await expect.element(page.getByText('Haushaltsplan 2027').first()).toBeInTheDocument();
	await expect.element(page.getByText('Beschlossen', { exact: true }).first()).toBeInTheDocument();
	await expect.element(page.getByText('Aktuell', { exact: true }).last()).toBeInTheDocument();
	await expect.element(page.getByRole('row').filter({ hasText: 'Sommerfest' })).toHaveTextContent('20,00 €');
	// Income and expenditure are shown in tables of their own, money received is positive like money spent
	await expect.element(page.getByRole('heading', { name: 'Einnahmen' })).toBeInTheDocument();
	await expect.element(page.getByRole('heading', { name: 'Ausgaben' })).toBeInTheDocument();
	// Both sides of an approved budget are equal, so the summary only names its size
	await expect.element(page.getByText('Größe', { exact: true })).toBeInTheDocument();
	await expect.element(page.getByRole('row').filter({ hasText: 'Haushaltsrate' })).toHaveTextContent('350,00 €');
	await expect.element(page.getByRole('textbox')).not.toBeInTheDocument();
	// Approved budgets can't be changed
	await expect.element(page.getByRole('link', { name: 'Bearbeiten' })).not.toBeInTheDocument();
});

test('restores the compared budgets and the chosen columns from the URL', async () => {
	// The reference shows amount and booked balance, N1 is compared with amount and planned balance
	const param = btoa('{"c":"ae","p":[["N1","ap"]]}').replace(/=+$/, '');
	appState.page.url = new URL(`http://localhost/haushalte/fsr-dit/2027/haushaltsplan?vergleich=${param}`);
	render(OverviewPage, overviewParams);

	// Added to the tables of both sides
	const income = page.getByRole('region', { name: 'Einnahmen' });
	const expenditure = page.getByRole('region', { name: 'Ausgaben' });
	await expect.element(income.getByText('Nachtrag 1', { exact: true }).first()).toBeInTheDocument();
	await expect.element(expenditure.getByText('Nachtrag 1', { exact: true }).first()).toBeInTheDocument();
	await expect.element(expenditure.getByText('Ist-Stand Gebucht')).toBeInTheDocument();
	await expect.element(expenditure.getByText('Ist-Stand Geplant')).toBeInTheDocument();
	await expect.element(expenditure.getByText('Ist-Stand Erwartet')).not.toBeInTheDocument();
	await expect.element(expenditure.getByText('Beschreibung')).not.toBeInTheDocument();
	// Nothing changed, so the URL is left as it is
	expect(goto).not.toHaveBeenCalled();
});

test('keeps an added comparison when the navigation that stores it in the URL replaces the params', async () => {
	const { rerender } = render(OverviewPage, overviewParams);

	await page.getByRole('button', { name: 'Vergleichen' }).first().click();
	await page.getByRole('dialog').getByRole('button', { name: 'Nachtrag 1' }).click();
	const expenditure = page.getByRole('region', { name: 'Ausgaben' });
	await expect.element(expenditure.getByText('Nachtrag 1', { exact: true }).first()).toBeInTheDocument();
	const getCalls = api.GET.mock.calls.length;

	// SvelteKit passes new params with the same keys after every navigation, also one that only changes the query
	await rerender({ params: { accountingUnitKey: 'fsr-dit', fiscalYearKey: '2027' } } as never);

	await expect.element(expenditure.getByText('Nachtrag 1', { exact: true }).first()).toBeInTheDocument();
	// The current budget is not loaded again either
	expect(api.GET.mock.calls.slice(getCalls).map((call) => call[0])).toEqual([]);
});

test('tells when no budget applies yet', async () => {
	currentKey = undefined;
	render(OverviewPage, overviewParams);

	await expect.element(page.getByText('In diesem Haushaltsjahr gilt noch kein Haushaltsplan')).toBeInTheDocument();
});

test('lists all budgets in the history and opens a clicked one', async () => {
	render(OverviewPage, overviewParams);

	await page.getByRole('tab', { name: 'Historie' }).click();
	const draftRow = page.getByRole('row').filter({ hasText: 'Nachtrag 1' });
	await expect.element(draftRow).toHaveTextContent('Entwurf');
	await expect
		.element(page.getByRole('row').filter({ hasText: 'Haushaltsplan 2027' }))
		.toHaveTextContent(/Beschlossen\s*Aktuell/);

	await draftRow.click();
	expect(goto).toHaveBeenCalledWith('/haushalte/fsr-dit/2027/haushaltsplan/N1');
	await expect
		.element(page.getByRole('link', { name: 'HP', exact: true }))
		.toHaveAttribute('href', '/haushalte/fsr-dit/2027/haushaltsplan/HP');
});

test('shows an approved budget read only', async () => {
	render(BudgetPage, budgetParams('HP'));

	await expect.element(page.getByText('Beschlossen', { exact: true }).first()).toBeInTheDocument();
	await expect.element(page.getByText('Beschluss StuRa 12/2026')).toBeInTheDocument();
	await expect.element(page.getByRole('row').filter({ hasText: 'Sommerfest' })).toBeInTheDocument();
	await expect.element(page.getByRole('button', { name: 'Als Entwurf speichern' })).not.toBeInTheDocument();
});

test('edits an unapproved budget', async () => {
	renderAppOverlays();
	render(BudgetPage, budgetParams('N1'));

	const title = page.getByLabelText('Titel');
	await expect.element(title).toHaveValue('Nachtrag 1');
	// The key of a budget can't be changed
	await expect.element(page.getByLabelText('Schlüssel', { exact: true })).toHaveAttribute('readonly');
	await userEvent.fill(title, 'Erster Nachtrag');
	await page.getByRole('button', { name: 'Als Entwurf speichern' }).click();

	await expect.poll(() => api.PUT.mock.calls.length).toBe(1);
	const [path, { params, body }] = api.PUT.mock.calls[0];
	expect(path).toBe('/api/manage-budgets/update-budget');
	expect(params.query).toEqual({
		accountingUnitKey: 'fsr-dit',
		fiscalYearKey: '2027',
		key: 'N1'
	});
	expect(body).toMatchObject({
		title: 'Erster Nachtrag',
		validFrom: '2027-01-01',
		incomeGroups: [
			{
				key: 'G0000',
				pots: [
					{ key: 'Ueber', name: 'Übertrag', amount: 0 },
					{ key: 'HRate', name: 'Haushaltsrate', amount: 700 }
				]
			}
		],
		expenditureGroups: [{ key: 'G0000', pots: [{ key: 'SOMM', name: 'Sommerfest', amount: 700 }] }]
	});
	await expect.element(page.getByText('Haushaltsplan wurde als Entwurf gespeichert')).toBeInTheDocument();
});

test('shows an unapproved budget read only to users who may not manage budgets', async () => {
	resetApp(access('Treasurer'));
	render(BudgetPage, budgetParams('N1'));

	await expect.element(page.getByText('Entwurf')).toBeInTheDocument();
	await expect.element(page.getByRole('button', { name: 'Als Entwurf speichern' })).not.toBeInTheDocument();
});

test('saves an unapproved budget before approving it with a comment', async () => {
	renderAppOverlays();
	api.POST.mockImplementation(() => {
		budgets.N1 = {
			...budgets.N1,
			approvedAt: '2026-12-13T10:00:00Z',
			setApprovedBy: 'mmuster'
		};
		return Promise.resolve(ok(undefined, 204));
	});
	render(BudgetPage, budgetParams('N1'));

	await userEvent.fill(page.getByLabelText('Titel'), 'Erster Nachtrag');
	await page.getByRole('button', { name: 'Haushalt beschließen' }).click();

	const dialog = page.getByRole('dialog');
	await expect.element(dialog).toHaveTextContent('Haushaltsplan beschließen');
	// The changes are saved first, the API approves the saved budget
	expect(api.PUT.mock.calls[0][1].body).toMatchObject({
		title: 'Erster Nachtrag'
	});
	await userEvent.type(dialog.getByLabelText(/Kommentar/), 'Sitzung vom 12.12.2026');
	await dialog.getByRole('button', { name: 'Beschließen' }).click();

	await expect.poll(() => api.POST.mock.calls.length).toBe(1);
	const [path, { params, body }] = api.POST.mock.calls[0];
	expect(path).toBe('/api/manage-budgets/approve-budget');
	expect(params.query).toEqual({
		accountingUnitKey: 'fsr-dit',
		fiscalYearKey: '2027',
		key: 'N1'
	});
	expect(body).toEqual({ approvalComment: 'Sitzung vom 12.12.2026' });
	// Approved budgets are shown read only
	await expect.element(page.getByText('Haushaltsplan wurde beschlossen')).toBeInTheDocument();
	await expect.element(page.getByRole('button', { name: 'Als Entwurf speichern' })).not.toBeInTheDocument();
});

test('shows why a budget can not be approved yet', async () => {
	problems = [
		{ type: 'ValidFromInPast', message: '' },
		{ type: 'PotsWithReceiptsMissing', message: '', potKeys: ['ALT'] },
		{ type: 'IncomeExpenditureMismatch', message: '' }
	];
	render(BudgetPage, budgetParams('N1'));

	await page.getByRole('button', { name: 'Haushalt beschließen' }).click();

	const dialog = page.getByRole('dialog');
	await expect.element(dialog).toHaveTextContent('liegt in der Vergangenheit');
	await expect.element(dialog).toHaveTextContent('fehlen aber im Haushaltsplan: T-ALT');
	await expect.element(dialog).toHaveTextContent('Die Einnahmen und die Ausgaben sind nicht gleich hoch');
	await expect.element(dialog.getByRole('button', { name: 'Beschließen' })).toBeDisabled();
});

test('withdraws the approval of a budget, which makes it editable again', async () => {
	renderAppOverlays();
	api.POST.mockImplementation(() => {
		budgets.HP = { ...budgets.HP, approvedAt: null, setApprovedBy: null };
		return Promise.resolve(ok(undefined, 204));
	});
	render(BudgetPage, budgetParams('HP'));

	await page.getByRole('button', { name: 'Beschluss aufheben' }).click();
	await expect.element(page.getByRole('alertdialog')).toHaveTextContent('wird wieder zum Entwurf');
	await page.getByRole('alertdialog').getByRole('button', { name: 'Beschluss aufheben' }).click();

	await expect.poll(() => api.POST.mock.calls.length).toBe(1);
	const [path, { params }] = api.POST.mock.calls[0];
	expect(path).toBe('/api/manage-budgets/unapprove-budget');
	expect(params.query).toEqual({
		accountingUnitKey: 'fsr-dit',
		fiscalYearKey: '2027',
		key: 'HP'
	});
	await expect.element(page.getByRole('button', { name: 'Als Entwurf speichern' })).toBeInTheDocument();
});

test('opens the current budget for editing after withdrawing its approval', async () => {
	renderAppOverlays();
	api.POST.mockResolvedValue(ok(undefined, 204));
	render(OverviewPage, overviewParams);

	await page.getByRole('button', { name: 'Beschluss aufheben' }).click();
	await page.getByRole('alertdialog').getByRole('button', { name: 'Beschluss aufheben' }).click();

	await expect.poll(() => vi.mocked(goto).mock.calls.at(-1)?.[0]).toBe('/haushalte/fsr-dit/2027/haushaltsplan/HP');
});

test('only offers to withdraw approvals to users who may manage budgets', async () => {
	resetApp(access('Treasurer'));
	render(BudgetPage, budgetParams('HP'));

	await expect.element(page.getByText('Beschlossen', { exact: true }).first()).toBeInTheDocument();
	await expect.element(page.getByRole('button', { name: 'Beschluss aufheben' })).not.toBeInTheDocument();
});
