/** Limits of the API, see BudgetValidation in the backend */
export const GROUP_KEY_MAX_LENGTH = 5;
export const GROUP_NAME_MAX_LENGTH = 150;
export const POT_KEY_MAX_LENGTH = 5;
export const POT_NAME_MAX_LENGTH = 150;

export interface GroupErrors {
	key?: string;
	name?: string;
}

export interface PotErrors {
	key?: string;
	name?: string;
	amount?: string;
	cappedBy?: string;
}

/** Errors of the groups and pots of the BudgetTable, by their row key */
export interface BudgetTableErrors {
	groups: Record<number, GroupErrors>;
	pots: Record<number, PotErrors>;
}

export const emptyTableErrors = (): BudgetTableErrors => ({
	groups: {},
	pots: {}
});
