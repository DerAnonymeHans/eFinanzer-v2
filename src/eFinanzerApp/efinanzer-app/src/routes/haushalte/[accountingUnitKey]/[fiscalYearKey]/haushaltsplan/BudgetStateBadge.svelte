<script lang="ts">
	import { Badge } from '#lib/components/ui/badge/index.js';

	interface Props {
		/** Approved budgets can no longer be changed, the others are drafts */
		approved: boolean;
		/** The budget that applies today */
		current?: boolean;
	}

	let { approved, current = false }: Props = $props();
</script>

<span class="inline-flex items-center gap-1.5">
	{#if approved}
		<Badge class="bg-emerald-100 text-emerald-800 dark:bg-emerald-500/20 dark:text-emerald-300">Beschlossen</Badge>
	{:else}
		<Badge class="bg-amber-100 text-amber-800 dark:bg-amber-500/20 dark:text-amber-300">Entwurf</Badge>
	{/if}
	{#if current}
		<Badge class="bg-blue-100 text-blue-800 dark:bg-blue-500/20 dark:text-blue-300">Aktuell</Badge>
	{/if}
</span>
