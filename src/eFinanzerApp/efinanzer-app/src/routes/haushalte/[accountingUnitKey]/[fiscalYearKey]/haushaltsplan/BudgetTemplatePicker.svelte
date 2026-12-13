<script lang="ts">
	import { untrack } from 'svelte';
	import { toast } from 'svelte-sonner';
	import { Button } from '#lib/components/ui/button/index.js';
	import * as Card from '#lib/components/ui/card/index.js';
	import { Spinner } from '#lib/components/ui/spinner/index.js';
	import apiClient from '#lib/api/client.js';
	import type { Budget, FiscalYear } from '#lib/api/types.js';
	import BudgetPicker from './BudgetPicker.svelte';

	interface Props {
		accountingUnitKey: string;
		/** The Haushaltsjahre the template can be taken from */
		fiscalYears: FiscalYear[];
		/** Selected at first, usually the one of the new budget */
		initialFiscalYearKey: string;
		/** Called with the chosen budget and its Haushaltsjahr */
		onApply: (template: Budget, fiscalYearKey: string) => void;
	}

	let { accountingUnitKey, fiscalYears, initialFiscalYearKey, onApply }: Props = $props();

	let fiscalYearKey = $state(untrack(() => initialFiscalYearKey));
	/** Selected budget with its Haushaltsjahr, so changing the Haushaltsjahr drops the selection */
	let selected = $state<{ fiscalYearKey: string; key: string }>();
	const selectedKey = $derived(selected?.fiscalYearKey === fiscalYearKey ? selected.key : undefined);
	let applying = $state(false);

	function toggle(key: string) {
		selected = selectedKey === key ? undefined : { fiscalYearKey, key };
	}

	async function apply() {
		if (!selectedKey) return;
		const [key, yearKey] = [selectedKey, fiscalYearKey];
		const failureText = 'Vorlage konnte nicht geladen werden';

		applying = true;
		try {
			const { data, response } = await apiClient.GET('/api/manage-budgets/get-budget', {
				params: { query: { accountingUnitKey, fiscalYearKey: yearKey, key } }
			});
			if (response.ok && data) onApply(data, yearKey);
			else if (response.status === 404) toast.error('Der Haushaltsplan existiert nicht mehr');
			else toast.error(`${failureText} (HTTP ${response.status})`);
		} catch {
			toast.error(failureText);
		} finally {
			applying = false;
		}
	}
</script>

<Card.Root size="sm">
	<Card.Header>
		<Card.Title>Vorlage</Card.Title>
		<Card.Description>
			Übernimmt Beschreibung, Gesamtbetrag, Gruppen und Töpfe eines bestehenden Haushaltsplans.
		</Card.Description>
	</Card.Header>
	<Card.Content class="flex flex-col gap-4">
		<BudgetPicker
			id="budget-template-fiscal-year"
			{accountingUnitKey}
			{fiscalYears}
			bind:fiscalYearKey
			{selectedKey}
			onSelect={toggle}
		/>
		<div>
			<Button variant="outline" disabled={!selectedKey || applying} onclick={apply}>
				{#if applying}<Spinner />{/if}
				Als Vorlage nutzen
			</Button>
		</div>
	</Card.Content>
</Card.Root>
