<script lang="ts" module>
	import apiClient from '#lib/api/client.js';
	import type { LoadFunctionResult } from '#lib/api/data-loading.svelte.js';
	import type { FiscalYearTotalAmounts } from '#lib/api/types.js';
	import type { ReceiptColumn, ReceiptsFilter } from './ReceiptsTable.svelte';
	import type { TotalAmountCard } from './TotalAmountCards.svelte';

	interface ReceiptView {
		key: string;
		label: string;
		/** Undefined while the view is not implemented yet */
		columns?: ReceiptColumn[];
		filter?: ReceiptsFilter;
		/** Totals of the whole Haushaltsjahr above the table, they ignore the filters */
		totalCards: TotalAmountCard[];
	}

	/** The totals with the Haushaltsjahr they belong to */
	interface LoadedTotals {
		yearKey: string;
		totals: FiscalYearTotalAmounts;
	}

	async function fetchTotals(accountingUnitKey: string, fiscalYearKey: string): LoadFunctionResult<LoadedTotals> {
		const { data, response } = await apiClient.GET('/api/get-fiscal-year-overview/get-total-amounts', {
			params: { query: { accountingUnitKey, fiscalYearKey } }
		});
		if (response.ok && data) return { value: { yearKey: `${accountingUnitKey}/${fiscalYearKey}`, totals: data } };
		if (response.status === 403) return { error: 'Für die Summen dieses Haushalts fehlt die Berechtigung' };
		if (response.status === 404) return { error: 'Das Haushaltsjahr gibt es nicht mehr' };
		return { error: response };
	}

	/** The tabs only differ in the shown columns and the filter of the receipts */
	const views: ReceiptView[] = [
		{
			key: 'alles',
			label: 'Alles',
			// The balance counts all positions, whatever their state
			columns: [
				'number',
				'receiptAt',
				'state',
				'signatures',
				'purpose',
				'budgetPot',
				'paymentType',
				'amount',
				'depositAmount',
				'runningTotalAmount'
			],
			totalCards: ['moneyByState', 'depositByState']
		},
		{
			key: 'haushaltstabelle',
			label: 'Haushaltstabelle',
			columns: [
				'number',
				'receiptAt',
				'state',
				'signatures',
				'purpose',
				'correspondent',
				'budgetPot',
				'paymentType',
				'amount',
				'depositAmount',
				'runningBankAmount',
				'runningCashAmount',
				'runningTotalAmount',
				'runningDepositAmount'
			],
			// Only money that has actually flown: booked receipts, and booked positions for the balances
			filter: { States: ['Booked'], RunningTotalStates: ['Booked'] },
			totalCards: ['bookedMoney', 'bookedCash', 'bookedBank', 'bookedDeposit']
		},
		{
			key: 'kassenbuch',
			label: 'Kassenbuch',
			// All receipts are cash receipts, so there is no column for the payment type
			columns: [
				'number',
				'receiptAt',
				'state',
				'signatures',
				'purpose',
				'budgetPot',
				'amount',
				'depositAmount',
				'runningCashAmount'
			],
			filter: { PaymentType: 'Cash', States: ['Booked'], RunningTotalStates: ['Booked'] },
			totalCards: ['bookedCash']
		},
		{
			key: 'pfandbuch',
			label: 'Pfandbuch',
			columns: [
				'number',
				'receiptAt',
				'state',
				'signatures',
				'purpose',
				'budgetPot',
				'paymentType',
				'amount',
				'depositAmount',
				'runningDepositAmount'
			],
			filter: { HasDepositAmount: true, States: ['Booked'], RunningTotalStates: ['Booked'] },
			totalCards: ['bookedDeposit']
		}
	];
</script>

