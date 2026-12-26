import type { Budget } from '#lib/api/types.js';
import { FIXED_INCOME_POTS, isFixedIncomePot } from '#lib/texts/budget-pots.js';
import { formatAmountInput, parseAmount } from '#lib/texts/money.js';
import { suggestKey } from './key-suggestion.js';

/** The sides of a budget, each is shown in a BudgetTable of its own */
export type BudgetSide = 'income' | 'expenditure';

/** A pot of a budget as shown and edited in the BudgetTable, the amount as entered by the user */
export interface BudgetPotRow {
	/** Identifies the row while editing, the key itself can be changed */
	rowKey: number;
	key: string;
	/** The key was entered by the user, otherwise it is suggested from the name */
	keyManual: boolean;
	/** The pot already exists in the Haushaltsjahr, receipts may refer to its key, so it can't be changed */
	keyLocked: boolean;
	/** One of the income pots every budget has, it can't be removed */
	fixed: boolean;
	name: string;
	/** Not shown in the table yet, kept so saving does not drop it */
	description: string | null;
	/** Planned income or expenditure, depending on the side of the pot */
	amount: string;
	/** Every receipt of the pot requires an approval ("Sperrvermerk") */
	doReceiptsRequireApproval: boolean;
	/**
	 * Key of the expenditure pot of the same budget that covers the overspend of this pot ("gedeckelt durch"), null if
	 * the pot is not capped. Only expenditure pots can be capped.
	 */
	cappedByKey: string | null;
}

export interface BudgetGroupRow {
	rowKey: number;
	/** Identifies the group within its side of the budget, groups of different budgets with the same key are compared */
	key: string;
	/** The key was entered by the user, otherwise it is suggested from the name */
	keyManual: boolean;
	name: string;
	/** Not shown in the table yet, kept so saving does not drop it */
	description: string | null;
	pots: BudgetPotRow[];
}

/** The balances of a pot in the three states, see PotBalances */
export interface BalancesByState {
	planned: number;
	payable: number;
	booked: number;
}

/**
 * Sums of the receipt positions booked on a pot. Each includes the later states: planned is the sum of all
 * positions, payable leaves out the planned ones and booked only counts booked positions.
 *
 * The shown balances include the capping ("Deckelung"): a capped pot never spends more than its amount, its overspend
 * is added to the pot capping it. The balances without capping are only the receipts of the pot itself.
 */
export interface PotBalances extends BalancesByState {
	withoutCapping: BalancesByState;
}

/**
 * Columns a budget can show in the BudgetTable, next to the key and name of the pots. The amount is the planned income
 * or expenditure, the difference compares the one of a compared budget with the one of the reference.
 */
export type BudgetColumn =
	| 'description'
	| 'approval'
	| 'cappedBy'
	| 'amount'
	| 'difference'
	| 'plannedBalance'
	| 'payableBalance'
	| 'bookedBalance';

/** Order of the columns of a budget, whatever order they were chosen in */
export const BUDGET_COLUMN_ORDER: BudgetColumn[] = [
	'description',
	'approval',
	'cappedBy',
	'amount',
	'difference',
	'plannedBalance',
	'payableBalance',
	'bookedBalance'
];

/** Only expenditure pots can be capped, the income side never shows the column */
export const columnsOfSide = (columns: BudgetColumn[], side: BudgetSide) =>
	side === 'income' ? columns.filter((column) => column !== 'cappedBy') : columns;

export function sortColumns(columns: BudgetColumn[]): BudgetColumn[] {
	return BUDGET_COLUMN_ORDER.filter((column) => columns.includes(column));
}

/** A budget by its Haushaltsjahr and key */
export interface BudgetRef {
	fiscalYearKey: string;
	key: string;
}

/** One side of a budget shown in the BudgetTable */
export interface BudgetTableBudget {
	/** Shown above its columns when budgets are compared */
	label: string;
	groups: BudgetGroupRow[];
	/** Balances of its pots by their key, pots without one have no receipts yet */
	balances: Record<string, PotBalances>;
	columns: BudgetColumn[];
}

