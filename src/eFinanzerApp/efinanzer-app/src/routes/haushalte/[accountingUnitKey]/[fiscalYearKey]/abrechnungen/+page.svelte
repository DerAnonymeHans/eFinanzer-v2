<script lang="ts" module>
	import type { ReceiptColumn, ReceiptsFilter } from './ReceiptsTable.svelte';

	interface ReceiptView {
		key: string;
		label: string;
		/** Undefined while the view is not implemented yet */
		columns?: ReceiptColumn[];
		filter?: ReceiptsFilter;
	}

	/** The tabs only differ in the shown columns and the filter of the receipts */
	const views: ReceiptView[] = [
		{
			key: 'alles',
			label: 'Alles',
			columns: ['number', 'receiptAt', 'title', 'budgetPot', 'amount', 'depositAmount']
		},
		{ key: 'haushaltstabelle', label: 'Haushaltstabelle' },
		{ key: 'kassenbuch', label: 'Kassenbuch' },
		{ key: 'pfandbuch', label: 'Pfandbuch' }
	];
</script>

<script lang="ts">
	import type { PageProps } from './$types';
	import PlusIcon from '@lucide/svelte/icons/plus';
	import { Button } from '#lib/components/ui/button/index.js';
	import * as Tabs from '#lib/components/ui/tabs/index.js';
	import EmptyState from '#lib/components/EmptyState.svelte';
	import { useUserAccess } from '#lib/stores/user-access.svelte.js';
	import ReceiptPanel from './ReceiptPanel.svelte';
	import ReceiptsTable from './ReceiptsTable.svelte';

	let { params }: PageProps = $props();

	const userAccess = useUserAccess();
	const accountingUnit = $derived(
		userAccess.value?.accountingUnits.find((unit) => unit.key === params.accountingUnitKey)
	);
	const fiscalYear = $derived(accountingUnit?.fiscalYears.find((year) => year.key === params.fiscalYearKey));

	let selectedView = $state(views[0].key);

	let panelOpen = $state(false);
	/** Receipt shown in the panel, undefined to create a new one */
	let panelNumber = $state<string>();
	/** Increased after a receipt was saved, so the table and the panel load it again */
	let version = $state(0);

	function openReceipt(number?: string) {
		panelNumber = number;
		panelOpen = true;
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
				Haushalt {accountingUnit?.name ?? params.accountingUnitKey} · Haushaltsjahr {fiscalYear?.name ??
					params.fiscalYearKey}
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
			<Tabs.Content value={view.key} class="pt-2">
				{#if view.columns}
					<!-- Starts on the first page again for another Haushaltsjahr -->
					{#key `${params.accountingUnitKey}/${params.fiscalYearKey}`}
						<ReceiptsTable
							accountingUnitKey={params.accountingUnitKey}
							fiscalYearKey={params.fiscalYearKey}
							columns={view.columns}
							filter={view.filter}
							{version}
							onSelect={openReceipt}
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
{#key `${params.accountingUnitKey}/${params.fiscalYearKey}`}
	<ReceiptPanel
		bind:open={panelOpen}
		accountingUnitKey={params.accountingUnitKey}
		fiscalYearKey={params.fiscalYearKey}
		number={panelNumber}
		{version}
		onSaved={handleSaved}
	/>
{/key}
