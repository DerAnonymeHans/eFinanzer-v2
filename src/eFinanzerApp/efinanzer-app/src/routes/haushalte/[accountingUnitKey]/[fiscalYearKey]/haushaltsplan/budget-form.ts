import type { BudgetGroupInput } from '#lib/api/types.js';
import { parseAmount } from '#lib/texts/money.js';
import { validateKey, validateMaxLength } from '#lib/texts/validation.js';
import { emptyToNull } from '#lib/utils.js';
import {
	amountOf,
	DEFAULT_GROUP_KEY,
	isDefaultGroupAt,
	type BudgetGroupRow,
	type BudgetPotRow,
	type BudgetSide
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
	incomeGroups: BudgetGroupRow[];
	expenditureGroups: BudgetGroupRow[];
}

export interface BudgetFormErrors {
	key?: string;
	title?: string;
	/** Errors of the groups and pots of both sides, their row keys are unique across the sides */
	table: BudgetTableErrors;
}

const hasErrors = (errors: object) => Object.values(errors).some(Boolean);

export function hasFormErrors(errors: BudgetFormErrors): boolean {
	return (
		!!errors.key ||
		!!errors.title ||
		Object.values(errors.table.groups).some(hasErrors) ||
		Object.values(errors.table.pots).some(hasErrors)
	);
}

/** Sum of the amounts of all pots of a side. Invalid amounts count as 0 until corrected */
export function potSum(groups: BudgetGroupRow[]): number {
	// In cents, so adding up amounts like 0,10 does not leave a rounding error
	const cents = groups
		.flatMap((group) => group.pots)
		.reduce((sum, pot) => sum + Math.round(amountOf(pot.amount) * 100), 0);
	return cents / 100;
}

/**
 * Budgets may be incomplete until they are approved, so only what the API rejects is checked: the limits and unique
 * keys. Income and expenditure only have to match once the budget is approved. An empty amount counts as 0.
 */
export function validateBudgetForm(form: BudgetForm, { isCreate }: { isCreate: boolean }): BudgetFormErrors {
	const table = emptyTableErrors();

	// A pot is on one side only, so its key has to be unique across both
	const potKeyCounts = new Map<string, number>();
	for (const pot of [...form.incomeGroups, ...form.expenditureGroups].flatMap((group) => group.pots)) {
		potKeyCounts.set(pot.key.trim(), (potKeyCounts.get(pot.key.trim()) ?? 0) + 1);
	}

	validateGroups(form.incomeGroups, potKeyCounts, table);
	validateGroups(form.expenditureGroups, potKeyCounts, table);
	validateCapping(form.expenditureGroups, table);

	return {
		key: isCreate ? validateKey(form.key.trim(), KEY_MAX_LENGTH) : undefined,
		title: validateMaxLength(form.title.trim(), TITLE_MAX_LENGTH),
		table
	};
}

/** Adds the errors of the groups and pots of a side to the table errors */
function validateGroups(groups: BudgetGroupRow[], potKeyCounts: Map<string, number>, table: BudgetTableErrors) {
	// Both sides may use the same group keys
	const groupKeyCounts = new Map<string, number>();
	for (const group of groups) groupKeyCounts.set(group.key.trim(), (groupKeyCounts.get(group.key.trim()) ?? 0) + 1);

	for (const [index, group] of groups.entries()) {
		// The default group has no group row, its key and name can't be changed
		if (!isDefaultGroupAt(groups, index)) {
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
			const amount = pot.amount.trim();
			const errors: PotErrors = {
				key:
					validateKey(key, POT_KEY_MAX_LENGTH) ??
					((potKeyCounts.get(key) ?? 0) > 1 ? 'Schlüssel ist mehrfach vergeben' : undefined),
				name: validateMaxLength(pot.name.trim(), POT_NAME_MAX_LENGTH),
				amount: amount && parseAmount(amount) === undefined ? 'Ungültiger Betrag' : undefined
			};
			if (hasErrors(errors)) table.pots[pot.rowKey] = errors;
		}
	}
}

