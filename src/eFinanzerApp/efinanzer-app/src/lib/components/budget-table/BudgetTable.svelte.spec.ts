import { expect, test } from 'vitest';
import { page, userEvent } from 'vitest/browser';
import { render } from 'vitest-browser-svelte';
import type { Budget, BudgetPot } from '#lib/api/types.js';
import BudgetTable from './BudgetTable.svelte';
import { DESCRIPTION_WIDTH_DEFAULT, setDescriptionWidth } from './description-width.svelte.js';
import { toTableBudget, type BudgetColumn, type BudgetSide } from './budget-rows.js';
import { potBalances } from '#lib/components/budget-table/budget-test-data.js';

type Groups = Budget['expenditureGroups'];

function pot(key: string, name: string, amount: number, plannedBalance = 0): BudgetPot {
	return {
		key,
		name,
		amount,
		...potBalances(plannedBalance)
	};
}

const current: Groups = [
	{
		key: 'G0001',
		name: 'Veranstaltungen',
		pots: [pot('SOMM', 'Sommerfest', 500, -160), pot('WEIH', 'Weihnachtsfeier', 200, -40)]
	}
];
const draft: Groups = [
	{
		key: 'G0001',
		name: 'Veranstaltungen',
		pots: [pot('SOMM', 'Sommerfest', 600, -160), pot('ERST', 'Ersti-Woche', 300)]
	}
];

/** The groups as the given side of a budget */
function budget(groups: Groups, label: string, columns: BudgetColumn[], side: BudgetSide = 'expenditure') {
	return toTableBudget({ incomeGroups: groups, expenditureGroups: groups } as Budget, side, label, columns);
}

test('shows the pots and the sums of their group in the given columns', async () => {
	render(BudgetTable, {
		side: 'expenditure',
		reference: budget(current, 'Aktuell', ['amount', 'plannedBalance'])
	});

	const groupRow = page.getByRole('row').filter({ hasText: 'Veranstaltungen' });
	await expect.element(groupRow).toHaveTextContent('700,00 €');
	// Money spent is positive, like the expenditures
	await expect.element(groupRow).toHaveTextContent('200,00 €');
	await expect.element(groupRow).not.toHaveTextContent('-200,00 €');
	await expect.element(page.getByRole('row').filter({ hasText: 'Sommerfest' })).toHaveTextContent('160,00 €');
	await expect.element(page.getByText('Gebucht')).not.toBeInTheDocument();
	await expect.element(page.getByRole('textbox')).not.toBeInTheDocument();
});

test('compares budgets, pots a budget does not have are left empty', async () => {
	render(BudgetTable, {
		side: 'expenditure',
		reference: budget(draft, 'Entwurf', ['amount']),
		comparisons: [budget(current, 'Aktuell', ['amount', 'plannedBalance'])]
	});

	await expect.element(page.getByText('Entwurf', { exact: true })).toBeInTheDocument();
	await expect.element(page.getByText('Aktuell', { exact: true })).toBeInTheDocument();
	// Only in the compared budget
	const christmas = page.getByRole('row').filter({ hasText: 'Weihnachtsfeier' });
	await expect.element(christmas).toHaveTextContent('nicht enthalten');
	await expect.element(christmas).toHaveTextContent('200,00 €');
	// Each budget sums up its own pots of the group
	const groupRow = page.getByRole('row').filter({ hasText: 'Veranstaltungen' });
	await expect.element(groupRow).toHaveTextContent('900,00 €');
	await expect.element(groupRow).toHaveTextContent('700,00 €');
});

test('updates the sums of a group while editing', async () => {
	// Bound by the parent in the app, so the budget has to be reactive
	const reference = $state(budget(current, 'Aktuell', ['amount']));
	render(BudgetTable, { side: 'expenditure', reference, editable: true });

	const amount = page.getByLabelText('Betrag von Ausgabe 2 der Gruppe 1');
	await userEvent.clear(amount);
	await userEvent.type(amount, '300');

	const groupRow = page.getByRole('row').filter({ has: page.getByLabelText('Name der Gruppe 1') });
	await expect.element(groupRow).toHaveTextContent('800,00 €');
});

test('adds pots and groups while editing', async () => {
	const reference = $state(budget(current, 'Aktuell', ['amount']));
	render(BudgetTable, { side: 'expenditure', reference, editable: true });

	await page.getByRole('button', { name: 'Ausgabe zur Gruppe 1 hinzufügen' }).click();
	await expect.element(page.getByLabelText('Name von Ausgabe 3 der Gruppe 1')).toBeInTheDocument();

	await page.getByRole('button', { name: 'Ausgabe ohne Gruppe hinzufügen' }).click();
	await expect.element(page.getByLabelText('Name von Ausgabe 1', { exact: true })).toBeInTheDocument();

	await page.getByRole('button', { name: 'Gruppe hinzufügen', exact: true }).click();
	await expect.element(page.getByLabelText('Schlüssel der Gruppe 2')).toHaveValue('');
	await expect.element(page.getByLabelText('Name von Ausgabe 1 der Gruppe 2')).toBeInTheDocument();
});

