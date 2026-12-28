<script lang="ts">
	import type { Snippet } from 'svelte';
	import { Button, type ButtonProps } from '#lib/components/ui/button/index.js';
	import { Spinner } from '#lib/components/ui/spinner/index.js';
	import * as Tooltip from '#lib/components/ui/tooltip/index.js';
	import { mobile } from '#lib/reactivity/is-mobile.svelte.js';
	import type { FormFile } from './receipt-files.js';

	interface Props extends Pick<ButtonProps, 'variant' | 'size' | 'class'> {
		file: FormFile;
		onOpen: (file: FormFile) => void;
		onDownload: (file: FormFile) => Promise<void>;
		children: Snippet;
	}

	let { file, onOpen, onDownload, children, ...buttonProps }: Props = $props();

	let downloading = $state(false);

	async function handleClick(event: MouseEvent) {
		// There is no room for the viewer on small screens
		if (!event.shiftKey && !mobile.current) return onOpen(file);
		if (downloading) return;
		downloading = true;
		await onDownload(file);
		downloading = false;
	}
</script>

<Tooltip.Root>
	<Tooltip.Trigger onclick={handleClick}>
		{#snippet child({ props })}
			<Button
				{...props}
				type="button"
				{...buttonProps}
				aria-label={`${file.name} ${mobile.current ? 'herunterladen' : 'öffnen'}`}
			>
				{#if downloading}<Spinner />{:else}{@render children()}{/if}
			</Button>
		{/snippet}
	</Tooltip.Trigger>
	<Tooltip.Content class="flex-col items-start gap-0.5">
		<span class="max-w-full break-words">{file.name}{file.id === undefined ? ' (noch nicht gespeichert)' : ''}</span>
		{#if !mobile.current}<span class="opacity-70">Umschalt + Klick zum Herunterladen</span>{/if}
	</Tooltip.Content>
</Tooltip.Root>
