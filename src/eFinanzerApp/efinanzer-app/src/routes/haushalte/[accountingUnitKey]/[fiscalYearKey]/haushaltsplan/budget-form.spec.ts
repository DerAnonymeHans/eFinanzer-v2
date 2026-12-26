import { describe, expect, test } from 'vitest';
import {
	hasFormErrors,
	potSum,
	rejectedSide,
	toGroupInputs,
	toServerErrors,
	validateBudgetForm,
	type BudgetForm
} from './budget-form';
import {
	createIncomeGroupRows,
	createRowKey,
	type BudgetGroupRow,
	type BudgetPotRow
} from '#lib/components/budget-table/budget-rows.js';

function pot(key: string, amount: string, name = ''): BudgetPotRow {
	return {
		rowKey: createRowKey(),
		key,
		keyManual: true,
		keyLocked: false,
		fixed: false,
		name,
		description: null,
		amount,
		doReceiptsRequireApproval: false,
		cappedByKey: null
	};
}

function group(key: string, pots: BudgetPotRow[]): BudgetGroupRow {
	return {
		rowKey: createRowKey(),
		key,
		keyManual: true,
		name: 'Veranstaltungen',
		description: null,
		pots
	};
}

function form(values: Partial<BudgetForm> = {}): BudgetForm {
	return {
		key: 'HP2027',
		title: '',
		description: '',
		validFrom: '',
		incomeGroups: createIncomeGroupRows(),
		expenditureGroups: [group('G0001', [pot('SOMM', '500,10'), pot('WEIH', '199,90')])],
		...values
	};
}

describe('validateBudgetForm', () => {
	test('accepts a budget whose income differs from its expenditure, it only has to match to be approved', () => {
		expect(hasFormErrors(validateBudgetForm(form(), { isCreate: true }))).toBe(false);
	});

	test('counts empty amounts as 0', () => {
		const budget = form();
		budget.expenditureGroups[0].pots = [pot('SOMM', '')];
		expect(hasFormErrors(validateBudgetForm(budget, { isCreate: true }))).toBe(false);
	});

	test('reports invalid amounts on both sides', () => {
		const budget = form();
		const [income, expenditure] = [pot('SPEN', 'viel'), pot('SOMM', '1,2,3')];
		budget.incomeGroups[0].pots.push(income);
		budget.expenditureGroups[0].pots = [expenditure];

		const { table } = validateBudgetForm(budget, { isCreate: true });
		expect(table.pots[income.rowKey].amount).toBe('Ungültiger Betrag');
		expect(table.pots[expenditure.rowKey].amount).toBe('Ungültiger Betrag');
	});

	test('reports invalid and duplicate pot keys at the pots', () => {
		const budget = form();
		const [first, second, third] = [pot('SOMM', ''), pot('SOMM', ''), pot('zu lang', '')];
		budget.expenditureGroups[0].pots = [first, second, third];

		const { table } = validateBudgetForm(budget, { isCreate: true });
		expect(table.pots[first.rowKey].key).toBe('Schlüssel ist mehrfach vergeben');
		expect(table.pots[second.rowKey].key).toBe('Schlüssel ist mehrfach vergeben');
		expect(table.pots[third.rowKey].key).toBeDefined();
	});

	test('reports a pot key used on both sides', () => {
		const budget = form();
		const [income, expenditure] = [pot('SPEN', ''), pot('SPEN', '')];
		budget.incomeGroups[0].pots.push(income);
		budget.expenditureGroups[0].pots = [expenditure];

		const { table } = validateBudgetForm(budget, { isCreate: true });
		expect(table.pots[income.rowKey].key).toBe('Schlüssel ist mehrfach vergeben');
		expect(table.pots[expenditure.rowKey].key).toBe('Schlüssel ist mehrfach vergeben');
	});

	test('only checks the key of new budgets', () => {
		expect(validateBudgetForm(form({ key: '' }), { isCreate: true }).key).toBeDefined();
		expect(validateBudgetForm(form({ key: '' }), { isCreate: false }).key).toBeUndefined();
	});

	test('reports invalid, reserved and duplicate group keys', () => {
		const budget = form();
		const [reserved, first, second] = [group('G0000', []), group('1', []), group('1', [])];
		budget.expenditureGroups = [...budget.expenditureGroups, reserved, first, second];

		const { table } = validateBudgetForm(budget, { isCreate: true });
		expect(table.groups[reserved.rowKey].key).toBe('Ist für Töpfe ohne Gruppe reserviert');
		expect(table.groups[first.rowKey].key).toBe('Schlüssel ist mehrfach vergeben');
		expect(table.groups[second.rowKey].key).toBe('Schlüssel ist mehrfach vergeben');
	});

	test('accepts the same group key on both sides', () => {
		const budget = form();
		budget.incomeGroups.push(group('G0001', [pot('SPEN', '10')]));

		expect(hasFormErrors(validateBudgetForm(budget, { isCreate: true }))).toBe(false);
	});
});