test('suggests the keys of new groups and pots from their names until a key is entered', async () => {
	const reference = $state(budget([], 'Neu', ['amount']));
	render(BudgetTable, { side: 'expenditure', reference, editable: true });

	await page.getByRole('button', { name: 'Gruppe hinzufügen', exact: true }).click();
	await userEvent.type(page.getByLabelText('Name der Gruppe 1'), 'Feste & Feiern');
	await expect.element(page.getByLabelText('Schlüssel der Gruppe 1')).toHaveValue('FesFe');

	const potKey = page.getByLabelText('Schlüssel von Ausgabe 1 der Gruppe 1');
	await userEvent.type(page.getByLabelText('Name von Ausgabe 1 der Gruppe 1'), 'Sommerfest');
	await expect.element(potKey).toHaveValue('Somme');

	// An entered key is kept when the name changes
	await userEvent.fill(potKey, 'SOM');
	await userEvent.type(page.getByLabelText('Name von Ausgabe 1 der Gruppe 1'), ' 2027');
	await expect.element(potKey).toHaveValue('SOM');
	// The prefixes are shown, but are not part of the key
	await expect.element(page.getByText('G-', { exact: true })).toBeInTheDocument();
	await expect.element(page.getByText('T-', { exact: true })).toBeInTheDocument();
});

test('keeps the keys of existing pots', async () => {
	const reference = $state(budget(current, 'Aktuell', ['amount']));
	render(BudgetTable, { side: 'expenditure', reference, editable: true });

	const key = page.getByLabelText('Schlüssel von Ausgabe 1 der Gruppe 1');
	await expect.element(key).toHaveAttribute('readonly');
	await userEvent.type(page.getByLabelText('Name von Ausgabe 1 der Gruppe 1'), ' neu');
	await expect.element(key).toHaveValue('SOMM');
});

test('shows the pots of the default group without a group row', async () => {
	const groups: Groups = [
		{ key: 'G0000', name: null, pots: [pot('BUER', 'Büro', 100)] },
		{
			key: 'G0001',
			name: 'Veranstaltungen',
			pots: [pot('SOMM', 'Sommerfest', 500)]
		}
	];
	render(BudgetTable, {
		side: 'expenditure',
		reference: budget(groups, 'Aktuell', ['amount'])
	});

	// Header, the pot without group, the group row and its pot
	await expect.element(page.getByRole('row').nth(1)).toHaveTextContent('Büro');
	await expect.element(page.getByRole('row').nth(2)).toHaveTextContent('G-G0001');
	await expect.element(page.getByRole('row').nth(3)).toHaveTextContent('T-SOMM');
	await expect.element(page.getByRole('row').nth(3)).toHaveTextContent('Sommerfest');
	await expect.element(page.getByText('G0000')).not.toBeInTheDocument();
});

test('shows the difference of the reference to a compared budget', async () => {
	render(BudgetTable, {
		side: 'expenditure',
		reference: budget(draft, 'Entwurf', ['amount']),
		comparisons: [budget(current, 'Aktuell', ['amount', 'difference'])]
	});

	// 600 in the reference instead of 500
	await expect.element(page.getByRole('row').filter({ hasText: 'Sommerfest' })).toHaveTextContent('+100,00 € (+20 %)');
	// Only in the compared budget, so 0 in the reference
	await expect
		.element(page.getByRole('row').filter({ hasText: 'Weihnachtsfeier' }))
		.toHaveTextContent('-200,00 € (-100 %)');
	// The sums of the group: 900 instead of 700
	await expect
		.element(page.getByRole('row').filter({ hasText: 'Veranstaltungen' }))
		.toHaveTextContent('+200,00 € (+28,6 %)');
	// The difference is colored by its sign, the expenditures are not
	await expect.element(page.getByRole('cell', { name: /^\+100,00/ })).toHaveClass(/text-emerald-600/);
	await expect.element(page.getByRole('cell', { name: /^-200,00/ })).toHaveClass(/text-destructive/);
	await expect
		.element(page.getByRole('cell', { name: '600,00 €', exact: true }))
		.not.toHaveClass(/text-(emerald|destructive)/);
});

