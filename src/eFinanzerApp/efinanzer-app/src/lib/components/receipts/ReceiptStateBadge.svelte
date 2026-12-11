<script lang="ts" module>
	import type { ReceiptPositionState } from '#lib/api/types.js';

	/** Planned blue, payable yellow, completed green */
	const stateClasses: Record<ReceiptPositionState, string> = {
		Planned: 'bg-blue-100 text-blue-800 dark:bg-blue-500/20 dark:text-blue-300',
		Payable: 'bg-yellow-100 text-yellow-800 dark:bg-yellow-500/20 dark:text-yellow-300',
		Completed: 'bg-emerald-100 text-emerald-800 dark:bg-emerald-500/20 dark:text-emerald-300'
	};
</script>

<script lang="ts">
	import { Badge } from '#lib/components/ui/badge/index.js';
	import { positionStateLabels } from '#lib/texts/receipts.js';

	interface Props {
		/** State of a receipt or one of its positions */
		state: ReceiptPositionState;
	}

	let { state }: Props = $props();
</script>

<Badge class={stateClasses[state]}>{positionStateLabels[state]}</Badge>