<script lang="ts">
	import type { PageProps } from './$types';
	import { untrack } from 'svelte';
	import { resolve } from '$app/paths';
	import { page } from '$app/state';
	import { replaceUrlParams } from '#lib/navigation/replace-url-params.js';
	import PlusIcon from '@lucide/svelte/icons/plus';
	import { Button } from '#lib/components/ui/button/index.js';
	import * as Tabs from '#lib/components/ui/tabs/index.js';
	import EmptyState from '#lib/components/EmptyState.svelte';
	import { useUserAccess } from '#lib/stores/user-access.svelte.js';
	import ReceiptPanel from './ReceiptPanel.svelte';
	import ReceiptsTable from './ReceiptsTable.svelte';
	import TotalAmountCards from './TotalAmountCards.svelte';
	import { useDataLoader } from '#lib/api/data-loading.svelte.js';
	import { toPotGroups } from '#lib/texts/budget-pots.js';
	import { fetchCurrentBudget } from '../haushaltsplan/budget-api.js';

	let { params }: PageProps = $props();

	// Replacing the URL params (filters, tab, receipt) creates a new params object on every navigation. Derived strings
	// only change with the Haushaltsjahr, so the data is not loaded again for each filter change
	const accountingUnitKey = $derived(params.accountingUnitKey);
	const fiscalYearKey = $derived(params.fiscalYearKey);

	const userAccess = useUserAccess();
	const accountingUnit = $derived(
		userAccess.value?.accountingUnits.find((unit) => unit.key === accountingUnitKey)
	);
	const fiscalYear = $derived(accountingUnit?.fiscalYears.find((year) => year.key === fiscalYearKey));

	/**
	 * Selected tab in the URL, so reloading and links open it again. The first tab is the default and has no parameter,
	 * unknown values open it too
	 */
	const VIEW_PARAM = 'ansicht';
	const DEFAULT_VIEW = views[0].key;
	const initialView = untrack(() => page.url.searchParams.get(VIEW_PARAM)?.trim());
	let selectedView = $state(views.find((view) => view.key === initialView)?.key ?? DEFAULT_VIEW);

	$effect(() => {
		const value = selectedView === DEFAULT_VIEW ? undefined : selectedView;
		const path = resolve('/haushalte/[accountingUnitKey]/[fiscalYearKey]/abrechnungen', {
			accountingUnitKey: accountingUnitKey,
			fiscalYearKey: fiscalYearKey
		});
		untrack(() =>
			replaceUrlParams(path, (urlParams) => {
				if (value) urlParams.set(VIEW_PARAM, value);
				else urlParams.delete(VIEW_PARAM);
			})
		);
	});

	/** Receipt open in the panel in the URL, "neu" while creating one, so reloading and links open it again */
	const RECEIPT_PARAM = 'abrechnung';
	const NEW_RECEIPT = 'neu';
	const initialReceipt = untrack(() => page.url.searchParams.get(RECEIPT_PARAM)?.trim());

	let panelOpen = $state(!!initialReceipt);
	/** Receipt shown in the panel, undefined to create a new one */
	let panelNumber = $state<string | undefined>(initialReceipt === NEW_RECEIPT ? undefined : initialReceipt);

	$effect(() => {
		const value = panelOpen ? (panelNumber ?? NEW_RECEIPT) : undefined;
		const path = resolve('/haushalte/[accountingUnitKey]/[fiscalYearKey]/abrechnungen', {
			accountingUnitKey: accountingUnitKey,
			fiscalYearKey: fiscalYearKey
		});
		untrack(() =>
			replaceUrlParams(path, (urlParams) => {
				if (value) urlParams.set(RECEIPT_PARAM, value);
				else urlParams.delete(RECEIPT_PARAM);
			})
		);
	});
	/** Increased after a receipt was saved, so the table and the panel load it again */
	let version = $state(0);
	/** Signing only reloads the table, loading the receipt again would drop unsaved changes in the panel */
	let signaturesVersion = $state(0);

	const totalsLoader = useDataLoader(fetchTotals, 'Summen konnten nicht geladen werden');

	// Loads again for another Haushaltsjahr and after a receipt was saved or deleted
	$effect(() => {
		void version;
		void totalsLoader.load(accountingUnitKey, fiscalYearKey);
	});

	/** Kept while loading again after saving, the totals of the previous Haushaltsjahr are never shown */
	const totals = $derived(
		totalsLoader.value?.yearKey === `${accountingUnitKey}/${fiscalYearKey}`
			? totalsLoader.value.totals
			: undefined
	);

	// The pots of the current budget are offered in the filter of the Topf column
	const currentBudgetLoader = useDataLoader(fetchCurrentBudget, 'Der aktuelle Haushaltsplan konnte nicht geladen werden');

	$effect(() => {
		void currentBudgetLoader.load(accountingUnitKey, fiscalYearKey);
	});

	/** Empty while loading, if loading failed or if the Haushaltsjahr has no budget yet */
	const budgetPotGroups = $derived(
		currentBudgetLoader.value?.fiscalYearKey === fiscalYearKey ? toPotGroups(currentBudgetLoader.value.value) : []
	);

	function openReceipt(number?: string) {
		panelNumber = number;
		panelOpen = true;
	}

	function handleDeleted(numbers: string[]) {
		// The panel would show a receipt that no longer exists
		if (panelNumber && numbers.includes(panelNumber)) panelOpen = false;
		version++;
	}

	function handleSaved(number: string) {
		// A new receipt stays open, now with its number
		panelNumber = number;
		version++;
	}