/**
 * A pot can be capped by another expenditure pot of the budget, see BudgetValidation.ValidateCapping in the backend.
 * Every pot has at most one capping pot, so following the chain from every pot finds the cycles.
 */
function validateCapping(groups: BudgetGroupRow[], table: BudgetTableErrors) {
	const pots = groups.flatMap((group) => group.pots);
	const cappedByKeyByPotKey = new Map(pots.map((pot) => [pot.key.trim(), pot.cappedByKey || null]));
	const setError = (pot: BudgetPotRow, cappedBy: string) =>
		(table.pots[pot.rowKey] = { ...table.pots[pot.rowKey], cappedBy });

	for (const pot of pots) {
		const key = pot.key.trim();
		if (!pot.cappedByKey) continue;
		if (pot.cappedByKey === key) setError(pot, 'Ein Topf kann sich nicht selbst decken');
		else if (!cappedByKeyByPotKey.has(pot.cappedByKey)) setError(pot, 'Diesen Ausgabentopf gibt es nicht im Plan');
		else {
			// Only the pots of the cycle are marked, not the ones leading into it
			const chain = new Set<string>([key]);
			for (let next = cappedByKeyByPotKey.get(key); next && !chain.has(next); next = cappedByKeyByPotKey.get(next)) {
				chain.add(next);
				if (cappedByKeyByPotKey.get(next) === key) {
					setError(pot, 'Die Deckelung ist zirkulär');
					break;
				}
			}
		}
	}
}

/**
 * Shows an InvalidInputError of the API at its field, e.g. "ExpenditureGroups[1].Pots[0].Key". Undefined if the field
 * is not part of the form.
 */
export function toServerErrors(field: string, form: BudgetForm): BudgetFormErrors | undefined {
	const message = 'Ungültige Eingabe';
	const errors: BudgetFormErrors = { table: emptyTableErrors() };
	if (field === 'Key') errors.key = message;
	else if (field === 'Title') errors.title = message;
	else {
		const match = /^(Income|Expenditure)Groups\[(\d+)\](?:\.Pots\[(\d+)\])?\.(\w+)$/.exec(field);
		if (!match) return undefined;
		const groups = match[1] === 'Income' ? form.incomeGroups : form.expenditureGroups;
		// The index is the one of the sent groups, which may leave out the default group
		const group = sentGroups(groups)[Number(match[2])];
		if (!group) return undefined;

		if (match[3] === undefined) {
			const groupField = ({ Key: 'key', Name: 'name' } as const)[match[4] as 'Key' | 'Name'];
			if (!groupField || isDefaultGroupAt(groups, groups.indexOf(group))) return undefined;
			errors.table.groups[group.rowKey] = { [groupField]: message };
		} else {
			const pot = group.pots[Number(match[3])];
			const potField = ({ Key: 'key', Name: 'name', Amount: 'amount', CappedByKey: 'cappedBy' } as const)[
				match[4] as 'Key' | 'Name' | 'Amount' | 'CappedByKey'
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

/**
 * The side whose groups the API rejected as a whole, e.g. because one of its pots is on the other side in another
 * budget of the Haushaltsjahr. Undefined for errors of other fields.
 */
export function rejectedSide(field: string): BudgetSide | undefined {
	if (field === 'IncomeGroups') return 'income';
	if (field === 'ExpenditureGroups') return 'expenditure';
	return undefined;
}

/** The groups and pots of a side as sent to the API, only expenditure pots can be capped */
export function toGroupInputs(groups: BudgetGroupRow[], side: BudgetSide): BudgetGroupInput[] {
	return sentGroups(groups).map((group) => ({
		key: group.key.trim(),
		name: emptyToNull(group.name),
		description: emptyToNull(group.description),
		pots: group.pots.map((pot) => ({
			key: pot.key.trim(),
			name: emptyToNull(pot.name),
			description: emptyToNull(pot.description),
			amount: amountOf(pot.amount),
			doReceiptsRequireApproval: pot.doReceiptsRequireApproval,
			cappedByKey: side === 'expenditure' ? pot.cappedByKey : null
		}))
	}));
}
