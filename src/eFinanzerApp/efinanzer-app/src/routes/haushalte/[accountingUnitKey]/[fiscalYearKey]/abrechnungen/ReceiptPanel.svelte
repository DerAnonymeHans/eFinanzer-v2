<script lang="ts" module>
	import apiClient from '#lib/api/client.js';
	import type { LoadFunctionResult } from '#lib/api/data-loading.svelte.js';
	import type { Receipt } from '#lib/api/types.js';
	import type { PotGroup } from '#lib/texts/budget-pots.js';

	async function fetchReceipt(accountingUnitKey: string, fiscalYearKey: string, number: string): LoadFunctionResult<Receipt> {
		const { data, response } = await apiClient.GET('/api/manage-receipts/get-receipt', {
			params: { query: { accountingUnitKey, fiscalYearKey, number } }
		});
		if (response.ok && data) return { value: data };
		if (response.status === 404) return { error: `Die Abrechnung ${number} gibt es nicht (mehr)` };
		return { error: response };
	}
</script>

<script lang="ts">
	import { fly } from 'svelte/transition';
	import XIcon from '@lucide/svelte/icons/x';
	import { Button } from '#lib/components/ui/button/index.js';
	import ErrorAlert from '#lib/components/ErrorAlert.svelte';
	import PageSpinner from '#lib/components/PageSpinner.svelte';
	import { useDataLoader } from '#lib/api/data-loading.svelte.js';
	import { mobile } from '#lib/reactivity/is-mobile.svelte.js';
	import { cn } from '#lib/type-utils.js';
	import ReceiptFileViewer from './ReceiptFileViewer.svelte';
	import ReceiptForm, { TITLE_ID } from './ReceiptForm.svelte';
	import type { ViewedFile } from './receipt-files.js';

	interface Props {
		open: boolean;
		accountingUnitKey: string;
		fiscalYearKey: string;
		/** Number of the receipt to show, creates a new one if undefined */
		number?: string;
		/** Groups of the current budget, their pots can be chosen */
		budgetPotGroups: PotGroup[];
		/** Changes after the receipt was saved, so it is loaded again */
		version: number;
		/** Called after the receipt was saved, with its number */
		onSaved: (number: string) => void;
		/** Called after the receipt was signed or a signature withdrawn */
		onSignaturesChanged?: () => void;
	}

	let {
		open = $bindable(),
		accountingUnitKey,
		fiscalYearKey,
		number,
		budgetPotGroups,
		version,
		onSaved,
		onSignaturesChanged
	}: Props = $props();

	const receiptLoader = useDataLoader(fetchReceipt, 'Abrechnung konnte nicht geladen werden');

	// Loads the receipt again when another one is shown or after it was saved
	$effect(() => {
		void version;
		if (number) void receiptLoader.load(accountingUnitKey, fiscalYearKey, number);
	});

	function handleKeydown(event: KeyboardEvent) {
		// Escape in an open select or popover only closes that
		if (event.key !== 'Escape' || !open || event.defaultPrevented) return;
		if (showViewer) viewedFile = undefined;
		else open = false;
	}

	let viewedFile = $state.raw<ViewedFile>();
	// On small screens files are only downloaded
	const showViewer = $derived(open && viewedFile !== undefined && !mobile.current);

	// The file belongs to the receipt that was shown
	$effect(() => {
		void open;
		void number;
		viewedFile = undefined;
	});

	// Only the receipt of the current number may fill the form, not one of an earlier load
	const receipt = $derived(receiptLoader.value?.number === number ? receiptLoader.value : undefined);
</script>

<svelte:window onkeydown={handleKeydown} />

{#if showViewer && viewedFile}
	<ReceiptFileViewer viewed={viewedFile} onClose={() => (viewedFile = undefined)} />
{/if}

{#if open}
	<div
		class={cn(
			'fixed z-40 flex flex-col overflow-hidden rounded-2xl border bg-popover text-popover-foreground shadow-2xl',
			mobile.current ? 'inset-x-2 bottom-2 h-[90dvh]' : 'top-3 right-3 bottom-3 w-[calc(50vw-0.75rem)]'
		)}
		role="dialog"
		aria-labelledby={TITLE_ID}
		transition:fly={mobile.current ? { y: 48, duration: 200 } : { x: 48, duration: 200 }}
	>
		<Button
			variant="ghost"
			size="icon-sm"
			class="absolute top-3.5 right-3.5 z-10"
			aria-label="Schließen"
			title="Schließen"
			onclick={() => (open = false)}
		>
			<XIcon />
		</Button>

		{#if !number}
			<ReceiptForm {accountingUnitKey} {fiscalYearKey} {budgetPotGroups} {onSaved} bind:viewedFile />
		{:else if receiptLoader.error}
			<h2 id={TITLE_ID} class="px-6 py-4 text-lg font-semibold">Abrechnung {number}</h2>
			<div class="px-6">
				<ErrorAlert
					message={receiptLoader.error}
					onRetry={() => void receiptLoader.load(accountingUnitKey, fiscalYearKey, number)}
				/>
			</div>
		{:else if !receipt}
			<h2 id={TITLE_ID} class="sr-only">Abrechnung {number}</h2>
			<PageSpinner />
		{:else}
			{#key receipt}
				<ReceiptForm
					{accountingUnitKey}
					{fiscalYearKey}
					{receipt}
					{budgetPotGroups}
					{onSaved}
					{onSignaturesChanged}
					bind:viewedFile
				/>
			{/key}
		{/if}
	</div>
{/if}