</script>

<div class="flex min-w-0 flex-col gap-6">
	<div class="flex flex-wrap items-center justify-between gap-3">
		<div>
			<h1 class="text-3xl font-semibold tracking-tight">Abrechnungen</h1>
			<p class="mt-1 text-muted-foreground">
				Haushalt {accountingUnit?.name ?? accountingUnitKey} · Haushaltsjahr {fiscalYear?.name ??
					fiscalYearKey}
			</p>
		</div>
		<Button onclick={() => openReceipt()}>
			<PlusIcon />
			Abrechnung erstellen
		</Button>
	</div>

	<Tabs.Root bind:value={selectedView}>
		<Tabs.List>
			{#each views as view (view.key)}
				<Tabs.Trigger value={view.key}>{view.label}</Tabs.Trigger>
			{/each}
		</Tabs.List>

		{#each views as view (view.key)}
			<Tabs.Content value={view.key} class="flex flex-col gap-4 pt-2">
				<!-- Tabs.Content renders hidden tabs too, each table would load its receipts -->
				{#if view.key !== selectedView}
					<!-- Not shown -->
				{:else if view.columns}
					<TotalAmountCards
						cards={view.totalCards}
						{totals}
						error={totalsLoader.error}
						onRetry={() => void totalsLoader.load(accountingUnitKey, fiscalYearKey)}
					/>
					<!-- Starts on the first page again for another Haushaltsjahr -->
					{#key `${accountingUnitKey}/${fiscalYearKey}`}
						<ReceiptsTable
							{accountingUnitKey}
							{fiscalYearKey}
							columns={view.columns}
							filter={view.filter}
							{budgetPotGroups}
							version={version + signaturesVersion}
							onSelect={openReceipt}
							activeNumber={panelOpen ? panelNumber : undefined}
							onDeleted={handleDeleted}
						/>
					{/key}
				{:else}
					<EmptyState description="Diese Ansicht folgt noch" />
				{/if}
			</Tabs.Content>
		{/each}
	</Tabs.Root>
</div>

<!-- Recreated for another Haushaltsjahr, so it never shows a receipt of the previous one -->
{#key `${accountingUnitKey}/${fiscalYearKey}`}
	<ReceiptPanel
		bind:open={panelOpen}
		{accountingUnitKey}
		{fiscalYearKey}
		number={panelNumber}
		{budgetPotGroups}
		{version}
		onSaved={handleSaved}
		onSignaturesChanged={() => signaturesVersion++}
	/>
{/key}
