import apiClient from '#lib/api/client.js';
import type { LoadFunctionResult } from '#lib/api/data-loading.svelte.js';
import type { ReceiptListItem } from '#lib/api/types.js';
import type { ForFiscalYear } from '../haushaltsplan/budget-api.js';

/** The API allows at most 100 receipts per request */
const PAGE_SIZE = 100;

/**
 * All receipts of the Haushaltsjahr, page by page. The overview evaluates the whole year, so it needs every receipt
 * and not only one page of the table.
 */
export async function fetchAllReceipts(
	accountingUnitKey: string,
	fiscalYearKey: string
): LoadFunctionResult<ForFiscalYear<ReceiptListItem[]>> {
	const receipts: ReceiptListItem[] = [];
	let totalCount = Infinity;

	while (receipts.length < totalCount) {
		const { data, response } = await apiClient.GET('/api/manage-receipts/list-receipts', {
			params: { query: { accountingUnitKey, fiscalYearKey, PageSize: PAGE_SIZE, Offset: receipts.length } }
		});
		if (response.status === 403) return { error: 'Für die Abrechnungen dieses Haushalts fehlt die Berechtigung' };
		if (response.status === 404) return { error: 'Das Haushaltsjahr gibt es nicht mehr' };
		if (!response.ok || !data) return { error: response };

		receipts.push(...data.items);
		totalCount = Number(data.totalCount);
		// Receipts deleted while paging would otherwise keep the loop waiting for items that never come
		if (data.items.length === 0) break;
	}

	return { value: { fiscalYearKey, value: receipts } };
}
