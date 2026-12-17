import { sortColumns, type BudgetColumn, type BudgetRef } from '#lib/components/budget-table/budget-rows.js';

/** Columns of a budget when it is added for comparison, the user can choose others */
export const DEFAULT_COMPARISON_COLUMNS: BudgetColumn[] = ['amount', 'difference'];

/** What the tables of a budget page show next to the budget itself, kept in the URL */
export interface ComparisonUrlState {
	/** Columns of the budget of the page, undefined for the default of the page */
	referenceColumns?: BudgetColumn[];
	/** The compared budgets in their order, with their columns */
	plans: (BudgetRef & { columns: BudgetColumn[] })[];
}

/** One character per column, so the parameter stays short */
const COLUMN_CODES: Record<BudgetColumn, string> = {
	description: 'b',
	approval: 's',
	cappedBy: 'k',
	amount: 'a',
	difference: 'd',
	plannedBalance: 'p',
	payableBalance: 'z',
	// Named "erledigt" before, links keep working
	bookedBalance: 'e'
};
const COLUMNS_BY_CODE = new Map(Object.entries(COLUMN_CODES).map(([column, code]) => [code, column as BudgetColumn]));

/**
 * The JSON in the parameter. A plan is only its key if it is of the Haushaltsjahr of the page and shows the default
 * columns, otherwise key, columns (empty for the default) and, if it differs, its Haushaltsjahr.
 */
interface EncodedState {
	c?: string;
	p?: (string | [key: string, columns: string, fiscalYearKey?: string])[];
}

const encodeColumns = (columns: BudgetColumn[]) => columns.map((column) => COLUMN_CODES[column]).join('');

/** Unknown characters are ignored, e.g. of a link made by a later version */
function decodeColumns(codes: string): BudgetColumn[] {
	return sortColumns([...codes].map((code) => COLUMNS_BY_CODE.get(code)).filter((column) => column !== undefined));
}

const sameColumns = (first: BudgetColumn[], second: BudgetColumn[]) => encodeColumns(first) === encodeColumns(second);

/** Base64 without the characters that would have to be escaped in a URL */
function toBase64Url(text: string): string {
	const binary = String.fromCharCode(...new TextEncoder().encode(text));
	return btoa(binary).replaceAll('+', '-').replaceAll('/', '_').replace(/=+$/, '');
}

function fromBase64Url(text: string): string {
	const binary = atob(text.replaceAll('-', '+').replaceAll('_', '/'));
	return new TextDecoder().decode(Uint8Array.from(binary, (char) => char.charCodeAt(0)));
}

/**
 * The value of the URL parameter, undefined if everything is the default so no parameter is needed.
 * @param fiscalYearKey The Haushaltsjahr of the page, plans of it are stored without theirs
 */
export function encodeComparisonState(state: ComparisonUrlState, fiscalYearKey: string): string | undefined {
	const encoded: EncodedState = {};
	if (state.referenceColumns) encoded.c = encodeColumns(state.referenceColumns);
	if (state.plans.length > 0) {
		encoded.p = state.plans.map((plan) => {
			const columns = sameColumns(plan.columns, DEFAULT_COMPARISON_COLUMNS) ? '' : encodeColumns(plan.columns);
			if (plan.fiscalYearKey !== fiscalYearKey) return [plan.key, columns, plan.fiscalYearKey];
			return columns ? [plan.key, columns] : plan.key;
		});
	}
	if (encoded.c === undefined && encoded.p === undefined) return undefined;
	return toBase64Url(JSON.stringify(encoded));
}

/**
 * The state of a URL parameter, undefined if it is missing or not readable. Links are typed and shared, so anything
 * unexpected in it is left out instead of failing.
 */
export function decodeComparisonState(value: string | null, fiscalYearKey: string): ComparisonUrlState | undefined {
	if (!value) return undefined;

	let encoded: EncodedState;
	try {
		encoded = JSON.parse(fromBase64Url(value)) as EncodedState;
	} catch {
		return undefined;
	}
	if (typeof encoded !== 'object' || encoded === null) return undefined;

	const state: ComparisonUrlState = { plans: [] };

	if (typeof encoded.c === 'string') {
		// The budget of the page always shows its amounts and has nothing to differ from
		const columns = decodeColumns(encoded.c).filter((column) => column !== 'difference');
		state.referenceColumns = sortColumns([...columns, 'amount']);
	}

	const seen = new Set<string>();
	for (const plan of Array.isArray(encoded.p) ? encoded.p : []) {
		const [key, codes, planFiscalYearKey] = typeof plan === 'string' ? [plan] : Array.isArray(plan) ? plan : [];
		if (typeof key !== 'string' || !key) continue;
		const year = typeof planFiscalYearKey === 'string' && planFiscalYearKey ? planFiscalYearKey : fiscalYearKey;
		if (seen.has(`${year}/${key}`)) continue;
		seen.add(`${year}/${key}`);

		const columns = typeof codes === 'string' ? decodeColumns(codes) : [];
		state.plans.push({
			fiscalYearKey: year,
			key,
			columns: columns.length > 0 ? columns : DEFAULT_COMPARISON_COLUMNS
		});
	}

	return state;
}

/** The given columns, or undefined if they are the default so they don't have to be kept in the URL */
export function nonDefaultColumns(columns: BudgetColumn[], defaults: BudgetColumn[]): BudgetColumn[] | undefined {
	return sameColumns(columns, defaults) ? undefined : columns;
}
