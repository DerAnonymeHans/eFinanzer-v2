<script lang="ts">
	import type { PageProps } from './$types';
	import { goto } from '$app/navigation';
	import { resolve } from '$app/paths';
	import NoAccess from '#lib/components/NoAccess.svelte';
	import { useUserAccess } from '#lib/stores/user-access.svelte.js';
	import BudgetEditor from '../BudgetEditor.svelte';
	import { BudgetComparisons } from '../comparisons.svelte.js';

	let { params }: PageProps = $props();

	const userAccess = useUserAccess();
	const accountingUnit = $derived(
		userAccess.value?.accountingUnits.find((unit) => unit.key === params.accountingUnitKey)
	);
	const fiscalYear = $derived(accountingUnit?.fiscalYears.find((year) => year.key === params.fiscalYearKey));
	const fiscalYears = $derived(accountingUnit?.fiscalYears ?? []);
	const canManage = $derived(accountingUnit?.manageBudgets ?? false);

	const comparisons = new BudgetComparisons(
		() => params.fiscalYearKey,
		() => fiscalYears
	);

	const overviewPath = $derived(
		resolve('/haushalte/[accountingUnitKey]/[fiscalYearKey]/haushaltsplan', {
			accountingUnitKey: params.accountingUnitKey,
			fiscalYearKey: params.fiscalYearKey
		})
	);

	/** The new budget is opened right away */
	function handleSaved(budgetKey: string) {
		void goto(
			resolve('/haushalte/[accountingUnitKey]/[fiscalYearKey]/haushaltsplan/[budgetKey]', {
				accountingUnitKey: params.accountingUnitKey,
				fiscalYearKey: params.fiscalYearKey,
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
				Haushalt {accountingUnit?.name ?? params.accountingUnitKey} · Haushaltsjahr {fiscalYear?.name ??
					params.fiscalYearKey}
			</p>
		</div>

		<!-- Starts over for another Haushaltsjahr -->
		{#key `${params.accountingUnitKey}/${params.fiscalYearKey}`}
			<BudgetEditor
				accountingUnitKey={params.accountingUnitKey}
				fiscalYearKey={params.fiscalYearKey}
				{fiscalYears}
				{comparisons}
				cancelHref={overviewPath}
				onSaved={handleSaved}
			/>
		{/key}
	</div>
{/if}
