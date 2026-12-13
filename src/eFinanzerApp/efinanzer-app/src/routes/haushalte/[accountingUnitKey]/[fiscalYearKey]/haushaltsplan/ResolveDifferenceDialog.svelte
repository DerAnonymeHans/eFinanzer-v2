<script lang="ts">
	import { Button } from '#lib/components/ui/button/index.js';
	import * as Dialog from '#lib/components/ui/dialog/index.js';
	import * as Field from '#lib/components/ui/field/index.js';
	import * as Select from '#lib/components/ui/select/index.js';
	import { amountOf, type BudgetGroupRow, type BudgetPotRow } from '#lib/components/budget-table/budget-rows.js';
	import { formatPot } from '#lib/texts/budget-pots.js';
	import { formatAmountInput, formatMoney, formatMoneyDifference } from '#lib/texts/money.js';

	interface Props {
		open: boolean;
		/** The groups of both sides, the amount of the chosen pot is changed in place */
		incomeGroups: BudgetGroupRow[];
		expenditureGroups: BudgetGroupRow[];
		/** Income minus expenditure, the chosen pot takes it up */
		balance: number;
	}

	let { open = $bindable(), incomeGroups, expenditureGroups, balance }: Props = $props();

	/** Row key of the chosen pot, empty while none is chosen */
	let potRowKey = $state('');

	// Every time the dialog opens the pot is chosen anew
	$effect(() => {
		if (open) potRowKey = '';
	});

	const sides = $derived([
		{ heading: 'Einnahmen', income: true, pots: incomeGroups.flatMap((group) => group.pots) },
		{ heading: 'Ausgaben', income: false, pots: expenditureGroups.flatMap((group) => group.pots) }
	]);

	/** Pots are named by key and name, new ones may have neither yet */
	function potLabel(pot: BudgetPotRow): string {
		const key = pot.key.trim();
		const name = pot.name.trim();
		if (key) return formatPot({ key, name });
		return name || 'Topf ohne Schlüssel';
	}

	const chosen = $derived.by(() => {
		for (const side of sides) {
			const pot = side.pots.find((other) => String(other.rowKey) === potRowKey);
			if (!pot) continue;
			const amount = amountOf(pot.amount);
			// Less income or more expenditure takes up a surplus of income, in cents to avoid rounding errors
			const cents = Math.round(amount * 100) + (side.income ? -1 : 1) * Math.round(balance * 100);
			return { pot, amount, newAmount: cents / 100 };
		}
		return undefined;
	});

	function apply() {
		if (!chosen) return;
		chosen.pot.amount = formatAmountInput(chosen.newAmount);
		open = false;
	}
</script>

<Dialog.Root bind:open>
	<Dialog.Content>
		<Dialog.Header>
			<Dialog.Title>Differenz lösen</Dialog.Title>
			<Dialog.Description>
				Die Einnahmen und Ausgaben unterscheiden sich um {formatMoneyDifference(balance)}. Der Betrag des gewählten
				Topfs wird so angepasst, dass beide gleich hoch sind.
			</Dialog.Description>
		</Dialog.Header>

		<Field.Field>
			<Field.Label for="resolve-difference-pot">Topf</Field.Label>
			<Select.Root type="single" bind:value={potRowKey}>
				<Select.Trigger id="resolve-difference-pot" class="w-full">
					{#if chosen}
						<span class="truncate">{potLabel(chosen.pot)}</span>
					{:else}
						<span class="text-muted-foreground">Topf wählen</span>
					{/if}
				</Select.Trigger>
				<Select.Content preventScroll={false}>
					{#each sides as side (side.heading)}
						{#if side.pots.length > 0}
							<Select.Group>
								<Select.GroupHeading>{side.heading}</Select.GroupHeading>
								{#each side.pots as pot (pot.rowKey)}
									<Select.Item value={String(pot.rowKey)} label={potLabel(pot)} />
								{/each}
							</Select.Group>
						{/if}
					{/each}
				</Select.Content>
			</Select.Root>
			{#if chosen}
				<Field.Description>
					Neuer Betrag: <span class="font-medium tabular-nums">{formatMoney(chosen.newAmount)}</span>
					(bisher <span class="tabular-nums">{formatMoney(chosen.amount)}</span>)
				</Field.Description>
			{/if}
		</Field.Field>

		<Dialog.Footer>
			<Dialog.Close>
				{#snippet child({ props })}
					<Button {...props} variant="outline">Abbrechen</Button>
				{/snippet}
			</Dialog.Close>
			<Button disabled={!chosen} onclick={apply}>Betrag anpassen</Button>
		</Dialog.Footer>
	</Dialog.Content>
</Dialog.Root>