test('shows the descriptions of the pots', async () => {
	const groups: Groups = [
		{
			key: 'G0000',
			pots: [{ ...pot('BUER', 'Büro', 100), description: 'Papier und Toner' }]
		}
	];
	render(BudgetTable, {
		side: 'expenditure',
		reference: budget(groups, 'Aktuell', ['description', 'amount'])
	});

	await expect.element(page.getByText('Beschreibung')).toBeInTheDocument();
	await expect.element(page.getByText('Papier und Toner')).toHaveAttribute('title', 'Papier und Toner');
});

test('lets the user choose the columns of a compared budget', async () => {
	const comparison = $state(budget(current, 'Aktuell', ['amount']));
	render(BudgetTable, {
		side: 'expenditure',
		reference: budget(draft, 'Entwurf', ['amount']),
		comparisons: [comparison],
		onComparisonColumnsChange: (_index: number, columns: typeof comparison.columns) => (comparison.columns = columns)
	});

	await page.getByRole('button', { name: 'Spalten von Aktuell wählen' }).click();
	await page.getByLabelText('Ist-Stand gebucht').click();
	await page.getByLabelText('Differenz').click();
	// The second header row names the columns
	await expect.element(page.getByRole('row').nth(1)).toHaveTextContent('Ist-Stand Gebucht');
	expect(comparison.columns).toEqual(['amount', 'difference', 'bookedBalance']);

	// The last column can't be removed
	await page.getByLabelText('Ist-Stand gebucht').click();
	await page.getByLabelText('Differenz').click();
	await expect.element(page.getByLabelText('Ausgaben')).toBeDisabled();
});

test('colors balances red that spent more than planned', async () => {
	const groups: Groups = [
		{
			key: 'G0001',
			name: 'Veranstaltungen',
			pots: [pot('SOMM', 'Sommerfest', 100, -150), pot('WEIH', 'Weihnachtsfeier', 200, -20)]
		}
	];
	render(BudgetTable, {
		side: 'expenditure',
		reference: budget(groups, 'Aktuell', ['amount', 'plannedBalance'])
	});

	await expect.element(page.getByRole('cell', { name: '150,00 €', exact: true })).toHaveClass(/text-destructive/);
	await expect.element(page.getByRole('cell', { name: '20,00 €', exact: true })).not.toHaveClass(/text-destructive/);
	// The group spent 170 of 300
	const groupRow = page.getByRole('row').filter({ hasText: 'Veranstaltungen' });
	await expect
		.element(groupRow.getByRole('cell', { name: '170,00 €', exact: true }))
		.not.toHaveClass(/text-destructive/);
});

test('sums all pots of each budget in the last row', async () => {
	const reference: Groups = [
		{ key: 'G0000', pots: [pot('ALLG', 'Allgemein', 50, -80)] },
		{
			key: 'G0001',
			name: 'Veranstaltungen',
			pots: [pot('SOMM', 'Sommerfest', 100, -150), pot('WEIH', 'Weihnachtsfeier', 200, -20)]
		}
	];
	const compared: Groups = [
		{
			key: 'G0001',
			name: 'Veranstaltungen',
			pots: [pot('SOMM', 'Sommerfest', 250, 0)]
		}
	];
	render(BudgetTable, {
		side: 'expenditure',
		reference: budget(reference, 'Entwurf', ['amount', 'plannedBalance']),
		comparisons: [budget(compared, 'Aktuell', ['amount', 'difference'])]
	});

	const sumRow = page.getByRole('row').filter({ hasText: 'Summe' });
	await expect.element(sumRow.getByRole('cell', { name: '350,00 €', exact: true })).toBeInTheDocument();
	// 250 of 350 spent, not more than planned
	await expect
		.element(sumRow.getByRole('cell', { name: '250,00 €', exact: true }).first())
		.not.toHaveClass(/text-destructive/);
	// The reference plans 100 more than the compared budget
	await expect.element(sumRow.getByRole('cell', { name: /\+100,00 €/ })).toBeInTheDocument();
});

test('lets the user choose the columns of the reference without comparing', async () => {
	const reference = $state(budget(current, 'Aktuell', ['amount', 'plannedBalance']));
	render(BudgetTable, {
		side: 'expenditure',
		reference,
		onReferenceColumnsChange: (columns: typeof reference.columns) => (reference.columns = columns)
	});

	await page.getByRole('button', { name: 'Spalten von Aktuell wählen' }).click();
	await page.getByLabelText('Ist-Stand Geplant').click();

	await expect.element(page.getByRole('columnheader', { name: 'Ist-Stand Geplant' })).not.toBeInTheDocument();
});

