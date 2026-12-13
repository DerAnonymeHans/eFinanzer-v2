<script lang="ts">
	import type { PageProps } from './$types';
	import { goto } from '$app/navigation';
	import { resolve } from '$app/paths';
	import NoAccess from '#lib/components/NoAccess.svelte';
	import { useUserAccess } from '#lib/stores/user-access.svelte.js';
	import BudgetEditor from '../BudgetEditor.svelte';
	import { BudgetComparisons, syncComparisonsWithUrl } from '../comparisons.svelte.js';

	let { params }: PageProps = $props();

	/**
	 * The keys as values of their own: the params are replaced by every navigation, also by the ones that only change
	 * the query like keeping the comparisons in the URL. Whatever depends on the keys must not run again for those,
	 * e.g. loading the budget again.
	 */
	const accountingUnitKey = $derived(params.accountingUnitKey);
	const fiscalYearKey = $derived(params.fiscalYearKey);

	const userAccess = useUserAccess();
	const accountingUnit = $derived(
		userAccess.value?.accountingUnits.find((unit) => unit.key === accountingUnitKey)
	);
	const fiscalYear = $derived(accountingUnit?.fiscalYears.find((year) => year.key === fiscalYearKey));
	const fiscalYears = $derived(accountingUnit?.fiscalYears ?? []);
	const canManage = $derived(accountingUnit?.manageBudgets ?? false);

	const comparisons = new BudgetComparisons(
		() => fiscalYearKey,
		() => fiscalYears
	);

	syncComparisonsWithUrl(comparisons, {
		accountingUnitKey: () => accountingUnitKey,
		fiscalYearKey: () => fiscalYearKey,
		path: () =>
			resolve('/haushalte/[accountingUnitKey]/[fiscalYearKey]/haushaltsplan/erstellen', {
				accountingUnitKey,
				fiscalYearKey
			})
	});

	const overviewPath = $derived(
		resolve('/haushalte/[accountingUnitKey]/[fiscalYearKey]/haushaltsplan', {
			accountingUnitKey,
			fiscalYearKey
		})
	);

	/** The new budget is opened right away */
	function handleSaved(budgetKey: string) {
		void goto(
			resolve('/haushalte/[accountingUnitKey]/[fiscalYearKey]/haushaltsplan/[budgetKey]', {
				accountingUnitKey,
				fiscalYearKey,
				budgetKey
			})
		);
	}
</script>

{#if !canManage}
	<NoAccess description="Haushaltspläne dieses Haushalts dürfen nur Finanzer und die Finanzverwaltung erstellen." />
{:else}
	<div class="flex min-w-0 flex-col gap-6">
		<div>
			<h1 class="text-3xl font-semibold tracking-tight">Haushaltsplan erstellen</h1>
			<p class="mt-1 text-muted-foreground">
				Haushalt {accountingUnit?.name ?? accountingUnitKey} · Haushaltsjahr {fiscalYear?.name ??
					fiscalYearKey}
			</p>
		</div>

		<!-- Starts over for another Haushaltsjahr -->
		{#key `${accountingUnitKey}/${fiscalYearKey}`}
			<BudgetEditor
				{accountingUnitKey}
				{fiscalYearKey}
				{fiscalYears}
				{comparisons}
				cancelHref={overviewPath}
				onSaved={handleSaved}
			/>
		{/key}
	</div>
{/if}