/**
 * Key of the group holding the pots without a visible group, see BudgetGroup.DefaultGroupKey in the backend. It is
 * always the first group and has no group row, so small budgets need no groups at all.
 */
export const DEFAULT_GROUP_KEY = 'G0000';

export const isDefaultGroup = (group: Pick<BudgetGroupRow, 'key'>) => group.key === DEFAULT_GROUP_KEY;

/**
 * Whether the group at the index is the default group of rows from toGroupRows. By position while editing, so a group
 * whose key is changed to the default key does not lose its group row.
 */
export const isDefaultGroupAt = (groups: BudgetGroupRow[], index: number) => index === 0 && isDefaultGroup(groups[0]);

let nextRowKey = 0;
export const createRowKey = () => nextRowKey++;

/**
 * The groups of a side with the default group first, it is added if the side has none.
 * @param keysLocked Whether the pots exist in the Haushaltsjahr being edited, so their keys can't be changed. Not
 * the case for a budget of another Haushaltsjahr used as template.
 */
export function toGroupRows(groups: Budget['incomeGroups'], { keysLocked = true } = {}): BudgetGroupRow[] {
	const rows = groups.map((group) => ({
		rowKey: createRowKey(),
		key: group.key,
		keyManual: true,
		name: group.name ?? '',
		description: group.description ?? null,
		pots: group.pots.map((pot) => ({
			rowKey: createRowKey(),
			key: pot.key,
			keyManual: true,
			keyLocked: keysLocked || isFixedIncomePot(pot.key),
			fixed: isFixedIncomePot(pot.key),
			name: pot.name,
			description: pot.description ?? null,
			amount: formatAmountInput(pot.amount),
			doReceiptsRequireApproval: pot.doReceiptsRequireApproval,
			cappedByKey: pot.cappedByKey ?? null
		}))
	}));
	const defaultGroup = rows.find(isDefaultGroup) ?? createDefaultGroupRow([]);
	return [defaultGroup, ...rows.filter((group) => !isDefaultGroup(group))];
}

/**
 * Balances of the pots by their key. By key, so a pot keeps its balance while editing and a new pot continuing one of
 * another budget of the Haushaltsjahr shows it too.
 */
export function balancesByPotKey(groups: Budget['incomeGroups']): Record<string, PotBalances> {
	return Object.fromEntries(
		groups.flatMap((group) =>
			group.pots.map((pot) => [
				pot.key,
				{
					planned: Number(pot.plannedBalanceWithCapping),
					payable: Number(pot.payableBalanceWithCapping),
					booked: Number(pot.bookedBalanceWithCapping),
					withoutCapping: {
						planned: Number(pot.plannedBalanceWithoutCapping),
						payable: Number(pot.payableBalanceWithoutCapping),
						booked: Number(pot.bookedBalanceWithoutCapping)
					}
				}
			])
		)
	);
}

/** The groups of a side of the budget */
export const groupsOf = (budget: Budget, side: BudgetSide) =>
	side === 'income' ? budget.incomeGroups : budget.expenditureGroups;

/** A side of a budget with its groups and pots as shown in the BudgetTable */
export function toTableBudget(
	budget: Budget,
	side: BudgetSide,
	label: string,
	columns: BudgetColumn[]
): BudgetTableBudget {
	const groups = groupsOf(budget, side);
	return {
		label,
		groups: toGroupRows(groups),
		balances: balancesByPotKey(groups),
		columns
	};
}

/** Sum of the planned amounts of all pots of a side of the budget */
export function plannedTotal(budget: Budget, side: BudgetSide): number {
	// In cents, so adding up amounts like 0,10 does not leave a rounding error
	const cents = groupsOf(budget, side)
		.flatMap((group) => group.pots)
		.reduce((sum, pot) => sum + Math.round(Number(pot.amount) * 100), 0);
	return cents / 100;
}

