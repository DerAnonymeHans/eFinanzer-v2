<script lang="ts">
	import type { Component } from 'svelte';
	import * as Tooltip from '#lib/components/ui/tooltip/index.js';

	// Only for tests, the app has the provider in the root layout
	let { component: Content, componentProps }: { component: Component<any>; componentProps: Record<string, unknown> } = $props();
</script>

<Tooltip.Provider><Content {...componentProps} /></Tooltip.Provider>
