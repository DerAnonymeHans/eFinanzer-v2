<script lang="ts">
	import type { PageProps } from './$types';
	import ArrowLeftIcon from '@lucide/svelte/icons/arrow-left';
	import { resolve } from '$app/paths';
	import { Button } from '#lib/components/ui/button/index.js';
	import ErrorAlert from '#lib/components/ErrorAlert.svelte';
	import PageSpinner from '#lib/components/PageSpinner.svelte';
	import { useDataLoader } from '#lib/api/data-loading.svelte.js';
	import { useUserAccess } from '#lib/stores/user-access.svelte.js';
	import BudgetEditor from '../BudgetEditor.svelte';
	import BudgetView from '../BudgetView.svelte';
	import BudgetStateBadge from '../BudgetStateBadge.svelte';
	import UnapproveBudgetButton from '../UnapproveBudgetButton.svelte';
	import { fetchBudget, fetchCurrentBudget } from '../budget-api.js';
	import { BudgetComparisons } from '../comparisons.svelte.js';

	let { params }: PageProps = $props();

	const userAccess = useUserAccess();
	const accountingUnit = $derived(
		userAccess.value?.accountingUnits.find((unit) => unit.key === params.accountingUnitKey)
	);
	const fiscalYear = $derived(accountingUnit?.fiscalYears.find((year) => year.key === params.fiscalYearKey));
	const fiscalYears = $derived(accountingUnit?.fiscalYears ?? []);
	const canManage = $derived(accountingUnit?.manageBudgets ?? false);

	const budgetLoader = useDataLoader(fetchBudget, 'Haushaltsplan konnte nicht geladen werden');
	const currentLoader = useDataLoader(fetchCurrentBudget, 'Der aktuelle Haushaltsplan konnte nicht geladen werden');
	/** Kept by the page, so they survive loading the budget again after saving */
	const comparisons = new BudgetComparisons(
		() => params.fiscalYearKey,
		() => fiscalYears
	);
	/** Increased after saving, so the saved budget is loaded again */
	let version = $state(0);

	$effect(() => {
		void version;
		void budgetLoader.load(params.accountingUnitKey, params.fiscalYearKey, params.budgetKey);
	});
	$effect(() => {
		void currentLoader.load(params.accountingUnitKey, params.fiscalYearKey);
	});

	/** Only the budget of the URL is shown, not one of an earlier load */
	const budget = $derived(
		budgetLoader.value?.key === params.budgetKey && budgetLoader.value.fiscalYearKey === params.fiscalYearKey
			? budgetLoader.value
			: undefined
	);
	const isCurrent = $derived(
		currentLoader.value?.fiscalYearKey === params.fiscalYearKey && currentLoader.value.value?.key === params.budgetKey
	);
	/** Approved budgets can no longer be changed */
	const editable = $derived(!!budget && !budget.approvedAt && canManage);

	const historyPath = $derived(
		`${resolve('/haushalte/[accountingUnitKey]/[fiscalYearKey]/haushaltsplan', {
			accountingUnitKey: params.accountingUnitKey,
			fiscalYearKey: params.fiscalYearKey
		})}?ansicht=historie`
	);
</script>

<div class="flex min-w-0 flex-col gap-6">
	<div class="flex flex-col gap-2">
		<Button variant="ghost" size="sm" class="-ml-2 self-start text-muted-foreground" href={historyPath}>
			<ArrowLeftIcon />
			Alle Haushaltspläne
		</Button>
		<div>
			<h1 class="flex flex-wrap items-center gap-3 text-3xl font-semibold tracking-tight">
				{budget?.title?.trim() || `Haushaltsplan ${params.budgetKey}`}
				{#if budget && editable}
					<BudgetStateBadge approved={false} current={isCurrent} />
				{/if}
			</h1>
			<p class="mt-1 text-muted-foreground">
				Haushalt {accountingUnit?.name ?? params.accountingUnitKey} · Haushaltsjahr {fiscalYear?.name ??
					params.fiscalYearKey}
			</p>
		</div>
	</div>

	{#if budgetLoader.error}
		<ErrorAlert
			message={budgetLoader.error}
			onRetry={() => void budgetLoader.load(params.accountingUnitKey, params.fiscalYearKey, params.budgetKey)}
		/>
	{:else if !budget}
		<PageSpinner />
	{:else if editable}
		<!-- Starts again once the saved budget is loaded, e.g. so new pots get their fixed keys -->
		{#key budget}
			<BudgetEditor
				accountingUnitKey={params.accountingUnitKey}
				fiscalYearKey={params.fiscalYearKey}
				{fiscalYears}
				existing={budget}
				{comparisons}
				cancelHref={historyPath}
				onSaved={() => version++}
				onApproved={() => {
					version++;
					// The approved budget may be the current one now
					void currentLoader.load(params.accountingUnitKey, params.fiscalYearKey);
				}}
			/>
		{/key}
	{:else}
		<BudgetView
			{budget}
			accountingUnitKey={params.accountingUnitKey}
			fiscalYearKey={params.fiscalYearKey}
			{fiscalYears}
			{comparisons}
			current={isCurrent}
		>
			{#snippet actions()}
				{#if canManage && budget.approvedAt}
					<UnapproveBudgetButton
						accountingUnitKey={params.accountingUnitKey}
						{budget}
						onUnapproved={() => {
							// Opens the editor, and the budget is no longer the current one
							version++;
							void currentLoader.load(params.accountingUnitKey, params.fiscalYearKey);
						}}
					/>
				{/if}
			{/snippet}
		</BudgetView>
	{/if}
</div>
