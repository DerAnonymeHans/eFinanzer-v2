<script lang="ts" module>
	import type { ReceiptPositionState } from '#lib/api/types.js';
	import type { BudgetColumn } from './budget-rows.js';

	const textHeaders: Partial<Record<BudgetColumn, string>> = {
		description: 'Beschreibung',
		expenditureAmount: 'Ausgaben',
		difference: 'Differenz'
	};

	/** The actual amounts are named by the state of the receipts they count, with the badge of that state */
	const balanceStates: Partial<Record<BudgetColumn, ReceiptPositionState>> = {
		plannedBalance: 'Planned',
		payableBalance: 'Payable',
		completedBalance: 'Completed'
	};
</script>

<script lang="ts">
	import ReceiptStateBadge from '#lib/components/receipts/ReceiptStateBadge.svelte';

	let { column }: { column: BudgetColumn } = $props();

	const state = $derived(balanceStates[column]);
</script>

{#if state}
	<span class="inline-flex items-center gap-1.5">Ist-Stand <ReceiptStateBadge {state} /></span>
{:else}
	{textHeaders[column]}
{/if}
