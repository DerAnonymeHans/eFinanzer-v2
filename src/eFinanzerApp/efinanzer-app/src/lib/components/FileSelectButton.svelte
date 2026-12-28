<script lang="ts">
	import type { Snippet } from 'svelte';
	import { Button, type ButtonProps } from '#lib/components/ui/button/index.js';

	interface Props extends Pick<ButtonProps, 'variant' | 'size' | 'class' | 'title' | 'disabled'> {
		label: string;
		/** File types that can be selected, e.g. ".pdf,.png". Users can get around it, so check the files too. */
		accept?: string;
		multiple?: boolean;
		onSelect: (files: File[]) => void;
		children: Snippet;
	}

	let { label, accept, multiple = false, onSelect, children, ...buttonProps }: Props = $props();

	let input = $state<HTMLInputElement>();

	function handleChange() {
		const files = [...(input?.files ?? [])];
		// Otherwise selecting the same file again would not be a change
		if (input) input.value = '';
		if (files.length > 0) onSelect(files);
	}
</script>

<Button type="button" {...buttonProps} aria-label={label} onclick={() => input?.click()}>
	{@render children()}
</Button>
<input
	bind:this={input}
	type="file"
	{accept}
	{multiple}
	class="hidden"
	data-testid={label}
	onchange={handleChange}
/>
