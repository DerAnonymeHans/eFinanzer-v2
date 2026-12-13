<script lang="ts" module>
	interface PageTab {
		key: string;
		label: string;
	}

	const views: PageTab[] = [
		{ key: 'aktuell', label: 'Aktuell' },
		{ key: 'historie', label: 'Historie' }
	];
</script>

<script lang="ts">
	import type { PageProps } from './$types';
	import { untrack } from 'svelte';
	import { goto } from '$app/navigation';
	import { resolve } from '$app/paths';
	import { page } from '$app/state';
	import { replaceUrlParams } from '#lib/navigation/replace-url-params.js';
	import PlusIcon from '@lucide/svelte/icons/plus';
	import { Button } from '#lib/components/ui/button/index.js';
	import * as Tabs from '#lib/components/ui/tabs/index.js';
	import EmptyState from '#lib/components/EmptyState.svelte';
	import ErrorAlert from '#lib/components/ErrorAlert.svelte';
	import PageSpinner from '#lib/components/PageSpinner.svelte';
	import { useDataLoader } from '#lib/api/data-loading.svelte.js';
	import { useUserAccess } from '#lib/stores/user-access.svelte.js';
	import BudgetHistory from './BudgetHistory.svelte';
	import BudgetView from './BudgetView.svelte';
	import UnapproveBudgetButton from './UnapproveBudgetButton.svelte';
	import { fetchCurrentBudget } from './budget-api.js';
	import { BudgetComparisons } from './comparisons.svelte.js';

	let { params }: PageProps = $props();

	const userAccess = useUserAccess();
	const accountingUnit = $derived(
		userAccess.value?.accountingUnits.find((unit) => unit.key === params.accountingUnitKey)
	);
	const fiscalYear = $derived(accountingUnit?.fiscalYears.find((year) => year.key === params.fiscalYearKey));
	const canManage = $derived(accountingUnit?.manageBudgets ?? false);
	const fiscalYears = $derived(accountingUnit?.fiscalYears ?? []);

	const currentLoader = useDataLoader(fetchCurrentBudget, 'Der aktuelle Haushaltsplan konnte nicht geladen werden');
	const comparisons = new BudgetComparisons(
		() => params.fiscalYearKey,
		() => fiscalYears
	);

	// Another Haushaltsjahr has another current budget, the comparisons were chosen for the previous one
	$effect(() => {
		void currentLoader.load(params.accountingUnitKey, params.fiscalYearKey);
		untrack(() => (comparisons.entries = []));
	});

	/** Undefined while loading, null if the Haushaltsjahr has no current budget. Never the one of the previous year */
	const current = $derived(
		currentLoader.value?.fiscalYearKey === params.fiscalYearKey ? currentLoader.value.value : undefined
	);

	const budgetPath = (budgetKey: string) =>
		resolve('/haushalte/[accountingUnitKey]/[fiscalYearKey]/haushaltsplan/[budgetKey]', {
			accountingUnitKey: params.accountingUnitKey,
			fiscalYearKey: params.fiscalYearKey,
			budgetKey
		});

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
		const path = resolve('/haushalte/[accountingUnitKey]/[fiscalYearKey]/haushaltsplan', {
			accountingUnitKey: params.accountingUnitKey,
			fiscalYearKey: params.fiscalYearKey
		});
		untrack(() =>
			replaceUrlParams(path, (urlParams) => {
				if (value) urlParams.set(VIEW_PARAM, value);
				else urlParams.delete(VIEW_PARAM);
			})
		);
	});
</script>

<div class="flex min-w-0 flex-col gap-6">
	<div class="flex flex-wrap items-center justify-between gap-3">
		<div>
			<h1 class="text-3xl font-semibold tracking-tight">Haushaltsplan</h1>
			<p class="mt-1 text-muted-foreground">
				Haushalt {accountingUnit?.name ?? params.accountingUnitKey} · Haushaltsjahr {fiscalYear?.name ??
					params.fiscalYearKey}
			</p>
		</div>
		{#if canManage}
			<Button
				href={resolve('/haushalte/[accountingUnitKey]/[fiscalYearKey]/haushaltsplan/erstellen', {
					accountingUnitKey: params.accountingUnitKey,
					fiscalYearKey: params.fiscalYearKey
				})}
			>
				<PlusIcon />
				Haushaltsplan erstellen
			</Button>
		{/if}
	</div>

	<Tabs.Root bind:value={selectedView}>
		<Tabs.List>
			{#each views as view (view.key)}
				<Tabs.Trigger value={view.key}>{view.label}</Tabs.Trigger>
			{/each}
		</Tabs.List>

		<Tabs.Content value="aktuell" class="flex flex-col gap-4 pt-2">
			{#if currentLoader.error}
				<ErrorAlert
					message={currentLoader.error}
					onRetry={() => void currentLoader.load(params.accountingUnitKey, params.fiscalYearKey)}
				/>
			{:else if current === undefined}
				<PageSpinner />
			{:else if current === null}
				<EmptyState description="In diesem Haushaltsjahr gilt noch kein Haushaltsplan" />
			{:else}
				<BudgetView
					budget={current}
					accountingUnitKey={params.accountingUnitKey}
					fiscalYearKey={params.fiscalYearKey}
					{fiscalYears}
					{comparisons}
					current
				>
					{#snippet actions()}
						{#if canManage}
							<!-- The budget is a draft afterwards and no longer current, it is opened for editing -->
							<UnapproveBudgetButton
								accountingUnitKey={params.accountingUnitKey}
								budget={current}
								onUnapproved={() => void goto(budgetPath(current.key))}
							/>
						{/if}
					{/snippet}
				</BudgetView>
			{/if}
		</Tabs.Content>

		<Tabs.Content value="historie" class="flex flex-col gap-4 pt-2">
			<BudgetHistory
				accountingUnitKey={params.accountingUnitKey}
				fiscalYearKey={params.fiscalYearKey}
				currentKey={current?.key}
			/>
		</Tabs.Content>
	</Tabs.Root>
</div>
