import { untrack } from 'svelte';
import { page } from '$app/state';
import apiClient from '#lib/api/client.js';
import type { Budget, FiscalYear } from '#lib/api/types.js';
import { replaceUrlParams } from '#lib/navigation/replace-url-params.js';
import {
	toTableBudget,
	type BudgetColumn,
	type BudgetRef,
	type BudgetSide,
	type BudgetTableBudget
} from '#lib/components/budget-table/budget-rows.js';
import { DEFAULT_COMPARISON_COLUMNS, decodeComparisonState, encodeComparisonState } from './budget-comparison-url.js';

/** The budgets compared with the one shown on a page, kept by the page so they survive reloading that budget */
export class BudgetComparisons {
	/** The compared budgets with the Haushaltsjahr and key they were loaded by, both of their sides show the same columns */
	entries = $state<(BudgetRef & Record<BudgetSide, BudgetTableBudget>)[]>([]);

	/**
	 * Columns of the budget of the page as chosen by the user, undefined while it shows the default of its page. Kept
	 * here next to the compared budgets, so both end up in the URL.
	 */
	referenceColumns = $state<BudgetColumn[]>();

	readonly #fiscalYearKey: () => string;
	readonly #fiscalYears: () => FiscalYear[];

	/**
	 * @param fiscalYearKey The Haushaltsjahr of the page, budgets of other ones are labeled with theirs
	 * @param fiscalYears The Haushaltsjahre of the Haushalt, for their names
	 */
	constructor(fiscalYearKey: () => string, fiscalYears: () => FiscalYear[]) {
		this.#fiscalYearKey = fiscalYearKey;
		this.#fiscalYears = fiscalYears;
	}

	/** The given side of the compared budgets */
	budgets = (side: BudgetSide): BudgetTableBudget[] => this.entries.map((entry) => entry[side]);

	add = (budget: Budget, fiscalYearKey: string, columns: BudgetColumn[] = DEFAULT_COMPARISON_COLUMNS) => {
		const name = budget.title?.trim() || budget.key;
		const yearName =
			fiscalYearKey === this.#fiscalYearKey()
				? undefined
				: (this.#fiscalYears().find((year) => year.key === fiscalYearKey)?.name ?? fiscalYearKey);
		const label = yearName ? `${name} (${yearName})` : name;
		this.entries.push({
			fiscalYearKey,
			key: budget.key,
			income: toTableBudget(budget, 'income', label, columns),
			expenditure: toTableBudget(budget, 'expenditure', label, columns)
		});
	};

	remove = (index: number) => {
		this.entries.splice(index, 1);
	};

	setColumns = (index: number, columns: BudgetColumn[]) => {
		this.entries[index].income.columns = columns;
		this.entries[index].expenditure.columns = columns;
	};
}

/** Holds the compared budgets and the chosen columns, so reloading and links show the same tables again */
const COMPARISON_PARAM = 'vergleich';

/**
 * Keeps the compared budgets and the chosen columns in the URL of the page: restores them from it once and writes
 * every change back. Has to be called while the page is created.
 * @param path Resolved path of the page
 */
export function syncComparisonsWithUrl(
	comparisons: BudgetComparisons,
	options: { accountingUnitKey: () => string; fiscalYearKey: () => string; path: () => string }
) {
	const initial = untrack(() =>
		decodeComparisonState(page.url.searchParams.get(COMPARISON_PARAM), options.fiscalYearKey())
	);
	/** Nothing is written while the budgets of the URL are loaded, the parameter would lose them */
	let restored = $state(!initial || initial.plans.length === 0);

	if (initial) {
		comparisons.referenceColumns = initial.referenceColumns;
		if (initial.plans.length > 0) void restore(initial.plans);
	}

	async function restore(plans: NonNullable<typeof initial>['plans']) {
		const accountingUnitKey = untrack(options.accountingUnitKey);
		try {
			// Budgets that no longer exist or can't be loaded are left out
			const budgets = await Promise.all(
				plans.map((plan) =>
					apiClient
						.GET('/api/manage-budgets/get-budget', {
							params: { query: { accountingUnitKey, fiscalYearKey: plan.fiscalYearKey, key: plan.key } }
						})
						.then(({ data, response }) => (response.ok ? data : undefined))
						.catch(() => undefined)
				)
			);
			budgets.forEach((budget, index) => {
				if (budget) comparisons.add(budget, plans[index].fiscalYearKey, plans[index].columns);
			});
		} finally {
			restored = true;
		}
	}

	$effect(() => {
		if (!restored) return;
		const value = encodeComparisonState(
			{
				referenceColumns: comparisons.referenceColumns,
				plans: comparisons.entries.map((entry) => ({
					fiscalYearKey: entry.fiscalYearKey,
					key: entry.key,
					columns: entry.income.columns
				}))
			},
			options.fiscalYearKey()
		);
		const path = options.path();
		untrack(() =>
			replaceUrlParams(path, (params) => {
				if (value) params.set(COMPARISON_PARAM, value);
				else params.delete(COMPARISON_PARAM);
			})
		);
	});
}
