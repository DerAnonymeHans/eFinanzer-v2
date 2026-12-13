import type { BudgetGroupInput } from '#lib/api/types.js';
import { parseAmount } from '#lib/texts/money.js';
import { validateKey, validateMaxLength } from '#lib/texts/validation.js';
import { emptyToNull } from '#lib/utils.js';
import {
	amountOf,
	DEFAULT_GROUP_KEY,
	isDefaultGroupAt,
	type BudgetGroupRow
} from '#lib/components/budget-table/budget-rows.js';
import {
	emptyTableErrors,
	GROUP_KEY_MAX_LENGTH,
	GROUP_NAME_MAX_LENGTH,
	POT_KEY_MAX_LENGTH,
	POT_NAME_MAX_LENGTH,
	type GroupErrors,
	type PotErrors,
	type BudgetTableErrors
} from '#lib/components/budget-table/budget-table-errors.js';

/** Limits of the API, see BudgetValidation in the backend */
export const KEY_MAX_LENGTH = 10;
export const TITLE_MAX_LENGTH = 50;

export interface BudgetForm {
	key: string;
	title: string;
	description: string;
	/** ISO date, empty while not set */
	validFrom: string;
	expectedAmount: string;
	groups: BudgetGroupRow[];
}

export interface BudgetFormErrors {
	key?: string;
	title?: string;
	expectedAmount?: string;
	table: BudgetTableErrors;
}

const hasErrors = (errors: object) => Object.values(errors).some(Boolean);

export function hasFormErrors(errors: BudgetFormErrors): boolean {
	return (
		!!errors.key ||
		!!errors.title ||
		!!errors.expectedAmount ||
		Object.values(errors.table.groups).some(hasErrors) ||
		Object.values(errors.table.pots).some(hasErrors)
	);
}

/** Sum of the expenditures of all pots. Invalid amounts count as 0 until corrected */
export function potSum(groups: BudgetGroupRow[]): number {
	// In cents, so adding up amounts like 0,10 does not leave a rounding error
	const cents = groups
		.flatMap((group) => group.pots)
		.reduce((sum, pot) => sum + Math.round(amountOf(pot.expenditureAmount) * 100), 0);
	return cents / 100;
}

/**
 * Budgets may be incomplete until they are approved, so only what the API rejects is checked: the limits, unique pot
 * keys and the expected amount matching the sum of the pots. An empty amount counts as 0.
 */
export function validateBudgetForm(form: BudgetForm, { isCreate }: { isCreate: boolean }): BudgetFormErrors {
	const table = emptyTableErrors();

	const groupKeyCounts = new Map<string, number>();
	for (const group of form.groups)
		groupKeyCounts.set(group.key.trim(), (groupKeyCounts.get(group.key.trim()) ?? 0) + 1);

	const potKeyCounts = new Map<string, number>();
	for (const pot of form.groups.flatMap((group) => group.pots)) {
		potKeyCounts.set(pot.key.trim(), (potKeyCounts.get(pot.key.trim()) ?? 0) + 1);
	}

	for (const [index, group] of form.groups.entries()) {
		// The default group has no group row, its key and name can't be changed
		if (!isDefaultGroupAt(form.groups, index)) {
			const key = group.key.trim();
			const groupErrors: GroupErrors = {
				key:
					validateKey(key, GROUP_KEY_MAX_LENGTH) ??
					(key === DEFAULT_GROUP_KEY ? 'Ist für Töpfe ohne Gruppe reserviert' : undefined) ??
					((groupKeyCounts.get(key) ?? 0) > 1 ? 'Schlüssel ist mehrfach vergeben' : undefined),
				name: validateMaxLength(group.name.trim(), GROUP_NAME_MAX_LENGTH)
			};
			if (hasErrors(groupErrors)) table.groups[group.rowKey] = groupErrors;
		}

		for (const pot of group.pots) {
			const key = pot.key.trim();
			const amount = pot.expenditureAmount.trim();
			const errors: PotErrors = {
				key:
					validateKey(key, POT_KEY_MAX_LENGTH) ??
					((potKeyCounts.get(key) ?? 0) > 1 ? 'Schlüssel ist mehrfach vergeben' : undefined),
				name: validateMaxLength(pot.name.trim(), POT_NAME_MAX_LENGTH),
				expenditureAmount: amount && parseAmount(amount) === undefined ? 'Ungültiger Betrag' : undefined
			};
			if (hasErrors(errors)) table.pots[pot.rowKey] = errors;
		}
	}

	return {
		key: isCreate ? validateKey(form.key.trim(), KEY_MAX_LENGTH) : undefined,
		title: validateMaxLength(form.title.trim(), TITLE_MAX_LENGTH),
		expectedAmount: validateExpectedAmount(form),
		table
	};
}

