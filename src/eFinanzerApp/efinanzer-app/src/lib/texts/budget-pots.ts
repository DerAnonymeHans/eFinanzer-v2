import type { Budget, BudgetPot, ReceiptType } from '#lib/api/types.js';

/**
 * Keys of the income pots every budget has, see BudgetPot in the backend. Carryover receipts are always booked on the
 * first, BudgetInstallment receipts on the second.
 */
export const CARRY_OVER_POT_KEY = 'Ueber';
export const BUDGET_INSTALLMENTS_POT_KEY = 'HRate';

/** The pots every budget has on its income side, with the names suggested for a new budget */
export const FIXED_INCOME_POTS = [
	{ key: CARRY_OVER_POT_KEY, name: 'Übertrag' },
	{ key: BUDGET_INSTALLMENTS_POT_KEY, name: 'Haushaltsrate' }
];

export const isFixedIncomePot = (key: string) => FIXED_INCOME_POTS.some((pot) => pot.key === key);

/** The type of the receipts booked on a fixed income pot, undefined for all other pots */
export function fixedPotReceiptType(key: string): Exclude<ReceiptType, 'Standard'> | undefined {
	if (key === CARRY_OVER_POT_KEY) return 'Carryover';
	if (key === BUDGET_INSTALLMENTS_POT_KEY) return 'BudgetInstallment';
	return undefined;
}

/** Shown in front of the keys of pots, not part of the key itself */
export const POT_KEY_PREFIX = 'T-';

/** The key of a pot with its prefix, e.g. "T-GETR". The prefix is only shown, it is not part of the key */
export function formatPotKey(key: string): string {
	return `${POT_KEY_PREFIX}${key}`;
}

/** The key of a pot with its name, e.g. "T-GETR (Getränke)". Only the key if the name is unknown */
export function formatPot(pot: { key: string; name?: string | null }): string {
	return pot.name ? `${formatPotKey(pot.key)} (${pot.name})` : formatPotKey(pot.key);
}

/** Pots of a budget under a common heading, e.g. in a select */
export interface PotGroup {
	/** Unique in the budget, both sides may use the same group keys */
	id: string;
	heading: string;
	pots: BudgetPot[];
}

/** The pots of both sides of a budget by their groups, the income first. Empty without a budget. */
export function toPotGroups(budget: Budget | null | undefined): PotGroup[] {
	if (!budget) return [];
	return [
		...budget.incomeGroups.map((group) => ({
			id: `income-${group.key}`,
			heading: group.name ? `Einnahmen – ${group.name}` : 'Einnahmen',
			pots: group.pots
		})),
		...budget.expenditureGroups.map((group) => ({
			id: `expenditure-${group.key}`,
			heading: group.name ?? 'Ausgaben',
			pots: group.pots
		}))
	];
}
