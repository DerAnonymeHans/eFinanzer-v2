<script lang="ts">
	import type { Snippet } from 'svelte';
	import FilterIcon from '@lucide/svelte/icons/filter';
	import { Button } from '#lib/components/ui/button/index.js';
	import * as Popover from '#lib/components/ui/popover/index.js';
	import { cn } from '#lib/type-utils.js';

	interface Props {
		/** Name of the column, e.g. "Datum" */
		label: string;
		/** Whether a filter is set, the icon is highlighted then */
		active: boolean;
		onReset: () => void;
		/** The inputs of the filter */
		children: Snippet;
	}

	let { label, active, onReset, children }: Props = $props();
</script>

<Popover.Root>
	<Popover.Trigger>
		{#snippet child({ props })}
			<Button
				{...props}
				variant="ghost"
				size="icon-xs"
				class={cn('text-muted-foreground', active && 'bg-primary/10 text-primary hover:bg-primary/15 hover:text-primary')}
				aria-label={active ? `Filter für ${label} (aktiv)` : `Filter für ${label}`}
				title={`Nach ${label} filtern`}
			>
				<FilterIcon class={cn(active && 'fill-current')} />
			</Button>
		{/snippet}
	</Popover.Trigger>
	<Popover.Content class="flex w-auto min-w-56 flex-col gap-3 p-3" align="start">
		<p class="text-sm font-medium">{label}</p>
		{@render children()}
		<Button variant="outline" size="sm" disabled={!active} onclick={onReset}>Zurücksetzen</Button>
	</Popover.Content>
</Popover.Root>
