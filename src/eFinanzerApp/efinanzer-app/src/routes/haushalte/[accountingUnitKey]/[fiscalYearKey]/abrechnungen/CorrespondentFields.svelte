<script lang="ts" module>
	import apiClient from '#lib/api/client.js';
	import type { LoadFunctionResult } from '#lib/api/data-loading.svelte.js';
	import type { ReceiptCorrespondentSuggestion } from '#lib/api/types.js';

	/** Limits of the API, see ReceiptValidation in the backend */
	export const CORRESPONDENT_NAME_MAX_LENGTH = 100;
	export const CORRESPONDENT_ADDRESSLINE_MAX_LENGTH = 100;
	export const CORRESPONDENT_BANK_MAX_LENGTH = 100;

	const SUGGESTION_COUNT = 8;
	/** Waits for a pause in typing, so not every keystroke sends a request */
	const SEARCH_DELAY_MS = 300;

	export interface CorrespondentInput {
		name: string;
		iban: string;
		/** Name of the bank of the IBAN */
		bank: string;
		addressline1: string;
		addressline2: string;
	}

	export type CorrespondentErrors = Partial<Record<keyof CorrespondentInput, string>>;

	async function fetchSuggestions(accountingUnitKey: string, search: string): LoadFunctionResult<ReceiptCorrespondentSuggestion[]> {
		const { data, response } = await apiClient.GET('/api/manage-receipts/list-receipt-correspondents', {
			params: { query: { accountingUnitKey, search: search || undefined, PageSize: SUGGESTION_COUNT } }
		});
		return response.ok && data ? { value: data.items } : { error: response };
	}
</script>

<script lang="ts">
	import { onDestroy, tick, untrack } from 'svelte';
	import PlusIcon from '@lucide/svelte/icons/plus';
	import { Button } from '#lib/components/ui/button/index.js';
	import * as Field from '#lib/components/ui/field/index.js';
	import { Input } from '#lib/components/ui/input/index.js';
	import { Spinner } from '#lib/components/ui/spinner/index.js';
	import { useDataLoader } from '#lib/api/data-loading.svelte.js';
	import type { PaymentType } from '#lib/api/types.js';
	import { formatIban } from '#lib/texts/iban.js';
	import { cn } from '#lib/type-utils.js';
	import { toFieldErrors } from '#lib/utils.js';

	interface Props {
		accountingUnitKey: string;
		correspondent: CorrespondentInput;
		/** The other party: the receiver of money paid out, the payer of money paid in, e.g. "Empfänger" */
		label: string;
		paymentType: PaymentType;
		errors: CorrespondentErrors;
		/** Called after a suggestion was taken over, which does not fire an input event */
		onSelect: () => void;
	}

	let { accountingUnitKey, correspondent = $bindable(), label, paymentType, errors, onSelect }: Props = $props();

	// Cash is paid in person, so there is no IBAN and no bank
	const showIban = $derived(paymentType !== 'Cash');
	/** Few receipts need the bank, its field is only shown once added or if there is one */
	let bankAdded = $state(untrack(() => !!correspondent.bank));
	const showBank = $derived(showIban && bankAdded);
	/** The user wants to type right away, so the new field gets the focus once it is shown */
	async function addBank() {
		bankAdded = true;
		await tick();
		document.getElementById('correspondent-bank')?.focus();
	}

	const suggestionsLoader = useDataLoader(fetchSuggestions, 'Vorschläge konnten nicht geladen werden');
	let search = $state('');
	let searchTimeout: ReturnType<typeof setTimeout> | undefined;

	// Without a search, the correspondents of the most recent receipts
	$effect(() => {
		void suggestionsLoader.load(accountingUnitKey, search);
	});

	function searchLater(term: string) {
		clearTimeout(searchTimeout);
		searchTimeout = setTimeout(() => (search = term.trim()), SEARCH_DELAY_MS);
	}

	onDestroy(() => clearTimeout(searchTimeout));

	function select(suggestion: ReceiptCorrespondentSuggestion) {
		correspondent = {
			name: suggestion.name,
			iban: suggestion.iban ? formatIban(suggestion.iban) : '',
			bank: suggestion.bank ?? '',
			addressline1: suggestion.addressline1 ?? '',
			addressline2: suggestion.addressline2 ?? ''
		};
		if (suggestion.bank) bankAdded = true;
		onSelect();
	}

	const suggestions = $derived(suggestionsLoader.value ?? []);

	function describe(suggestion: ReceiptCorrespondentSuggestion) {
		return [
			suggestion.name,
			suggestion.iban && formatIban(suggestion.iban),
			suggestion.bank,
			suggestion.addressline1,
			suggestion.addressline2
		]
			.filter(Boolean)
			.join('\n');
	}
