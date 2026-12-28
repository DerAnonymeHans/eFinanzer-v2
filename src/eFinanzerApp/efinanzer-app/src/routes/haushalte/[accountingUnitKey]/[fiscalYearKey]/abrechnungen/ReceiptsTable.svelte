<script lang="ts" module>
	import apiClient from '#lib/api/client.js';
	import type { LoadFunctionResult } from '#lib/api/data-loading.svelte.js';
	import type { operations } from '#lib/api/schema.js';
	import type { PaymentType, ReceiptListItem, ReceiptPositionState } from '#lib/api/types.js';
	import type { PotGroup } from '#lib/texts/budget-pots.js';
	import type { OffsetPagination, Page } from '#lib/components/pagination/pagination.js';
	import { type CalendarDate, parseDate } from '@internationalized/date';
	import type { DateRange } from 'bits-ui';
	import { SvelteMap } from 'svelte/reactivity';
	import { amountColor } from '#lib/components/amount-color.js';
	import { formatPotKey } from '#lib/texts/budget-pots.js';

	/** The API allows at most 100 */
	const PAGE_SIZES = [25, 50, 100];

	export type ReceiptColumn =
		| 'number'
		| 'receiptAt'
		| 'purpose'
		| 'correspondent'
		| 'budgetPot'
		| 'paymentType'
		| 'amount'
		| 'depositAmount'
		| 'state'
		| 'signatures'
		| 'runningBankAmount'
		| 'runningCashAmount'
		| 'runningDepositAmount'
		| 'runningTotalAmount';

	/** Filters of the receipts endpoint, the tabs differ in them */
	export type ReceiptsFilter = Omit<
		operations['GetReceipts']['parameters']['query'],
		'accountingUnitKey' | 'fiscalYearKey' | 'PageSize' | 'Offset'
	>;

	const columnHeaders: Record<ReceiptColumn, string> = {
		number: 'Nr.',
		receiptAt: 'Datum',
		purpose: 'Verwendungszweck',
		correspondent: 'Person',
		budgetPot: 'Topf',
		paymentType: 'Art',
		amount: 'Betrag',
		depositAmount: 'Pfand',
		state: 'Status',
		signatures: 'Signatur',
		runningBankAmount: 'Kontostand',
		runningCashAmount: 'Kassenstand',
		runningDepositAmount: 'Pfandbestand',
		runningTotalAmount: 'Gesamtstand'
	};

	const rightAligned: ReceiptColumn[] = [
		'amount',
		'depositAmount',
		'runningBankAmount',
		'runningCashAmount',
		'runningDepositAmount',
		'runningTotalAmount'
	];

	/** Balances are only colored when they are negative, most of them are positive */
	function balanceColor(amount: number | string): string | undefined {
		return Number(amount) < 0 ? 'text-destructive' : undefined;
	}

	/** Columns with a filter in their header */
	type FilterColumn = 'receiptAt' | 'state' | 'budgetPot' | 'paymentType';
	const isFilterColumn = (column: ReceiptColumn): column is FilterColumn =>
		['receiptAt', 'state', 'budgetPot', 'paymentType'].includes(column);

	/** Waits for a pause in typing before searching */
	const SEARCH_DELAY_MS = 300;

	/** Filters set by the user, kept in the URL so they survive reloading and links can be shared */
	interface UserFilters {
		search: string;
		receiptAtRange: DateRange | undefined;
		states: ReceiptPositionState[];
		paymentTypes: PaymentType[];
		budgetPot: string;
	}

	/** Values in the URL, readable for users, e.g. "?status=geplant,erwartet" */
	const stateParams: Record<ReceiptPositionState, string> = { Planned: 'geplant', Payable: 'erwartet', Booked: 'gebucht' };
	const paymentTypeParams: Record<PaymentType, string> = { Cash: 'kasse', Bank: 'konto' };
	const FILTER_PARAMS = ['suche', 'von', 'bis', 'status', 'art', 'topf'];

	/** The values given in the list, in the order of the record. Unknown values are ignored */
	function parseListParam<T extends string>(params: Record<T, string>, text: string | null): T[] {
		const given = text?.split(',') ?? [];
		return (Object.keys(params) as T[]).filter((value) => given.includes(params[value]));
	}

	function orderedParams<T extends string>(params: Record<T, string>, values: T[]): string {
		return (Object.keys(params) as T[])
			.filter((value) => values.includes(value))
			.map((value) => params[value])
			.join(',');
	}

	function parseDateParam(text: string | null): CalendarDate | undefined {
		if (!text || !/^\d{4}-\d{2}-\d{2}$/.test(text)) return undefined;
		try {
			return parseDate(text);
		} catch {
			return undefined;
		}
	}

	function readFilterParams(params: { get(name: string): string | null }): UserFilters {
		const start = parseDateParam(params.get('von'));
		const end = parseDateParam(params.get('bis'));
		return {
			search: params.get('suche')?.trim() ?? '',
			// An end without a start or before it is ignored
			receiptAtRange: start ? { start, end: end && end.compare(start) >= 0 ? end : undefined } : undefined,
			states: parseListParam(stateParams, params.get('status')),
			paymentTypes: parseListParam(paymentTypeParams, params.get('art')),
			budgetPot: params.get('topf')?.trim() ?? ''
		};
	}

	/** Writes the filters to the parameters, other parameters are kept */
	function writeFilterParams(params: URLSearchParams, filters: UserFilters) {
		for (const name of FILTER_PARAMS) params.delete(name);
		const set = (name: string, value: string | undefined) => {
			if (value) params.set(name, value);
		};
		set('suche', filters.search);
		set('von', filters.receiptAtRange?.start?.toString());
		set('bis', filters.receiptAtRange?.end?.toString());
		// Same order as in the records, so the URL does not depend on the order of clicking
		set('status', orderedParams(stateParams, filters.states));
		set('art', orderedParams(paymentTypeParams, filters.paymentTypes));
		set('topf', filters.budgetPot);
	}

	/** Columns with short values of a known length are narrow, the purpose gets the remaining space */
	const columnWidths: Partial<Record<ReceiptColumn, string>> = {
		number: 'w-16',
		receiptAt: 'w-28',
		budgetPot: 'w-36',
		paymentType: 'w-28',
		amount: 'w-40',
		depositAmount: 'w-40',
		state: 'w-28',
		signatures: 'w-20',
		runningBankAmount: 'w-36',
		runningCashAmount: 'w-36',
		runningDepositAmount: 'w-36',
		runningTotalAmount: 'w-36',
		// Takes all remaining space
		purpose: 'w-full min-w-[240px]'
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
	import { untrack } from 'svelte';
	import { fly } from 'svelte/transition';
	import { resolve } from '$app/paths';
	import { replaceUrlParams } from '#lib/navigation/replace-url-params.js';
	import { page } from '$app/state';
	import SearchIcon from '@lucide/svelte/icons/search';
	import XIcon from '@lucide/svelte/icons/x';
	import Trash2Icon from '@lucide/svelte/icons/trash-2';
	import { toast } from 'svelte-sonner';
	import { Button } from '#lib/components/ui/button/index.js';
	import { confirm } from '#lib/components/confirm-dialog/confirmDialog.svelte.js';
	import * as Table from '#lib/components/ui/table/index.js';
	import * as InputGroup from '#lib/components/ui/input-group/index.js';
	import { Checkbox } from '#lib/components/ui/checkbox/index.js';
	import BudgetPotSelect from '#lib/components/BudgetPotSelect.svelte';
	import { Label } from '#lib/components/ui/label/index.js';
	import { RangeCalendar } from '#lib/components/ui/range-calendar/index.js';
	import ColumnFilter from '#lib/components/ColumnFilter.svelte';
	import ReceiptStateBadge from '#lib/components/receipts/ReceiptStateBadge.svelte';
	import ReceiptTypeBadge from '#lib/components/receipts/ReceiptTypeBadge.svelte';
	import { Badge } from '#lib/components/ui/badge/index.js';
	import { formatSlot } from './receipt-signatures.js';
	import ReceiptDocumentButton from './ReceiptDocumentButton.svelte';
	import ErrorAlert from '#lib/components/ErrorAlert.svelte';
	import PageSpinner from '#lib/components/PageSpinner.svelte';
	import TablePagination from '#lib/components/pagination/TablePagination.svelte';
	import { useDataLoader } from '#lib/api/data-loading.svelte.js';
	import { formatDate, formatMonth } from '#lib/texts/date-time.js';
	import { formatMoney } from '#lib/texts/money.js';
	import { paymentTypeLabels, positionStateLabels } from '#lib/texts/receipts.js';
	import { cn } from '#lib/type-utils.js';
	import { stickyTableHeader } from '#lib/attachments/sticky-table-header.js';
	import { mobile } from '#lib/reactivity/is-mobile.svelte.js';

	/** Height of the sticky top bar of the AppLayout on mobile (h-14) */
	const MOBILE_TOP_BAR_HEIGHT = 56;

	interface Props {
		accountingUnitKey: string;
		fiscalYearKey: string;
		columns: ReceiptColumn[];
		filter?: ReceiptsFilter;
		/** Groups of the current budget, their pots are offered in the filter of the Topf column */
		budgetPotGroups?: PotGroup[];
		/** Changes after a receipt was saved, so the page is loaded again */
		version: number;
		/** Called with the number of a clicked receipt */
		onSelect: (number: string) => void;
		/** Number of the receipt open in the panel, its row is highlighted */
		activeNumber?: string;
		/** Called with the numbers of the receipts deleted through the selection */
		onDeleted: (numbers: string[]) => void;
	}

	let {
		accountingUnitKey,
		fiscalYearKey,
		columns,
		filter = {},
		budgetPotGroups = [],
		version,
		onSelect,
		activeNumber,
		onDeleted
	}: Props = $props();

	const pageLoader = useDataLoader(fetchPage, 'Abrechnungen konnten nicht geladen werden');

	// Filters set by the user, on top of the filter of the tab. They start with the ones in the URL
	const initialFilters = readFilterParams(untrack(() => page.url.searchParams));
	let searchInput = $state(initialFilters.search);
	let search = $state(initialFilters.search);
	let receiptAtRange = $state<DateRange | undefined>(initialFilters.receiptAtRange);
	let states = $state<ReceiptPositionState[]>(initialFilters.states);
	let paymentTypes = $state<PaymentType[]>(initialFilters.paymentTypes);
	/** Key of the pot, empty for all pots */
	let budgetPotKey = $state(initialFilters.budgetPot);

	$effect(() => {
		const term = searchInput.trim();
		const timeout = setTimeout(() => (search = term), SEARCH_DELAY_MS);
		return () => clearTimeout(timeout);
	});

	const activeFilters = $derived<Record<FilterColumn, boolean>>({
		receiptAt: !!receiptAtRange?.start,
		state: states.length > 0,
		budgetPot: !!budgetPotKey,
		// Both types are the same as no filter
		paymentType: paymentTypes.length === 1
	});
	const hasUserFilter = $derived(!!search || Object.values(activeFilters).some(Boolean));

	// The filter of the tab wins, e.g. the Kassenbuch stays on cash receipts with "art=konto" in the URL
	const userFilter = $derived<ReceiptsFilter>({
		Search: search || undefined,
		ReceiptAtFrom: receiptAtRange?.start?.toString(),
		// Picking only a start filters that day
		ReceiptAtTo: (receiptAtRange?.end ?? receiptAtRange?.start)?.toString(),
		States: states.length > 0 ? states : undefined,
		PaymentType: paymentTypes.length === 1 ? paymentTypes[0] : undefined,
		BudgetPotKey: budgetPotKey || undefined
	});
	const combinedFilter = $derived<ReceiptsFilter>({
		...Object.fromEntries(Object.entries(userFilter).filter(([, value]) => value !== undefined)),
		...filter
	});

	// Writes the filters to the URL, replacing the history entry so the back button leaves the page
	$effect(() => {
		const filters: UserFilters = {
			search,
			receiptAtRange: receiptAtRange?.start ? { start: receiptAtRange.start, end: receiptAtRange.end } : undefined,
			states,
			paymentTypes,
			budgetPot: budgetPotKey
		};
		const path = resolve('/haushalte/[accountingUnitKey]/[fiscalYearKey]/abrechnungen', {
			accountingUnitKey,
			fiscalYearKey
		});
		untrack(() => replaceUrlParams(path, (params) => writeFilterParams(params, filters)));
	});

	/** A filter the tab sets itself can't be changed, e.g. the state in the Haushaltstabelle */
	function isFixedByTab(column: FilterColumn): boolean {
		if (column === 'receiptAt') return filter.ReceiptAtFrom !== undefined || filter.ReceiptAtTo !== undefined;
		if (column === 'state') return filter.States !== undefined;
		if (column === 'budgetPot') return filter.BudgetPotKey !== undefined;
		return filter.PaymentType !== undefined;
	}

	function resetFilter(column: FilterColumn) {
		if (column === 'receiptAt') receiptAtRange = undefined;
		else if (column === 'state') states = [];
		else if (column === 'budgetPot') budgetPotKey = '';
		else paymentTypes = [];
	}

	function toggle<T>(values: T[], value: T, checked: boolean): T[] {
		return checked ? [...values, value] : values.filter((other) => other !== value);
	}

	// Another filter starts on the first page again
	const filterKey = $derived(JSON.stringify(combinedFilter));
	let paginationState = $state.raw({ page: 1, pageSize: 100, filterKey: '' });
	const pagination = $derived<OffsetPagination>({
		page: paginationState.filterKey === filterKey ? paginationState.page : 1,
		pageSize: paginationState.pageSize
	});

	const query = $derived<Query>({ accountingUnitKey, fiscalYearKey, filter: combinedFilter, pagination });

	// Loads again for another Haushaltsjahr, filter or page and after a receipt was saved
	$effect(() => {
		void version;
		void pageLoader.load(query);
	});

	const loadedPage = $derived(pageLoader.value);

	/** Numbers of the selected receipts with their payment type, kept when changing the page */
	const selection = new SvelteMap<string, PaymentType>();
	const selectedNumbers = $derived([...selection.keys()]);
	const selectedCashNumbers = $derived(selectedNumbers.filter((number) => selection.get(number) === 'Cash'));
	/** Receipt clicked last, shift-clicking another one selects the receipts between them */
	let selectionAnchor: string | undefined;
	/** Whether shift was held on the last click on a checkbox */
	let shiftClick = false;

	// Another filter could hide selected receipts, deleting receipts that are not visible would be a surprise
	$effect(() => {
		void filterKey;
		untrack(() => {
			selection.clear();
			selectionAnchor = undefined;
		});
	});

	// The payment type of a selected receipt may have been changed in the panel
	$effect(() => {
		const receipts = loadedPage?.items ?? [];
		untrack(() => {
			for (const { number } of receipts) if (selection.has(number)) select(number);
		});
	});

	/** The receipts are sorted by date, a row with the month name starts each month */
	const monthGroups = $derived.by(() => {
		const groups: { key: string; label: string; receipts: ReceiptListItem[] }[] = [];
		for (const receipt of loadedPage?.items ?? []) {
			const key = receipt.receiptAt.slice(0, 7);
			if (groups.at(-1)?.key !== key) groups.push({ key, label: formatMonth(receipt.receiptAt), receipts: [] });
			groups.at(-1)!.receipts.push(receipt);
		}
		return groups;
	});

	const pageNumbers = $derived(loadedPage?.items.map((receipt) => receipt.number) ?? []);
	const selectedOnPage = $derived(pageNumbers.filter((number) => selection.has(number)).length);

	/** Selects a receipt of the current page */
	function select(number: string) {
		const receipt = loadedPage?.items.find((item) => item.number === number);
		if (receipt) selection.set(number, receipt.paymentType);
	}

	function toggleReceipt(number: string, checked: boolean) {
		const anchorIndex = selectionAnchor ? pageNumbers.indexOf(selectionAnchor) : -1;
		const index = pageNumbers.indexOf(number);
		const range =
			shiftClick && anchorIndex >= 0
				? pageNumbers.slice(Math.min(anchorIndex, index), Math.max(anchorIndex, index) + 1)
				: [number];
		for (const other of range) {
			if (checked) select(other);
			else selection.delete(other);
		}
		selectionAnchor = number;
		shiftClick = false;
	}

	function togglePage() {
		const selectAll = selectedOnPage < pageNumbers.length;
		for (const number of pageNumbers) {
			if (selectAll) select(number);
			else selection.delete(number);
		}
	}

	function clearSelection() {
		selection.clear();
		selectionAnchor = undefined;
	}

	/** Lists at most a few numbers, a whole page of them would not fit in the dialog */
	function listNumbers(numbers: string[]) {
		const shown = 10;
		return numbers.length <= shown
			? numbers.join(', ')
			: `${numbers.slice(0, shown).join(', ')} und ${numbers.length - shown} weitere`;
	}

	function confirmDeleteSelection() {
		const numbers = selectedNumbers;
		const single = numbers.length === 1;
		confirm({
			title: single ? `Abrechnung ${numbers[0]} löschen?` : `${numbers.length} Abrechnungen löschen?`,
			description: single
				? 'Die Abrechnung und ihre Positionen werden gelöscht. Das kann nicht rückgängig gemacht werden.'
				: `Die Abrechnungen ${listNumbers(numbers)} und ihre Positionen werden gelöscht. Das kann nicht rückgängig gemacht werden.`,
			confirmText: 'Löschen',
			destructive: true,
			onConfirm: () => deleteReceipts(numbers)
		});
	}

	/** Calls the delete endpoint for each receipt, all at once */
	async function deleteReceipts(numbers: string[]) {
		const results = await Promise.all(
			numbers.map(async (number) => {
				try {
					const { response } = await apiClient.DELETE('/api/manage-receipts/delete-receipt', {
						params: { query: { accountingUnitKey, fiscalYearKey, number } }
					});
					// Already deleted by someone else, it is gone either way
					return { number, deleted: response.ok || response.status === 404, status: response.status };
				} catch {
					return { number, deleted: false, status: undefined };
				}
			})
		);

		const deleted = results.filter((result) => result.deleted).map((result) => result.number);
		const failed = results.filter((result) => !result.deleted);
		for (const number of deleted) selection.delete(number);

		if (failed.length === 0) {
			toast.success(
				deleted.length === 1 ? `Abrechnung ${deleted[0]} wurde gelöscht` : `${deleted.length} Abrechnungen wurden gelöscht`
			);
		} else {
			const forbidden = failed.every((result) => result.status === 403);
			const failedNumbers = failed.map((result) => result.number).join(', ');
			const reason = forbidden ? ', die Berechtigung fehlt' : '';
			toast.error(
				failed.length === 1
					? `Abrechnung ${failedNumbers} konnte nicht gelöscht werden${reason}`
					: `${failed.length} von ${numbers.length} Abrechnungen konnten nicht gelöscht werden${reason}: ${failedNumbers}`
			);
		}
		if (deleted.length > 0) onDeleted(deleted);
	}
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
	{:else if column === 'purpose'}
		<div class="flex items-start gap-2">
			<ReceiptTypeBadge type={receipt.type} />
			<span class="line-clamp-2" title={receipt.purpose}>{receipt.purpose}</span>
		</div>
	{:else if column === 'correspondent'}
		{#if receipt.correspondent}
			<span class="block max-w-32 truncate" title={receipt.correspondent.name}>{receipt.correspondent.name}</span>
		{/if}
	{:else if column === 'budgetPot'}
		<span title={receipt.budgetPot.name ?? undefined}>{formatPotKey(receipt.budgetPot.key)}</span>
	{:else if column === 'paymentType'}
		{paymentTypeLabels[receipt.paymentType]}
	{:else if column === 'amount'}
		<span class={amountColor(receipt.totalAmount)}>{formatMoney(receipt.totalAmount)}</span>
	{:else if column === 'depositAmount'}
		<span class={amountColor(receipt.totalDepositAmount)}>{formatMoney(receipt.totalDepositAmount)}</span>
	{:else if column === 'state'}
		{#if receipt.state}
			<ReceiptStateBadge state={receipt.state} />
		{:else}
			<span class="text-muted-foreground">–</span>
		{/if}
	{:else if column === 'signatures'}
		{@const missing = receipt.signatureSlots.filter((slot) => !slot.isSigned)}
		{@const total = receipt.signatureSlots.length}
		<Badge
			variant={missing.length > 0 ? 'destructive' : 'default'}
			class={cn(
				'tabular-nums',
				missing.length === 0 && 'bg-emerald-100 text-emerald-800 dark:bg-emerald-500/20 dark:text-emerald-300'
			)}
			title={missing.length > 0
				? `Fehlende Unterschriften:\n${missing.map((slot) => formatSlot(slot.documentType, slot.signatureType)).join('\n')}`
				: 'Vollständig unterschrieben'}
		>
			{total - missing.length}/{total}
		</Badge>
	{:else if column === 'runningBankAmount'}
		<span class={balanceColor(receipt.runningBankAmount)}>{formatMoney(receipt.runningBankAmount)}</span>
	{:else if column === 'runningCashAmount'}
		<span class={balanceColor(receipt.runningCashAmount)}>{formatMoney(receipt.runningCashAmount)}</span>
	{:else if column === 'runningDepositAmount'}
		<span class={balanceColor(receipt.runningDepositAmount)}>{formatMoney(receipt.runningDepositAmount)}</span>
	{:else if column === 'runningTotalAmount'}
		<!-- Bank account and cash together -->
		{@const total = Number(receipt.runningBankAmount) + Number(receipt.runningCashAmount)}
		<span class={balanceColor(total)}>{formatMoney(total)}</span>
	{/if}
{/snippet}

{#snippet filterInputs(column: FilterColumn)}
	{#if column === 'receiptAt'}
		<RangeCalendar bind:value={receiptAtRange} locale="de-DE" weekStartsOn={1} captionLayout="dropdown" class="p-0" />
	{:else if column === 'state'}
		<div class="flex flex-col gap-2" role="group" aria-label="Status">
			{#each Object.keys(positionStateLabels) as value (value)}
				{@const id = `receipt-filter-state-${value}`}
				{@const state = value as ReceiptPositionState}
				<div class="flex items-center gap-2">
					<Checkbox
						{id}
						checked={states.includes(state)}
						onCheckedChange={(checked) => (states = toggle(states, state, checked))}
					/>
					<Label for={id}><ReceiptStateBadge {state} /></Label>
				</div>
			{/each}
		</div>
	{:else if column === 'paymentType'}
		<div class="flex flex-col gap-2" role="group" aria-label="Art">
			{#each Object.entries(paymentTypeLabels) as [value, label] (value)}
				{@const id = `receipt-filter-payment-type-${value}`}
				{@const paymentType = value as PaymentType}
				<div class="flex items-center gap-2">
					<Checkbox
						{id}
						checked={paymentTypes.includes(paymentType)}
						onCheckedChange={(checked) => (paymentTypes = toggle(paymentTypes, paymentType, checked))}
					/>
					<Label for={id}>{label}</Label>
				</div>
			{/each}
		</div>
	{:else if column === 'budgetPot'}
		{#if budgetPotGroups.some((group) => group.pots.length > 0)}
			<BudgetPotSelect
				value={budgetPotKey}
				groups={budgetPotGroups}
				noneLabel="Alle Töpfe"
				placeholder="Alle Töpfe"
				class="w-64"
				aria-label="Topf"
				onChange={(key) => (budgetPotKey = key)}
			/>
		{:else}
			<p class="max-w-56 text-sm text-muted-foreground">Der aktuelle Haushaltsplan hat keine Töpfe</p>
		{/if}
	{/if}
{/snippet}

<!-- Space at the end, so the floating action bar does not cover the pagination -->
<div class={cn('flex flex-col gap-4', selection.size > 0 && 'pb-20')}>
	<InputGroup.Root class="max-w-md">
		<InputGroup.Addon>
			<SearchIcon />
		</InputGroup.Addon>
		<InputGroup.Input
			bind:value={searchInput}
			type="search"
			placeholder="Nr., Zweck, Positionen oder Person durchsuchen"
			aria-label="Abrechnungen durchsuchen"
		/>
		{#if searchInput}
			<InputGroup.Addon align="inline-end">
				<InputGroup.Button size="icon-xs" aria-label="Suche leeren" onclick={() => (searchInput = search = '')}>
					<XIcon />
				</InputGroup.Button>
			</InputGroup.Addon>
		{/if}
	</InputGroup.Root>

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
					<!--
						Stays at the top of the window while scrolling, like the header of the BudgetTable. The line below it is a
						shadow, the border of a collapsed table does not move with it. A shadow shows that it is stuck
					-->
					<Table.Header
						class="relative z-10 bg-card shadow-[0_1px_0_var(--color-border)] data-stuck:shadow-[0_1px_0_var(--color-border),0_4px_6px_-2px_rgb(0_0_0/0.12)] [&_tr]:border-b-0"
						{@attach stickyTableHeader(() => (mobile.current ? MOBILE_TOP_BAR_HEIGHT : 0))}
					>
						<Table.Row>
							<Table.Head class="w-10 pl-4">
								<Checkbox
									checked={pageNumbers.length > 0 && selectedOnPage === pageNumbers.length}
									indeterminate={selectedOnPage > 0 && selectedOnPage < pageNumbers.length}
									disabled={pageNumbers.length === 0}
									onCheckedChange={togglePage}
									aria-label="Alle Abrechnungen dieser Seite auswählen"
								/>
							</Table.Head>
							{#each columns as column (column)}
								<Table.Head
									class={cn('last:pr-4', rightAligned.includes(column) && 'text-right', columnWidths[column])}
								>
									{#if isFilterColumn(column) && !isFixedByTab(column)}
										<div class="flex items-center gap-1">
											{columnHeaders[column]}
											<ColumnFilter
												label={columnHeaders[column]}
												active={activeFilters[column]}
												onReset={() => resetFilter(column)}
											>
												{@render filterInputs(column)}
											</ColumnFilter>
										</div>
									{:else}
										{columnHeaders[column]}
									{/if}
								</Table.Head>
							{/each}
						</Table.Row>
					</Table.Header>
					<Table.Body>
						{#each monthGroups as group (group.key)}
							<Table.Row class="bg-muted/50 hover:bg-muted/50">
								<Table.Cell colspan={columns.length + 1} class="py-1.5 pl-4 text-xs font-semibold text-muted-foreground">
									{group.label}
								</Table.Cell>
							</Table.Row>
							{#each group.receipts as receipt (receipt.number)}
								{@const selected = selection.has(receipt.number)}
								<Table.Row
									class={cn(
										'cursor-pointer',
										receipt.number === activeNumber && 'outline-2 -outline-offset-2 outline-primary'
									)}
									aria-current={receipt.number === activeNumber || undefined}
									data-state={selected ? 'selected' : undefined}
									aria-selected={selected}
									onclick={() => onSelect(receipt.number)}
								>
									<!-- Clicks next to the checkbox select too instead of opening the receipt -->
									<Table.Cell
										class="pl-4"
										onclick={(event: MouseEvent) => {
											event.stopPropagation();
											if (event.target === event.currentTarget) {
												shiftClick = event.shiftKey;
												toggleReceipt(receipt.number, !selected);
											}
										}}
									>
										<Checkbox
											checked={selected}
											onclick={(event: MouseEvent) => (shiftClick = event.shiftKey)}
											onCheckedChange={(checked) => toggleReceipt(receipt.number, checked)}
											aria-label={`Abrechnung ${receipt.number} auswählen`}
										/>
									</Table.Cell>
									{#each columns as column (column)}
										<Table.Cell
											class={cn(
												'last:pr-4',
												rightAligned.includes(column) && 'text-right tabular-nums',
												column === 'purpose' && 'whitespace-normal'
											)}
										>
											{@render cell(receipt, column)}
										</Table.Cell>
									{/each}
								</Table.Row>
							{/each}
						{:else}
							<Table.Row>
								<Table.Cell colspan={columns.length + 1} class="py-10 text-center text-muted-foreground">
									{hasUserFilter ? 'Keine passenden Abrechnungen' : 'Keine Abrechnungen'}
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
				onChange={(next) => (paginationState = { ...next, filterKey })}
			/>
		</div>
	{/if}
</div>

<!-- Floats above the table, so selecting does not move the rows -->
{#if selection.size > 0}
	<div
		class="pointer-events-none fixed inset-x-0 bottom-6 z-40 flex justify-center px-4"
		transition:fly={{ y: 16, duration: 150 }}
	>
		<div
			class="pointer-events-auto flex flex-wrap items-center gap-2 rounded-xl border bg-popover py-2 pr-2 pl-4 text-popover-foreground shadow-lg"
			role="toolbar"
			aria-label="Aktionen für die Auswahl"
		>
			<span class="mr-2 text-sm font-medium whitespace-nowrap" aria-live="polite">
				{selection.size} ausgewählt
			</span>
			<ReceiptDocumentButton
				{accountingUnitKey}
				{fiscalYearKey}
				numbers={selectedNumbers}
				documentType="Receipt"
				size="sm"
			/>
			<!-- Only downloads the ones of the selected cash receipts, the others have none -->
			{#if selectedCashNumbers.length > 0}
				<ReceiptDocumentButton
					{accountingUnitKey}
					{fiscalYearKey}
					numbers={selectedCashNumbers}
					documentType="CashPaymentOrder"
					size="sm"
				/>
			{/if}
			<Button variant="destructive" size="sm" onclick={confirmDeleteSelection}>
				<Trash2Icon />
				Löschen
			</Button>
			<Button
				variant="ghost"
				size="icon-sm"
				aria-label="Auswahl aufheben"
				title="Auswahl aufheben"
				onclick={clearSelection}
			>
				<XIcon />
			</Button>
		</div>
	</div>
{/if}