test('potSum adds up the amounts of a side without rounding errors', () => {
	expect(potSum(form().expenditureGroups)).toBe(700);
	expect(potSum(form().incomeGroups)).toBe(0);
});

describe('toServerErrors', () => {
	test('shows an error of the API at the pot it belongs to', () => {
		const budget = form();
		const errors = toServerErrors('ExpenditureGroups[0].Pots[1].Amount', budget);
		expect(errors?.table.pots[budget.expenditureGroups[0].pots[1].rowKey]).toEqual({
			amount: 'Ungültige Eingabe'
		});
	});

	test('finds the pot on the side the API names', () => {
		const budget = form();
		const errors = toServerErrors('IncomeGroups[0].Pots[1].Name', budget);
		expect(errors?.table.pots[budget.incomeGroups[0].pots[1].rowKey]).toEqual({
			name: 'Ungültige Eingabe'
		});
	});

	test('counts the groups as sent, without an empty default group', () => {
		const budget = form();
		budget.expenditureGroups = [group('G0000', []), ...budget.expenditureGroups];
		const errors = toServerErrors('ExpenditureGroups[0].Name', budget);
		expect(errors?.table.groups[budget.expenditureGroups[1].rowKey]).toEqual({
			name: 'Ungültige Eingabe'
		});
	});

	test('ignores fields that are not part of the form', () => {
		expect(toServerErrors('ExpenditureGroups[5].Pots[0].Key', form())).toBeUndefined();
		expect(toServerErrors('ExpenditureGroups[0].Pots[0].Description', form())).toBeUndefined();
		expect(toServerErrors('Groups[0].Pots[0].Key', form())).toBeUndefined();
	});
});

test('rejectedSide names the side the API rejected as a whole', () => {
	expect(rejectedSide('IncomeGroups')).toBe('income');
	expect(rejectedSide('ExpenditureGroups')).toBe('expenditure');
	expect(rejectedSide('ExpenditureGroups[0].Key')).toBeUndefined();
});

test('toGroupInputs leaves out an empty default group', () => {
	expect(toGroupInputs([group('G0000', [])], 'expenditure')).toEqual([]);
});

test('toGroupInputs sends trimmed keys, amounts as numbers and empty names as null', () => {
	expect(toGroupInputs([group('G0001', [pot(' SOMM ', '500,10')])], 'expenditure')).toEqual([
		{
			key: 'G0001',
			name: 'Veranstaltungen',
			description: null,
			pots: [
				{
					key: 'SOMM',
					name: null,
					description: null,
					amount: 500.1,
					doReceiptsRequireApproval: false,
					cappedByKey: null
				}
			]
		}
	]);
});

test('toGroupInputs sends the fixed income pots of a new budget', () => {
	expect(toGroupInputs(createIncomeGroupRows(), 'income')[0].pots.map((sent) => sent.key)).toEqual(['Ueber', 'HRate']);
});

describe('validateBudgetForm checks the capping of the expenditure pots', () => {
	const capped = (key: string, cappedByKey: string | null) => ({ ...pot(key, '1'), cappedByKey });
	const cappingErrors = (pots: BudgetPotRow[]) => {
		const { table } = validateBudgetForm(form({ expenditureGroups: [group('G0000', pots)] }), { isCreate: true });
		return pots.map((p) => table.pots[p.rowKey]?.cappedBy);
	};

	test('accepts a chain of capping pots', () => {
		expect(cappingErrors([capped('A', 'B'), capped('B', 'C'), capped('C', null)])).toEqual([
			undefined,
			undefined,
			undefined
		]);
	});

	test('rejects a pot capping itself and an unknown pot', () => {
		expect(cappingErrors([capped('A', 'A'), capped('B', 'X')])).toEqual([
			'Ein Topf kann sich nicht selbst decken',
			'Diesen Ausgabentopf gibt es nicht im Plan'
		]);
	});

	test('marks the pots of a cycle, but not the pots leading into it', () => {
		expect(cappingErrors([capped('A', 'B'), capped('B', 'C'), capped('C', 'B')])).toEqual([
			undefined,
			'Die Deckelung ist zirkulär',
			'Die Deckelung ist zirkulär'
		]);
	});

	test('toServerErrors shows an error of the capping at the pot', () => {
		const pots = [capped('A', 'B'), capped('B', 'A')];
		const budget = form({ expenditureGroups: [group('G0000', pots)] });
		expect(toServerErrors('ExpenditureGroups[0].Pots[1].CappedByKey', budget)?.table.pots[pots[1].rowKey]).toEqual({
			cappedBy: 'Ungültige Eingabe'
		});
	});

	test('toGroupInputs sends the capping only for expenditure pots', () => {
		const groups = [group('G0000', [{ ...capped('A', 'B'), doReceiptsRequireApproval: true }])];
		expect(toGroupInputs(groups, 'expenditure')[0].pots[0]).toMatchObject({
			cappedByKey: 'B',
			doReceiptsRequireApproval: true
		});
		expect(toGroupInputs(groups, 'income')[0].pots[0].cappedByKey).toBeNull();
	});
});
