<script lang="ts">
	import type { LayoutProps } from './$types';
	import EmptyState from '#lib/components/EmptyState.svelte';
	import NoAccess from '#lib/components/NoAccess.svelte';
	import PageSpinner from '#lib/components/PageSpinner.svelte';
	import { useUserAccess } from '#lib/stores/user-access.svelte.js';

	let { children, params }: LayoutProps = $props();

	// The pages of a Haushaltsjahr are only shown for Haushalte the user has access to
	const userAccess = useUserAccess();
	const accountingUnit = $derived(
		userAccess.value?.accountingUnits.find((unit) => unit.key === params.accountingUnitKey)
	);
	const fiscalYear = $derived(accountingUnit?.fiscalYears.find((year) => year.key === params.fiscalYearKey));
</script>

{#if userAccess.loading && !userAccess.value}
	<PageSpinner />
{:else if !accountingUnit}
	<NoAccess description="Für diesen Haushalt fehlt die Berechtigung." />
{:else if !fiscalYear}
	<EmptyState description={`Das Haushaltsjahr „${params.fiscalYearKey}“ gibt es in diesem Haushalt nicht`} />
{:else}
	{@render children()}
{/if}
