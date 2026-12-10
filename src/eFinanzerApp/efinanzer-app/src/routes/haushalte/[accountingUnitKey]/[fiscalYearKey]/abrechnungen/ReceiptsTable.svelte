<script lang="ts" module>
	import apiClient from '#lib/api/client.js';
	import type { LoadFunctionResult } from '#lib/api/data-loading.svelte.js';
	import type { operations } from '#lib/api/schema.js';
	import type { ReceiptListItem } from '#lib/api/types.js';
	import type { OffsetPagination, Page } from '#lib/components/pagination/pagination.js';

	/** The API allows at most 100 */
	const PAGE_SIZES = [25, 50, 100];

	export type ReceiptColumn = 'number' | 'receiptAt' | 'title' | 'budgetPot' | 'amount' | 'depositAmount';

	/** Filters of the receipts endpoint, the tabs differ in them */
	export type ReceiptsFilter = Omit<
		operations['GetReceipts']['parameters']['query'],
		'accountingUnitKey' | 'fiscalYearKey' | 'PageSize' | 'Offset'
	>;

	const columnHeaders: Record<ReceiptColumn, string> = {
		number: 'Nr.',
		receiptAt: 'Datum',
		title: 'Titel',
		budgetPot: 'Topf',
		amount: 'Betrag',
		depositAmount: 'Pfand'
	};

	const rightAligned: ReceiptColumn[] = ['amount', 'depositAmount'];

	/** Columns with short values of a known length are narrow, the title gets the remaining space */
	const columnWidths: Partial<Record<ReceiptColumn, string>> = {
		number: 'w-16',
		receiptAt: 'w-28',
		budgetPot: 'w-20',
		// Takes all remaining space, the amounts only get what they need
		title: 'w-full min-w-[240px]'
	};

	interface Query {
		accountingUnitKey: string;
		fiscalYearKey: string;
		filter: ReceiptsFilter;
		pagination: OffsetPagination;
	}

	async function fetchPage({
		accountingUnitKey,
		fiscalYearKey,
		filter,
		pagination: { page, pageSize }
	}: Query): LoadFunctionResult<Page<ReceiptListItem>> {
		const { data, response } = await apiClient.GET('/api/manage-receipts/list-receipts', {
			params: {
				query: { ...filter, accountingUnitKey, fiscalYearKey, PageSize: pageSize, Offset: (page - 1) * pageSize }
			}
		});
		if (response.ok && data) return { value: { items: data.items, totalCount: Number(data.totalCount) } };
		if (response.status === 403) return { error: 'Für die Abrechnungen dieses Haushalts fehlt die Berechtigung' };
		if (response.status === 404) return { error: 'Das Haushaltsjahr gibt es nicht mehr' };
		return { error: response };
	}
</script>

<script lang="ts">
	import * as Table from '#lib/components/ui/table/index.js';
	import ErrorAlert from '#lib/components/ErrorAlert.svelte';
	import PageSpinner from '#lib/components/PageSpinner.svelte';
	import TablePagination from '#lib/components/pagination/TablePagination.svelte';
	import { useDataLoader } from '#lib/api/data-loading.svelte.js';
	import { formatDate } from '#lib/texts/date-time.js';
	import { formatMoney } from '#lib/texts/money.js';
	import { cn } from '#lib/type-utils.js';

	interface Props {
		accountingUnitKey: string;
		fiscalYearKey: string;
		columns: ReceiptColumn[];
		filter?: ReceiptsFilter;
		/** Changes after a receipt was saved, so the page is loaded again */
		version: number;
		/** Called with the number of a clicked receipt */
		onSelect: (number: string) => void;
	}

	let { accountingUnitKey, fiscalYearKey, columns, filter = {}, version, onSelect }: Props = $props();

	let pagination = $state.raw<OffsetPagination>({ page: 1, pageSize: 100 });
	const pageLoader = useDataLoader(fetchPage, 'Abrechnungen konnten nicht geladen werden');

	const query = $derived<Query>({ accountingUnitKey, fiscalYearKey, filter, pagination });

	// Loads again for another Haushaltsjahr, filter or page and after a receipt was saved
	$effect(() => {
		void version;
		void pageLoader.load(query);
	});

	const loadedPage = $derived(pageLoader.value);
</script>

{#snippet cell(receipt: ReceiptListItem, column: ReceiptColumn)}
	{#if column === 'number'}
		<!-- The whole row opens the receipt, the button makes it reachable by keyboard -->
		<button
			type="button"
			class="rounded font-mono font-semibold hover:underline focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
			aria-label={`Abrechnung ${receipt.number} öffnen`}
			onclick={(event) => {
				event.stopPropagation();
				onSelect(receipt.number);
			}}
		>
			{receipt.number}
		</button>
	{:else if column === 'receiptAt'}
		{formatDate(receipt.receiptAt)}
	{:else if column === 'title'}
		{#if receipt.description}
			<span class="line-clamp-2" title={receipt.description}>{receipt.description}</span>
		{:else}
			<span class="text-muted-foreground">–</span>
		{/if}
	{:else if column === 'budgetPot'}
		{receipt.budgetPotId}
	{:else if column === 'amount'}
		{formatMoney(receipt.totalAmount)}
	{:else if column === 'depositAmount'}
		{formatMoney(receipt.totalDepositAmount)}
	{/if}
{/snippet}

{#if pageLoader.error}
	<ErrorAlert message={pageLoader.error} onRetry={() => void pageLoader.load(query)} />
{:else if !loadedPage}
	<PageSpinner />
{:else}
	<div class="flex flex-col gap-4">
		<div
			class={cn(
				'overflow-x-auto rounded-xl bg-card ring-1 ring-foreground/10',
				pageLoader.loading && 'pointer-events-none opacity-60'
			)}
			aria-busy={pageLoader.loading}
		>
			<Table.Root>
				<Table.Header>
					<Table.Row>
						{#each columns as column (column)}
							<Table.Head
								class={cn('first:pl-4 last:pr-4', rightAligned.includes(column) && 'text-right', columnWidths[column])}
							>
								{columnHeaders[column]}
							</Table.Head>
						{/each}
					</Table.Row>
				</Table.Header>
				<Table.Body>
					{#each loadedPage.items as receipt (receipt.number)}
						<Table.Row class="cursor-pointer" onclick={() => onSelect(receipt.number)}>
							{#each columns as column (column)}
								<Table.Cell
									class={cn(
										'first:pl-4 last:pr-4',
										rightAligned.includes(column) && 'text-right tabular-nums',
										column === 'title' && 'whitespace-normal'
									)}
								>
									{@render cell(receipt, column)}
								</Table.Cell>
							{/each}
						</Table.Row>
					{:else}
						<Table.Row>
							<Table.Cell colspan={columns.length} class="py-10 text-center text-muted-foreground">
								Keine Abrechnungen
							</Table.Cell>
						</Table.Row>
					{/each}
				</Table.Body>
			</Table.Root>
		</div>

		<TablePagination
			{pagination}
			totalCount={loadedPage.totalCount}
			pageSizes={PAGE_SIZES}
			onChange={(next) => (pagination = next)}
		/>
	</div>
{/if}
