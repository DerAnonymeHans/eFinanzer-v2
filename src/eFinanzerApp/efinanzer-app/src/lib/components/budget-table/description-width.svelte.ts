/** Width of the description columns of the BudgetTable in px, the default is the former fixed w-40 */
export const DESCRIPTION_WIDTH_DEFAULT = 160;
export const DESCRIPTION_WIDTH_MIN = 80;
export const DESCRIPTION_WIDTH_MAX = 640;

const STORAGE_KEY = 'budget-table.description-width';

export const clampDescriptionWidth = (width: number) =>
	Math.round(Math.min(DESCRIPTION_WIDTH_MAX, Math.max(DESCRIPTION_WIDTH_MIN, width)));

/** Only a convenience: the storage may be unavailable, e.g. in a private window, then the default is used */
function load(): number {
	try {
		const stored = Number(localStorage.getItem(STORAGE_KEY));
		return stored ? clampDescriptionWidth(stored) : DESCRIPTION_WIDTH_DEFAULT;
	} catch {
		return DESCRIPTION_WIDTH_DEFAULT;
	}
}

/**
 * Width chosen by the user for all description columns, shared by the tables of both sides and all budgets so they
 * stay in line, and kept for the next visit
 */
export const descriptionWidth = $state({ current: load() });

export function setDescriptionWidth(width: number) {
	descriptionWidth.current = clampDescriptionWidth(width);
	try {
		localStorage.setItem(STORAGE_KEY, String(descriptionWidth.current));
	} catch {
		// Not kept for the next visit, the width still applies now
	}
}