/** Invalid amounts count as 0 until corrected */
export const amountOf = (text: string) => parseAmount(text) ?? 0;

export function createPotRow(): BudgetPotRow {
	return {
		rowKey: createRowKey(),
		key: '',
		keyManual: false,
		keyLocked: false,
		fixed: false,
		name: '',
		description: null,
		amount: '',
		doReceiptsRequireApproval: false,
		cappedByKey: null
	};
}

/** The income side of a new budget: the pots every budget has, without a group */
export function createIncomeGroupRows(): BudgetGroupRow[] {
	return [
		createDefaultGroupRow(
			FIXED_INCOME_POTS.map((pot) => ({
				...createPotRow(),
				key: pot.key,
				keyManual: true,
				keyLocked: true,
				fixed: true,
				name: pot.name
			}))
		)
	];
}

export function createGroupRow(): BudgetGroupRow {
	return {
		rowKey: createRowKey(),
		key: '',
		keyManual: false,
		name: '',
		description: null,
		pots: [createPotRow()]
	};
}

export function createDefaultGroupRow(pots: BudgetPotRow[]): BudgetGroupRow {
	return {
		rowKey: createRowKey(),
		key: DEFAULT_GROUP_KEY,
		keyManual: true,
		name: '',
		description: null,
		pots
	};
}

/** Suggests the key from the name, as long as the user did not enter one and the key may be changed */
export function updateSuggestedKey(row: BudgetGroupRow | BudgetPotRow) {
	if (row.keyManual || ('keyLocked' in row && row.keyLocked)) return;
	row.key = suggestKey(row.name);
}

/** A key entered by the user is kept, clearing it lets the name suggest it again */
export function markKeyManual(row: BudgetGroupRow | BudgetPotRow) {
	row.keyManual = row.key.trim() !== '';
	if (!row.keyManual) updateSuggestedKey(row);
}

/** The pots of a budget by their key */
export function potsByKey(groups: BudgetGroupRow[]): Map<string, BudgetPotRow> {
	return new Map(groups.flatMap((group) => group.pots.map((pot) => [pot.key.trim(), pot])));
}

/** A row of the BudgetTable: a pot of at least one of the budgets */
export interface LayoutRow {
	/** Identifies the row in the table */
	id: string;
	potKey: string;
	/** The pot of the reference budget, undefined if only compared budgets have the pot */
	referencePot?: BudgetPotRow;
}

export interface LayoutGroup {
	id: string;
	/** Shown without a group row, see DEFAULT_GROUP_KEY */
	isDefault: boolean;
	/** Key of the group, empty for the pots only the compared budgets have while editing */
	key: string;
	name: string;
	/** The group of the reference budget, undefined if only compared budgets have the group */
	referenceGroup?: BudgetGroupRow;
	rows: LayoutRow[];
}

export type BudgetTableLayout = { grouped: true; groups: LayoutGroup[] } | { grouped: false; rows: LayoutRow[] };

/** Name of the group of the pots only the compared budgets have, while the reference is edited */
export const OTHER_POTS_GROUP_NAME = 'Nur in Vergleichsplänen';

/**
 * Whether the pots can be shown in groups: each pot has to be in the same group (by group key) in all budgets that
 * have it. A pot moved to another group in one of the budgets can't be shown in both.
 */
export function canGroup(budgets: BudgetGroupRow[][]): boolean {
	const groupKeyByPotKey = new Map<string, string>();
	for (const groups of budgets) {
		for (const group of groups) {
			for (const pot of group.pots) {
				const potKey = pot.key.trim();
				const groupKey = groupKeyByPotKey.get(potKey);
				if (groupKey !== undefined && groupKey !== group.key) return false;
				groupKeyByPotKey.set(potKey, group.key);
			}
		}
	}
	return true;
}

/**
 * The rows of the BudgetTable: the union of the pots of all budgets (by key), the pots of the reference first.
 *
 * While the reference is edited it is always grouped by its own groups, so pots can be added to them. The pots only the
 * compared budgets have are then shown in a group of their own at the end.
 */
