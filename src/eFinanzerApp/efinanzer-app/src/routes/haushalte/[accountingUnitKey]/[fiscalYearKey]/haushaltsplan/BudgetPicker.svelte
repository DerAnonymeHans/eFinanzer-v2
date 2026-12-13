<script lang="ts">
	import * as Field from '#lib/components/ui/field/index.js';
	import * as Select from '#lib/components/ui/select/index.js';
	import { Skeleton } from '#lib/components/ui/skeleton/index.js';
	import ErrorAlert from '#lib/components/ErrorAlert.svelte';
	import { useDataLoader } from '#lib/api/data-loading.svelte.js';
	import { fetchFiscalYearBudgets } from './budget-api.js';
	import type { FiscalYear } from '#lib/api/types.js';
	import { cn } from '#lib/type-utils.js';

	interface Props {
		/** Unique on the page, for the label of the select */
		id: string;
		accountingUnitKey: string;
		/** The Haushaltsjahre the budget can be taken from */
		fiscalYears: FiscalYear[];
		/** The Haushaltsjahr whose budgets are shown */
		fiscalYearKey: string;
		/** Key of the selected budget of the shown Haushaltsjahr */
		selectedKey?: string;
		/** Keys of budgets of the shown Haushaltsjahr that can't be chosen, e.g. ones that are compared already */
		disabledKeys?: string[];
		/** Called with the key of a clicked budget */
		onSelect: (key: string) => void;
		disabled?: boolean;
	}

	let {
		id,
		accountingUnitKey,
		fiscalYears,
		fiscalYearKey = $bindable(),
		selectedKey,
		disabledKeys = [],
		onSelect,
		disabled = false
	}: Props = $props();

	const budgetsLoader = useDataLoader(fetchFiscalYearBudgets, 'Haushaltspläne konnten nicht geladen werden');

	$effect(() => {
		void budgetsLoader.load(accountingUnitKey, fiscalYearKey);
	});

	/** The budgets of the previous Haushaltsjahr are never shown */
	const budgets = $derived(
		budgetsLoader.value?.fiscalYearKey === fiscalYearKey ? budgetsLoader.value.value : undefined
	);
	const selectedFiscalYear = $derived(fiscalYears.find((year) => year.key === fiscalYearKey));
</script>

<div class="flex flex-col gap-4">
	<Field.Field class="max-w-xs">
		<Field.Label for={id}>Haushaltsjahr</Field.Label>
		<Select.Root type="single" bind:value={fiscalYearKey} {disabled}>
			<Select.Trigger {id} class="w-full">{selectedFiscalYear?.name ?? fiscalYearKey}</Select.Trigger>
			<Select.Content>
				{#each fiscalYears as year (year.key)}
					<Select.Item value={year.key} label={year.name ?? year.key} />
				{/each}
			</Select.Content>
		</Select.Root>
	</Field.Field>

	{#if budgetsLoader.error}
		<ErrorAlert message={budgetsLoader.error} onRetry={() => void budgetsLoader.load(accountingUnitKey, fiscalYearKey)} />
	{:else if !budgets}
		<div class="flex gap-2">
			<Skeleton class="h-7 w-28 rounded-full" />
			<Skeleton class="h-7 w-20 rounded-full" />
		</div>
	{:else if budgets.length === 0}
		<p class="text-sm text-muted-foreground">In diesem Haushaltsjahr gibt es noch keine Haushaltspläne.</p>
	{:else}
		<div class="flex flex-wrap gap-2" role="group" aria-label="Haushaltspläne">
			{#each budgets as budget (budget.key)}
				{@const selected = selectedKey === budget.key}
				{@const title = budget.title?.trim()}
				<button
					type="button"
					class={cn(
						'inline-flex h-7 items-center gap-1.5 rounded-full border px-3 text-sm font-medium transition-colors focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none disabled:pointer-events-none disabled:opacity-50',
						selected
							? 'border-primary bg-primary text-primary-foreground'
							: 'bg-background hover:bg-accent hover:text-accent-foreground'
					)}
					aria-pressed={selected}
					disabled={disabled || disabledKeys.includes(budget.key)}
					onclick={() => onSelect(budget.key)}
				>
					{title || budget.key}
					{#if title}
						<span class={cn('font-mono text-xs', selected ? 'opacity-80' : 'text-muted-foreground')}>
							{budget.key}
						</span>
					{/if}
				</button>
			{/each}
		</div>
	{/if}
</div>
