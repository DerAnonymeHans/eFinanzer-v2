import apiClient from '#lib/api/client.js';
import type { LoadFunctionResult } from '#lib/api/data-loading.svelte.js';
import type { Budget, BudgetListItem } from '#lib/api/types.js';

/** The API allows at most 100, a Haushaltsjahr has far fewer budgets */
const PAGE_SIZE = 100;

/** Data with the Haushaltsjahr it belongs to, so data of the previous one is never shown while loading */
export interface ForFiscalYear<T> {
	fiscalYearKey: string;
	value: T;
}

/** The budgets of the Haushaltsjahr, latest start date first */
export async function fetchFiscalYearBudgets(
	accountingUnitKey: string,
	fiscalYearKey: string
): LoadFunctionResult<ForFiscalYear<BudgetListItem[]>> {
	const { data, response } = await apiClient.GET('/api/manage-budgets/list-budgets', {
		params: {
			query: {
				accountingUnitKey,
				FiscalYearKey: fiscalYearKey,
				PageSize: PAGE_SIZE
			}
		}
	});
	if (response.ok && data) return { value: { fiscalYearKey, value: data.items } };
	if (response.status === 403)
		return {
			error: 'Für die Haushaltspläne dieses Haushalts fehlt die Berechtigung'
		};
	if (response.status === 404) return { error: 'Das Haushaltsjahr gibt es nicht mehr' };
	return { error: response };
}

/**
 * The budget of the Haushaltsjahr that applies today: the one with the latest start date that is not in the future.
 * Null if there is none yet.
 */
export async function fetchCurrentBudget(
	accountingUnitKey: string,
	fiscalYearKey: string
): LoadFunctionResult<ForFiscalYear<Budget | null>> {
	const { data, error, response } = await apiClient.GET('/api/manage-budgets/get-current-budget', {
		params: { query: { accountingUnitKey, fiscalYearKey } }
	});
	if (response.ok && data) return { value: { fiscalYearKey, value: data } };
	// An unknown Haushaltsjahr is a 404 too, it names the fiscal year as the missing entity
	if (response.status === 404 && error?.entity === 'Budget') return { value: { fiscalYearKey, value: null } };
	if (response.status === 404) return { error: 'Das Haushaltsjahr gibt es nicht mehr' };
	if (response.status === 403)
		return {
			error: 'Für den Haushaltsplan dieses Haushalts fehlt die Berechtigung'
		};
	return { error: response };
}

export async function fetchBudget(
	accountingUnitKey: string,
	fiscalYearKey: string,
	key: string
): LoadFunctionResult<Budget> {
	const { data, response } = await apiClient.GET('/api/manage-budgets/get-budget', {
		params: { query: { accountingUnitKey, fiscalYearKey, key } }
	});
	if (response.ok && data) return { value: data };
	if (response.status === 404) return { error: `Den Haushaltsplan „${key}“ gibt es nicht (mehr)` };
	if (response.status === 403)
		return {
			error: 'Für die Haushaltspläne dieses Haushalts fehlt die Berechtigung'
		};
	return { error: response };
}