export function buildLayout(
	reference: BudgetGroupRow[],
	comparisons: BudgetGroupRow[][],
	editable: boolean
): BudgetTableLayout {
	if (editable) return buildEditLayout(reference, comparisons);

	const budgets = [reference, ...comparisons];
	const toRow = (pot: BudgetPotRow, isReference: boolean): LayoutRow => ({
		id: `pot-${pot.key.trim()}`,
		potKey: pot.key.trim(),
		referencePot: isReference ? pot : undefined
	});

	if (!canGroup(budgets)) {
		const seen = new Set<string>();
		const rows: LayoutRow[] = [];
		budgets.forEach((groups, index) => {
			for (const pot of groups.flatMap((group) => group.pots)) {
				if (seen.has(pot.key.trim())) continue;
				seen.add(pot.key.trim());
				rows.push(toRow(pot, index === 0));
			}
		});
		return { grouped: false, rows };
	}

	// Every pot is in the same group everywhere, so a pot is only seen in one group
	const seen = new Set<string>();
	const groupsByKey = new Map<string, LayoutGroup>();
	budgets.forEach((groups, index) => {
		for (const group of groups) {
			let layoutGroup = groupsByKey.get(group.key);
			if (!layoutGroup) {
				layoutGroup = {
					id: `group-${group.key}`,
					isDefault: isDefaultGroup(group),
					key: group.key,
					name: group.name,
					rows: []
				};
				groupsByKey.set(group.key, layoutGroup);
			}
			if (index === 0) layoutGroup.referenceGroup = group;
			// The name of the reference wins, a compared budget only fills in a missing one
			if (!layoutGroup.name) layoutGroup.name = group.name;

			for (const pot of group.pots) {
				if (seen.has(pot.key.trim())) continue;
				seen.add(pot.key.trim());
				layoutGroup.rows.push(toRow(pot, index === 0));
			}
		}
	});
	// The default group comes first even if only a compared budget has it
	const layoutGroups = [...groupsByKey.values()];
	return {
		grouped: true,
		groups: [...layoutGroups.filter((g) => g.isDefault), ...layoutGroups.filter((g) => !g.isDefault)]
	};
}

function buildEditLayout(reference: BudgetGroupRow[], comparisons: BudgetGroupRow[][]): BudgetTableLayout {
	// By row key, the key of a pot changes while it is typed
	const groups: LayoutGroup[] = reference.map((group, index) => ({
		id: `group-${group.rowKey}`,
		isDefault: isDefaultGroupAt(reference, index),
		key: group.key,
		name: group.name,
		referenceGroup: group,
		rows: group.pots.map((pot) => ({
			id: `pot-${pot.rowKey}`,
			potKey: pot.key.trim(),
			referencePot: pot
		}))
	}));

	const seen = new Set(reference.flatMap((group) => group.pots.map((pot) => pot.key.trim())));
	const otherRows: LayoutRow[] = [];
	for (const pot of comparisons.flat().flatMap((group) => group.pots)) {
		const potKey = pot.key.trim();
		if (seen.has(potKey)) continue;
		seen.add(potKey);
		otherRows.push({ id: `other-${potKey}`, potKey });
	}
	if (otherRows.length > 0) {
		groups.push({
			id: 'other',
			isDefault: false,
			key: '',
			name: OTHER_POTS_GROUP_NAME,
			rows: otherRows
		});
	}

	return { grouped: true, groups };
}

/**
 * How many pots of the groups get a running number, all except the fixed income pots. The expenditure side continues
 * the numbers after the income side, so a pot has the same number in the BudgetTable and when choosing it for a receipt.
 */
export function numberedPotCount(groups: BudgetGroupRow[]): number {
	return groups.flatMap((group) => group.pots).filter((pot) => !isFixedIncomePot(pot.key.trim())).length;
}
