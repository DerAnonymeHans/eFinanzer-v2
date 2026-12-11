<script lang="ts" module>
	import apiClient from '#lib/api/client.js';
	import type { LoadFunctionResult } from '#lib/api/data-loading.svelte.js';
	import type { ReceiptReceiverSuggestion } from '#lib/api/types.js';

	/** Limits of the API, see ReceiptValidation in the backend */
	export const RECEIVER_NAME_MAX_LENGTH = 100;
	export const RECEIVER_ADDRESSLINE_MAX_LENGTH = 100;

	const SUGGESTION_COUNT = 8;
	/** Waits for a pause in typing, so not every keystroke sends a request */
	const SEARCH_DELAY_MS = 300;

	export interface ReceiverInput {
		name: string;
		iban: string;
		addressline1: string;
		addressline2: string;
	}

	export type ReceiverErrors = Partial<Record<keyof ReceiverInput, string>>;

	async function fetchSuggestions(accountingUnitKey: string, search: string): LoadFunctionResult<ReceiptReceiverSuggestion[]> {
		const { data, response } = await apiClient.GET('/api/manage-receipts/list-receipt-receivers', {
			params: { query: { accountingUnitKey, search: search || undefined, PageSize: SUGGESTION_COUNT } }
		});
		return response.ok && data ? { value: data.items } : { error: response };
	}
</script>

<script lang="ts">
	import { onDestroy } from 'svelte';
	import * as Field from '#lib/components/ui/field/index.js';
	import { Input } from '#lib/components/ui/input/index.js';
	import { Spinner } from '#lib/components/ui/spinner/index.js';
	import { useDataLoader } from '#lib/api/data-loading.svelte.js';
	import type { PaymentType } from '#lib/api/types.js';
	import { formatIban } from '#lib/texts/iban.js';
	import { toFieldErrors } from '#lib/utils.js';

	interface Props {
		accountingUnitKey: string;
		receiver: ReceiverInput;
		paymentType: PaymentType;
		errors: ReceiverErrors;
		/** Called after a suggestion was taken over, which does not fire an input event */
		onSelect: () => void;
	}

	let { accountingUnitKey, receiver = $bindable(), paymentType, errors, onSelect }: Props = $props();

	// Cash is paid in person, so there is no IBAN
	const showIban = $derived(paymentType !== 'Cash');

	const suggestionsLoader = useDataLoader(fetchSuggestions, 'Empfänger konnten nicht geladen werden');
	let search = $state('');
	let searchTimeout: ReturnType<typeof setTimeout> | undefined;

	// Without a search, the receivers of the most recent receipts
	$effect(() => {
		void suggestionsLoader.load(accountingUnitKey, search);
	});

	function searchLater(term: string) {
		clearTimeout(searchTimeout);
		searchTimeout = setTimeout(() => (search = term.trim()), SEARCH_DELAY_MS);
	}

	onDestroy(() => clearTimeout(searchTimeout));

	function select(suggestion: ReceiptReceiverSuggestion) {
		receiver = {
			name: suggestion.name,
			iban: suggestion.iban ? formatIban(suggestion.iban) : '',
			addressline1: suggestion.addressline1 ?? '',
			addressline2: suggestion.addressline2 ?? ''
		};
		onSelect();
	}

	const suggestions = $derived(suggestionsLoader.value ?? []);

	function describe(suggestion: ReceiptReceiverSuggestion) {
		return [suggestion.name, suggestion.iban && formatIban(suggestion.iban), suggestion.addressline1, suggestion.addressline2]
			.filter(Boolean)
			.join('\n');
	}
</script>

<section class="flex flex-col gap-3" aria-labelledby="receipt-receiver-heading">
	<h3 id="receipt-receiver-heading" class="font-semibold">Empfänger</h3>

	<div class="grid gap-4 sm:grid-cols-2">
		<Field.Field data-invalid={!!errors.name || undefined}>
			<Field.Label for="receiver-name">Name</Field.Label>
			<Input
				id="receiver-name"
				bind:value={receiver.name}
				oninput={() => searchLater(receiver.name)}
				maxlength={RECEIVER_NAME_MAX_LENGTH}
				autocomplete="off"
				aria-invalid={!!errors.name || undefined}
			/>
			<Field.Error errors={toFieldErrors(errors.name)} />
		</Field.Field>

		{#if showIban}
			<Field.Field data-invalid={!!errors.iban || undefined}>
				<Field.Label for="receiver-iban">IBAN</Field.Label>
				<Input
					id="receiver-iban"
					bind:value={receiver.iban}
					oninput={() => searchLater(receiver.iban)}
					autocomplete="off"
					spellcheck={false}
					class="font-mono"
					aria-invalid={!!errors.iban || undefined}
				/>
				<Field.Error errors={toFieldErrors(errors.iban)} />
			</Field.Field>
		{/if}

		<Field.Field data-invalid={!!errors.addressline1 || undefined}>
			<Field.Label for="receiver-addressline1">Adresszeile 1</Field.Label>
			<Input
				id="receiver-addressline1"
				bind:value={receiver.addressline1}
				maxlength={RECEIVER_ADDRESSLINE_MAX_LENGTH}
				aria-invalid={!!errors.addressline1 || undefined}
			/>
			<Field.Error errors={toFieldErrors(errors.addressline1)} />
		</Field.Field>

		<Field.Field data-invalid={!!errors.addressline2 || undefined}>
			<Field.Label for="receiver-addressline2">Adresszeile 2</Field.Label>
			<Input
				id="receiver-addressline2"
				bind:value={receiver.addressline2}
				maxlength={RECEIVER_ADDRESSLINE_MAX_LENGTH}
				aria-invalid={!!errors.addressline2 || undefined}
			/>
			<Field.Error errors={toFieldErrors(errors.addressline2)} />
		</Field.Field>
	</div>

	{#if suggestions.length > 0 || suggestionsLoader.loading}
		<div class="flex flex-wrap items-center gap-2" aria-busy={suggestionsLoader.loading}>
			<span class="text-sm text-muted-foreground">{search ? 'Passende Empfänger' : 'Zuletzt verwendet'}</span>
			{#each suggestions as suggestion (describe(suggestion))}
				<button
					type="button"
					class="inline-flex max-w-[240px] items-center gap-1.5 rounded-full border bg-background px-3 py-1 text-sm whitespace-nowrap transition-colors hover:bg-accent hover:text-accent-foreground focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
					title={describe(suggestion)}
					aria-label={`Empfänger ${suggestion.name} übernehmen`}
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
