<script lang="ts">
	import type { Component } from 'svelte';
	import * as Tooltip from '#lib/components/ui/tooltip/index.js';

	// Only for tests, the app has the provider in the root layout
	let { component, componentProps }: { component: Component<never>; componentProps: Record<string, unknown> } = $props();

	// Component<never> accepts any component, but can't be rendered without the cast
	const Content = $derived(component as Component<Record<string, unknown>>);
</script>

<Tooltip.Provider><Content {...componentProps} /></Tooltip.Provider>
