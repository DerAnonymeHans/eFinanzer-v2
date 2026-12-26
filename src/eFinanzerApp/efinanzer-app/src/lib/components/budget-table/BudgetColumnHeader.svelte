<script lang="ts" module>
	import type { ReceiptPositionState } from '#lib/api/types.js';
	import type { BudgetColumn, BudgetSide } from './budget-rows.js';

	const textHeaders: Partial<Record<BudgetColumn, string>> = {
		description: 'Beschreibung',
		difference: 'Differenz',
		approval: 'Sperrvermerk',
		cappedBy: 'Gedeckelt durch'
	};

	/** The planned amount is named by the side of the budget */
	const amountHeaders: Record<BudgetSide, string> = { income: 'Einnahmen', expenditure: 'Ausgaben' };

	/** The actual amounts are named by the state of the receipts they count, with the badge of that state */
	const balanceStates: Partial<Record<BudgetColumn, ReceiptPositionState>> = {
		plannedBalance: 'Planned',
		payableBalance: 'Payable',
		bookedBalance: 'Booked'
	};
</script>

<script lang="ts">
	import ReceiptStateBadge from '#lib/components/receipts/ReceiptStateBadge.svelte';

	let { column, side }: { column: BudgetColumn; side: BudgetSide } = $props();

	const state = $derived(balanceStates[column]);
</script>

{#if state}
	<span class="inline-flex items-center gap-1.5">Ist-Stand <ReceiptStateBadge {state} /></span>
{:else}
	{column === 'amount' ? amountHeaders[side] : textHeaders[column]}
{/if}
