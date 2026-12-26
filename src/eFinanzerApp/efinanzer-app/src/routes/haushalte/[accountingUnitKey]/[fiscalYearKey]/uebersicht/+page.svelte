<script lang="ts">
	import type { PageProps } from './$types';
	import * as Card from '#lib/components/ui/card/index.js';
	import EmptyState from '#lib/components/EmptyState.svelte';
	import ErrorAlert from '#lib/components/ErrorAlert.svelte';
	import PageSpinner from '#lib/components/PageSpinner.svelte';
	import { useDataLoader } from '#lib/api/data-loading.svelte.js';
	import { useUserAccess } from '#lib/stores/user-access.svelte.js';
	import { fetchCurrentBudget } from '../haushaltsplan/budget-api.js';
	import MonthlyAmountsChart from './MonthlyAmountsChart.svelte';
	import { fetchAllReceipts } from './overview-api.js';

	let { params }: PageProps = $props();

	// The params are replaced by every navigation, the keys only change with the Haushaltsjahr
	const accountingUnitKey = $derived(params.accountingUnitKey);
	const fiscalYearKey = $derived(params.fiscalYearKey);

	const userAccess = useUserAccess();
	const accountingUnit = $derived(
		userAccess.value?.accountingUnits.find((unit) => unit.key === accountingUnitKey)
	);
	const fiscalYear = $derived(accountingUnit?.fiscalYears.find((year) => year.key === fiscalYearKey));

	const currentBudgetLoader = useDataLoader(fetchCurrentBudget, 'Der aktuelle Haushaltsplan konnte nicht geladen werden');
	const receiptsLoader = useDataLoader(fetchAllReceipts, 'Die Abrechnungen konnten nicht geladen werden');

	// Loads again for another Haushaltsjahr
	$effect(() => {
		void currentBudgetLoader.load(accountingUnitKey, fiscalYearKey);
		void receiptsLoader.load(accountingUnitKey, fiscalYearKey);
	});

	/** Undefined while loading, null if the Haushaltsjahr has no current budget. Never the one of the previous year */
	const currentBudget = $derived(
		currentBudgetLoader.value?.fiscalYearKey === fiscalYearKey ? currentBudgetLoader.value.value : undefined
	);

	/** Undefined while loading. Never the receipts of the previous year */
	const receipts = $derived(
		receiptsLoader.value?.fiscalYearKey === fiscalYearKey ? receiptsLoader.value.value : undefined
	);

	$effect(() => {
		console.log(receipts);
		console.log(currentBudget);
	})

</script>

<div class="flex min-w-0 flex-col gap-6">
	<div>
		<h1 class="text-3xl font-semibold tracking-tight">Übersicht</h1>
		<p class="mt-1 text-muted-foreground">
			Haushalt {accountingUnit?.name ?? accountingUnitKey} · Haushaltsjahr {fiscalYear?.name ?? fiscalYearKey}
		</p>
	</div>

	<Card.Root>
		<Card.Header>
			<Card.Title>Haushaltsplan</Card.Title>
		</Card.Header>
		<Card.Content>
			{#if currentBudgetLoader.error}
				<ErrorAlert
					message={currentBudgetLoader.error}
					onRetry={() => void currentBudgetLoader.load(accountingUnitKey, fiscalYearKey)}
				/>
			{:else if currentBudget === undefined}
				<PageSpinner />
			{:else if currentBudget === null}
				<EmptyState description="In diesem Haushaltsjahr gilt noch kein Haushaltsplan" />
			{:else}
				<!-- TODO: Auswertung des Haushaltsplans -->
				<p>{currentBudget.title ?? currentBudget.key}</p>
			{/if}
		</Card.Content>
	</Card.Root>

	<Card.Root>
		<Card.Header>
			<Card.Title>Einnahmen und Ausgaben</Card.Title>
			<Card.Description>Summe der Abrechnungen pro Monat</Card.Description>
		</Card.Header>
		<Card.Content>
			{#if receiptsLoader.error}
				<ErrorAlert
					message={receiptsLoader.error}
					onRetry={() => void receiptsLoader.load(accountingUnitKey, fiscalYearKey)}
				/>
			{:else if receipts === undefined}
				<PageSpinner />
			{:else if receipts.length === 0}
				<EmptyState description="In diesem Haushaltsjahr gibt es noch keine Abrechnungen" />
			{:else}
				<MonthlyAmountsChart {receipts} />
			{/if}
		</Card.Content>
	</Card.Root>
</div>
