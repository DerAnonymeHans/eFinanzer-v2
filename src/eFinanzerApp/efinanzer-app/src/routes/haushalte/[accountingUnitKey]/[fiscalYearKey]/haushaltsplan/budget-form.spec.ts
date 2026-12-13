import { describe, expect, test } from 'vitest';
import { hasFormErrors, toGroupInputs, toServerErrors, validateBudgetForm, type BudgetForm } from './budget-form';
import { createRowKey, type BudgetPotRow } from '#lib/components/budget-table/budget-rows.js';

function pot(key: string, expenditureAmount: string, name = ''): BudgetPotRow {
	return {
		rowKey: createRowKey(),
		key,
		keyManual: true,
		keyLocked: false,
		name,
		description: null,
		expenditureAmount,
		isDefault: false
	};
}

function form(values: Partial<BudgetForm> = {}): BudgetForm {
	return {
		key: 'HP2027',
		title: '',
		description: '',
		validFrom: '',
		expectedAmount: '700',
		groups: [
			{
				rowKey: createRowKey(),
				key: 'G0001',
				keyManual: true,
				name: 'Veranstaltungen',
				description: null,
				pots: [pot('SOMM', '500,10'), pot('WEIH', '199,90')]
			}
		],
		...values
	};
}

describe('validateBudgetForm', () => {
	test('accepts a budget whose pots add up to the expected amount', () => {
		expect(hasFormErrors(validateBudgetForm(form(), { isCreate: true }))).toBe(false);
	});

	test('reports an expected amount differing from the sum of the pots', () => {
		const errors = validateBudgetForm(form({ expectedAmount: '800' }), {
			isCreate: true
		});
		expect(errors.expectedAmount).toContain('700,00');
	});

	test('counts empty amounts as 0', () => {
		const budget = form({ expectedAmount: '' });
		budget.groups[0].pots = [pot('SOMM', '')];
		expect(hasFormErrors(validateBudgetForm(budget, { isCreate: true }))).toBe(false);
	});

	test('reports invalid and duplicate pot keys at the pots', () => {
		const budget = form({ expectedAmount: '0' });
		const [first, second, third] = [pot('SOMM', ''), pot('SOMM', ''), pot('zu lang', '')];
		budget.groups[0].pots = [first, second, third];

		const { table } = validateBudgetForm(budget, { isCreate: true });
		expect(table.pots[first.rowKey].key).toBe('Schlüssel ist mehrfach vergeben');
		expect(table.pots[second.rowKey].key).toBe('Schlüssel ist mehrfach vergeben');
		expect(table.pots[third.rowKey].key).toBeDefined();
	});

	test('only checks the key of new budgets', () => {
		expect(validateBudgetForm(form({ key: '' }), { isCreate: true }).key).toBeDefined();
		expect(validateBudgetForm(form({ key: '' }), { isCreate: false }).key).toBeUndefined();
	});
});

test('validateBudgetForm reports invalid, reserved and duplicate group keys', () => {
	const budget = form();
	const group = (key: string) => ({
		...budget.groups[0],
		rowKey: createRowKey(),
		key,
		pots: []
	});
	const [reserved, first, second] = [group('G0000'), group('1'), group('1')];
	budget.groups = [...budget.groups, reserved, first, second];

	const { table } = validateBudgetForm(budget, { isCreate: true });
	expect(table.groups[reserved.rowKey].key).toBe('Ist für Töpfe ohne Gruppe reserviert');
	expect(table.groups[first.rowKey].key).toBe('Schlüssel ist mehrfach vergeben');
	expect(table.groups[second.rowKey].key).toBe('Schlüssel ist mehrfach vergeben');
});

describe('toServerErrors', () => {
	test('shows an error of the API at the pot it belongs to', () => {
		const budget = form();
		const errors = toServerErrors('Groups[0].Pots[1].Expenditure', budget);
		expect(errors?.table.pots[budget.groups[0].pots[1].rowKey]).toEqual({
			expenditureAmount: 'Ungültige Eingabe'
		});
	});

	test('counts the groups as sent, without an empty default group', () => {
		const budget = form();
		const defaultGroup = {
			...budget.groups[0],
			rowKey: createRowKey(),
			key: 'G0000',
			pots: []
		};
		budget.groups = [defaultGroup, ...budget.groups];
		const errors = toServerErrors('Groups[0].Name', budget);
		expect(errors?.table.groups[budget.groups[1].rowKey]).toEqual({
			name: 'Ungültige Eingabe'
		});
	});

	test('ignores fields that are not part of the form', () => {
		expect(toServerErrors('Groups[5].Pots[0].Key', form())).toBeUndefined();
		expect(toServerErrors('Groups[0].Pots[0].IsDefault', form())).toBeUndefined();
	});
});

test('toGroupInputs leaves out an empty default group', () => {
	const budget = form();
	budget.groups = [{ ...budget.groups[0], key: 'G0000', pots: [] }];
	expect(toGroupInputs(budget.groups)).toEqual([]);
});

test('toGroupInputs sends trimmed keys, amounts as numbers and empty names as null', () => {
	const budget = form();
	budget.groups[0].pots = [pot(' SOMM ', '500,10')];
	expect(toGroupInputs(budget.groups)).toEqual([
		{
			key: 'G0001',
			name: 'Veranstaltungen',
			description: null,
			pots: [
				{
					key: 'SOMM',
					name: null,
					description: null,
					expenditure: 500.1,
					isDefault: false
				}
			]
		}
	]);
});