function validateExpectedAmount(form: BudgetForm): string | undefined {
	const text = form.expectedAmount.trim();
	const expected = text ? parseAmount(text) : 0;
	if (expected === undefined) return 'Ungültiger Betrag';
	const sum = potSum(form.groups);
	if (Math.round(expected * 100) !== Math.round(sum * 100)) {
		return `Muss der Summe der Töpfe entsprechen (${sum.toLocaleString('de-DE', { style: 'currency', currency: 'EUR' })})`;
	}
	return undefined;
}

/**
 * Shows an InvalidInputError of the API at its field, e.g. "Groups[1].Pots[0].Key". Undefined if the field is not
 * part of the form.
 */
export function toServerErrors(field: string, form: BudgetForm): BudgetFormErrors | undefined {
	const message = 'Ungültige Eingabe';
	const errors: BudgetFormErrors = { table: emptyTableErrors() };
	if (field === 'Key') errors.key = message;
	else if (field === 'Title') errors.title = message;
	else if (field === 'ExpectedAmount') errors.expectedAmount = 'Muss der Summe der Töpfe entsprechen';
	else {
		const match = /^Groups\[(\d+)\](?:\.Pots\[(\d+)\])?\.(\w+)$/.exec(field);
		// The index is the one of the sent groups, which may leave out the default group
		const sent = sentGroups(form.groups);
		const group = match ? sent[Number(match[1])] : undefined;
		if (!match || !group) return undefined;

		if (match[2] === undefined) {
			const groupField = ({ Key: 'key', Name: 'name' } as const)[match[3] as 'Key' | 'Name'];
			if (!groupField || isDefaultGroupAt(form.groups, form.groups.indexOf(group))) return undefined;
			errors.table.groups[group.rowKey] = { [groupField]: message };
		} else {
			const pot = group.pots[Number(match[2])];
			const potField = ({ Key: 'key', Name: 'name', Expenditure: 'expenditureAmount' } as const)[
				match[3] as 'Key' | 'Name' | 'Expenditure'
			];
			if (!pot || !potField) return undefined;
			errors.table.pots[pot.rowKey] = { [potField]: message };
		}
	}
	return errors;
}

/** The groups that are sent to the API, an empty default group is left out */
function sentGroups(groups: BudgetGroupRow[]): BudgetGroupRow[] {
	return groups.filter((group, index) => !isDefaultGroupAt(groups, index) || group.pots.length > 0);
}

/** The groups and pots as sent to the API */
export function toGroupInputs(groups: BudgetGroupRow[]): BudgetGroupInput[] {
	return sentGroups(groups).map((group) => ({
		key: group.key.trim(),
		name: emptyToNull(group.name),
		description: emptyToNull(group.description),
		pots: group.pots.map((pot) => ({
			key: pot.key.trim(),
			name: emptyToNull(pot.name),
			description: emptyToNull(pot.description),
			expenditure: amountOf(pot.expenditureAmount),
			isDefault: pot.isDefault
		}))
	}));
}
