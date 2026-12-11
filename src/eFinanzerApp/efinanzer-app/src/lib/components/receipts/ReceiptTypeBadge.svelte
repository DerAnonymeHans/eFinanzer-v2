<script lang="ts" module>
	import type { ReceiptType } from '#lib/api/types.js';

	/** Standard receipts are the usual case and get no badge */
	const typeClasses: Record<Exclude<ReceiptType, 'Standard'>, string> = {
		BudgetInstallment: 'bg-violet-100 text-violet-800 dark:bg-violet-500/20 dark:text-violet-300',
		Carryover: 'bg-orange-100 text-orange-800 dark:bg-orange-500/20 dark:text-orange-300'
	};
</script>

<script lang="ts">
	import { Badge } from '#lib/components/ui/badge/index.js';
	import { receiptTypeLabels } from '#lib/texts/receipts.js';

	interface Props {
		type: ReceiptType;
		/** Shows a neutral badge for standard receipts too, e.g. in a select of the type */
		showStandard?: boolean;
	}

	let { type, showStandard = false }: Props = $props();
</script>

{#if type !== 'Standard'}
	<Badge class={typeClasses[type]}>{receiptTypeLabels[type]}</Badge>
{:else if showStandard}
	<Badge variant="secondary">{receiptTypeLabels[type]}</Badge>
{/if}
