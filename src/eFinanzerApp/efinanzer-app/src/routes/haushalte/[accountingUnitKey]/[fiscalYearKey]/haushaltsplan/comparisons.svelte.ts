import type { Budget, FiscalYear } from '#lib/api/types.js';
import {
	toTableBudget,
	type BudgetColumn,
	type BudgetRef,
	type BudgetTableBudget
} from '#lib/components/budget-table/budget-rows.js';

/** Columns of a budget when it is added for comparison, the user can choose others */
const DEFAULT_COMPARISON_COLUMNS: BudgetColumn[] = ['expenditureAmount', 'plannedBalance'];

/** The budgets compared with the one shown on a page, kept by the page so they survive reloading that budget */
export class BudgetComparisons {
	/** The compared budgets with the Haushaltsjahr and key they were loaded by */
	entries = $state<(BudgetRef & { budget: BudgetTableBudget })[]>([]);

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

	get budgets(): BudgetTableBudget[] {
		return this.entries.map((entry) => entry.budget);
	}

	add = (budget: Budget, fiscalYearKey: string) => {
		const name = budget.title?.trim() || budget.key;
		const yearName =
			fiscalYearKey === this.#fiscalYearKey()
				? undefined
				: (this.#fiscalYears().find((year) => year.key === fiscalYearKey)?.name ?? fiscalYearKey);
		const label = yearName ? `${name} (${yearName})` : name;
		this.entries.push({
			fiscalYearKey,
			key: budget.key,
			budget: toTableBudget(budget, label, DEFAULT_COMPARISON_COLUMNS)
		});
	};

	remove = (index: number) => {
		this.entries.splice(index, 1);
	};

	setColumns = (index: number, columns: BudgetColumn[]) => {
		this.entries[index].budget.columns = columns;
	};
}
