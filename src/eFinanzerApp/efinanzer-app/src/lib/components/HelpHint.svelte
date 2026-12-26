<script lang="ts">
	import type { Snippet } from 'svelte';
	import CircleQuestionMarkIcon from '@lucide/svelte/icons/circle-question-mark';
	import { Button } from '#lib/components/ui/button/index.js';
	import * as Popover from '#lib/components/ui/popover/index.js';

	interface Props {
		/** What the help is about, e.g. "Titel" */
		label: string;
		/** The help text */
		children: Snippet;
	}

	let { label, children }: Props = $props();
</script>

<!--
	Opens on click instead of hover, so it works on touch screens too. The button reaches beyond the line it is in instead
	of making it higher, so a label with a hint is as high as one without and fields next to each other stay aligned.
-->
<Popover.Root>
	<Popover.Trigger>
		{#snippet child({ props })}
			<Button
				{...props}
				variant="ghost"
				size="icon-xs"
				class="-my-1 text-muted-foreground"
				aria-label={`Hilfe zu ${label}`}
				title={`Hilfe zu ${label}`}
			>
				<CircleQuestionMarkIcon />
			</Button>
		{/snippet}
	</Popover.Trigger>
	<Popover.Content class="flex w-72 flex-col gap-2 p-3 text-sm" align="start">
		<p class="font-medium">{label}</p>
		<div class="text-muted-foreground">
			{@render children()}
		</div>
	</Popover.Content>
</Popover.Root>