test('lets the user hide the description and balances of the reference while comparing', async () => {
	const reference = $state(budget(draft, 'Entwurf', ['description', 'amount', 'plannedBalance']));
	render(BudgetTable, {
		side: 'expenditure',
		reference,
		comparisons: [budget(current, 'Aktuell', ['amount'])],
		onReferenceColumnsChange: (columns: typeof reference.columns) => (reference.columns = columns)
	});

	await page.getByRole('button', { name: 'Spalten von Entwurf wählen' }).click();
	// The expenditures are always shown, the difference is only offered for compared budgets
	await expect.element(page.getByLabelText('Ausgaben')).toBeDisabled();
	await expect.element(page.getByLabelText('Differenz')).not.toBeInTheDocument();

	await page.getByLabelText('Beschreibung', { exact: true }).click();
	await page.getByLabelText('Ist-Stand Geplant').click();
	await page.getByLabelText('Ist-Stand Gebucht').click();
	expect(reference.columns).toEqual(['amount', 'bookedBalance']);
});

test('shows the income side with its own texts and money received as positive', async () => {
	const groups: Groups = [{ key: 'G0000', pots: [pot('Ueber', 'Übertrag', 100, 150), pot('SPEN', 'Spenden', 60, 20)] }];
	render(BudgetTable, {
		side: 'income',
		reference: budget(groups, 'Aktuell', ['amount', 'plannedBalance'], 'income')
	});

	await expect.element(page.getByText('Einnahmen', { exact: true })).toBeInTheDocument();
	// Less income than planned is marked, more is not: the opposite of the expenditures
	await expect.element(page.getByRole('cell', { name: '150,00 €', exact: true })).not.toHaveClass(/text-destructive/);
	await expect.element(page.getByRole('cell', { name: '20,00 €', exact: true })).toHaveClass(/text-destructive/);
	await expect.element(page.getByRole('row').filter({ hasText: 'Summe' })).toHaveTextContent('170,00 €');
});

test('keeps the fixed income pots while editing', async () => {
	const groups: Groups = [{ key: 'G0000', pots: [pot('Ueber', 'Übertrag', 100), pot('SPEN', 'Spenden', 50)] }];
	const reference = $state(budget(groups, 'Aktuell', ['amount'], 'income'));
	render(BudgetTable, { side: 'income', reference, editable: true });

	// Shown as the badge of the receipt type instead of a key that could be changed
	await expect.element(page.getByLabelText('Schlüssel von Einnahme 1')).not.toBeInTheDocument();
	await expect.element(page.getByText('Übertrag', { exact: true })).toBeInTheDocument();
	await expect.element(page.getByText('T-Ueber')).not.toBeInTheDocument();
	await expect.element(page.getByLabelText('Betrag von Einnahme 1')).toHaveValue('100,00');
	await expect.element(page.getByRole('button', { name: 'Einnahme 1 entfernen' })).not.toBeInTheDocument();
	await expect.element(page.getByRole('button', { name: 'Einnahme 2 entfernen' })).toBeInTheDocument();
});

test('numbers the pots in front of their keys, continuing after the pots before the side', async () => {
	render(BudgetTable, {
		side: 'expenditure',
		reference: budget(current, 'Aktuell', ['amount']),
		potNumberOffset: 4
	});

	await expect.element(page.getByRole('row').filter({ hasText: 'Sommerfest' })).toHaveTextContent('5.T-SOMM');
	await expect.element(page.getByRole('row').filter({ hasText: 'Weihnachtsfeier' })).toHaveTextContent('6.T-WEIH');
});

test('lets the user resize the description column, also with the keyboard', async () => {
	render(BudgetTable, { side: 'expenditure', reference: budget(current, 'Aktuell', ['description', 'amount']) });

	const handle = page.getByRole('separator', { name: 'Rechten Rand von Beschreibung verschieben' });
	await expect.element(handle).toHaveAttribute('aria-valuenow', String(DESCRIPTION_WIDTH_DEFAULT));
	(handle.element() as HTMLElement).focus();
	await userEvent.keyboard('{ArrowRight}{ArrowRight}');
	await expect.element(handle).toHaveAttribute('aria-valuenow', String(DESCRIPTION_WIDTH_DEFAULT + 32));

	// Moving the left edge to the left makes the column wider as well
	const leftHandle = page.getByRole('separator', { name: 'Linken Rand von Beschreibung verschieben' });
	(leftHandle.element() as HTMLElement).focus();
	await userEvent.keyboard('{ArrowLeft}{ArrowRight}{ArrowRight}{ArrowLeft}{ArrowLeft}');
	await expect.element(leftHandle).toHaveAttribute('aria-valuenow', String(DESCRIPTION_WIDTH_DEFAULT + 48));
	await userEvent.keyboard('{ArrowRight}');
	// The handle is part of the header cell of the column
	expect((handle.element() as HTMLElement).parentElement?.style.width).toBe(`${DESCRIPTION_WIDTH_DEFAULT + 32}px`);

	// The width is shared by all tables, the other tests expect the default
	setDescriptionWidth(DESCRIPTION_WIDTH_DEFAULT);
});
