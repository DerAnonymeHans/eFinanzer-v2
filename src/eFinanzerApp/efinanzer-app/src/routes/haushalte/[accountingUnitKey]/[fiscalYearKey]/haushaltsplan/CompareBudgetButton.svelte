<script lang="ts">
	import { untrack } from 'svelte';
	import { toast } from 'svelte-sonner';
	import PlusIcon from '@lucide/svelte/icons/plus';
	import * as Popover from '#lib/components/ui/popover/index.js';
	import { Spinner } from '#lib/components/ui/spinner/index.js';
	import apiClient from '#lib/api/client.js';
	import type { Budget, FiscalYear } from '#lib/api/types.js';
	import BudgetPicker from './BudgetPicker.svelte';
	import type { BudgetRef } from '#lib/components/budget-table/budget-rows.js';

	interface Props {
		accountingUnitKey: string;
		/** The Haushaltsjahre the budget can be taken from */
		fiscalYears: FiscalYear[];
		/** Shown at first, usually the one of the page */
		initialFiscalYearKey: string;
		/** Budgets that are compared already or are the reference, they can't be chosen */
		excluded: BudgetRef[];
		/** Called with the chosen budget and its Haushaltsjahr */
		onAdd: (budget: Budget, fiscalYearKey: string) => void;
	}

	let { accountingUnitKey, fiscalYears, initialFiscalYearKey, excluded, onAdd }: Props = $props();

	let open = $state(false);
	let fiscalYearKey = $state(untrack(() => initialFiscalYearKey));
	let loadingKey = $state<string>();

	const disabledKeys = $derived(
		excluded.filter((budget) => budget.fiscalYearKey === fiscalYearKey).map((budget) => budget.key)
	);

	async function add(key: string) {
		const yearKey = fiscalYearKey;
		const failureText = 'Haushaltsplan konnte nicht geladen werden';

		loadingKey = key;
		try {
			const { data, response } = await apiClient.GET('/api/manage-budgets/get-budget', {
				params: { query: { accountingUnitKey, fiscalYearKey: yearKey, key } }
			});
			if (response.ok && data) {
				onAdd(data, yearKey);
				open = false;
			} else if (response.status === 404) toast.error('Der Haushaltsplan existiert nicht mehr');
			else toast.error(`${failureText} (HTTP ${response.status})`);
		} catch {
			toast.error(failureText);
		} finally {
			loadingKey = undefined;
		}
	}
</script>

<Popover.Root bind:open>
	<!-- Spans the whole height of the table at its right edge, the text reads from top to bottom -->
	<Popover.Trigger
		class="flex w-9 flex-col items-center justify-center gap-2 py-3 text-sm font-medium text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none focus-visible:ring-inset data-[state=open]:bg-accent data-[state=open]:text-accent-foreground"
		title="Haushaltsplan zum Vergleich hinzufügen"
	>
		<span class="[writing-mode:vertical-rl]">Vergleichen</span>
		<PlusIcon class="size-4" />
	</Popover.Trigger>
	<Popover.Content
		role="dialog"
		aria-label="Vergleichen mit"
		class="flex w-96 max-w-[calc(100vw-2rem)] flex-col gap-3 p-4" side="left" align="start">
		<p class="flex items-center gap-2 text-sm font-medium">
			Vergleichen mit
			{#if loadingKey}<Spinner class="size-3.5" />{/if}
		</p>
		<BudgetPicker
			id="budget-compare-fiscal-year"
			{accountingUnitKey}
			{fiscalYears}
			bind:fiscalYearKey
			{disabledKeys}
			onSelect={add}
			disabled={!!loadingKey}
		/>
	</Popover.Content>
</Popover.Root>