</script>

<section class="flex flex-col gap-3" aria-labelledby="receipt-correspondent-heading">
	<h3 id="receipt-correspondent-heading" class="font-semibold">{label}</h3>

	<!-- With the bank three fields of the same width, the address lines below keep their two columns -->
	<div class={cn('grid gap-4 sm:grid-cols-2', showBank && 'sm:grid-cols-3')}>
		<Field.Field data-invalid={!!errors.name || undefined}>
			<Field.Label for="correspondent-name">Name</Field.Label>
			<Input
				id="correspondent-name"
				bind:value={correspondent.name}
				oninput={() => searchLater(correspondent.name)}
				maxlength={CORRESPONDENT_NAME_MAX_LENGTH}
				autocomplete="off"
				aria-invalid={!!errors.name || undefined}
			/>
			<Field.Error errors={toFieldErrors(errors.name)} />
		</Field.Field>

		{#if showIban}
			<Field.Field data-invalid={!!errors.iban || undefined}>
				<Field.Label for="correspondent-iban">IBAN</Field.Label>
				<div class="flex gap-2">
					<Input
						id="correspondent-iban"
						bind:value={correspondent.iban}
						oninput={() => searchLater(correspondent.iban)}
						autocomplete="off"
						spellcheck={false}
						class="min-w-0 flex-1 font-mono"
						aria-invalid={!!errors.iban || undefined}
					/>
					{#if !showBank}
						<Button variant="outline" class="shrink-0" onclick={addBank}>
							<PlusIcon />
							Bank
						</Button>
					{/if}
				</div>
				<Field.Error errors={toFieldErrors(errors.iban)} />
			</Field.Field>
		{/if}

		{#if showBank}
			<Field.Field data-invalid={!!errors.bank || undefined}>
				<Field.Label for="correspondent-bank">Bank</Field.Label>
				<Input
					id="correspondent-bank"
					bind:value={correspondent.bank}
					maxlength={CORRESPONDENT_BANK_MAX_LENGTH}
					aria-invalid={!!errors.bank || undefined}
				/>
				<Field.Error errors={toFieldErrors(errors.bank)} />
			</Field.Field>
		{/if}
	</div>

	<div class="grid gap-4 sm:grid-cols-2">

		<Field.Field data-invalid={!!errors.addressline1 || undefined}>
			<Field.Label for="correspondent-addressline1">Adresszeile 1</Field.Label>
			<Input
				id="correspondent-addressline1"
				bind:value={correspondent.addressline1}
				maxlength={CORRESPONDENT_ADDRESSLINE_MAX_LENGTH}
				aria-invalid={!!errors.addressline1 || undefined}
			/>
			<Field.Error errors={toFieldErrors(errors.addressline1)} />
		</Field.Field>

		<Field.Field data-invalid={!!errors.addressline2 || undefined}>
			<Field.Label for="correspondent-addressline2">Adresszeile 2</Field.Label>
			<Input
				id="correspondent-addressline2"
				bind:value={correspondent.addressline2}
				maxlength={CORRESPONDENT_ADDRESSLINE_MAX_LENGTH}
				aria-invalid={!!errors.addressline2 || undefined}
			/>
			<Field.Error errors={toFieldErrors(errors.addressline2)} />
		</Field.Field>
	</div>

	{#if suggestions.length > 0 || suggestionsLoader.loading}
		<div class="flex flex-wrap items-center gap-2" aria-busy={suggestionsLoader.loading}>
			<span class="text-sm text-muted-foreground">{search ? `Passende ${label}` : 'Zuletzt verwendet'}</span>
			{#each suggestions as suggestion (describe(suggestion))}
				<button
					type="button"
					class="inline-flex max-w-[240px] items-center gap-1.5 rounded-full border bg-background px-3 py-1 text-sm whitespace-nowrap transition-colors hover:bg-accent hover:text-accent-foreground focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
					title={describe(suggestion)}
					aria-label={`${label} ${suggestion.name} übernehmen`}
					onclick={() => select(suggestion)}
				>
					<!-- Always one line: only the name shrinks and is cut off, the end of the IBAN stays whole -->
					<span class="min-w-0 truncate">{suggestion.name}</span>
					{#if showIban && suggestion.iban}
						<span class="shrink-0 font-mono text-xs text-muted-foreground">…{suggestion.iban.slice(-4)}</span>
					{/if}
				</button>
			{/each}
			{#if suggestionsLoader.loading}
				<Spinner class="text-muted-foreground" />
			{/if}
		</div>
	{/if}
</section>
