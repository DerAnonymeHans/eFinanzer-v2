<script lang="ts" module>
	import type { FiscalYearTotalAmounts, ReceiptPositionState, TotalAmountsByState } from '#lib/api/types.js';

	/**
	 * The cards a tab shows: the money of the bank account and the cash together or the deposit, split into the states,
	 * or the completed money of both, of one of them or of the deposit
	 */
	export type TotalAmountCard =
		| 'moneyByState'
		| 'depositByState'
		| 'completedMoney'
		| 'completedCash'
		| 'completedBank'
		| 'completedDeposit';

	type ByStateCard = Extract<TotalAmountCard, `${string}ByState`>;
	type CompletedCard = Exclude<TotalAmountCard, ByStateCard>;

	const isByStateCard = (card: TotalAmountCard): card is ByStateCard => card.endsWith('ByState');

	function sumByState(...totals: TotalAmountsByState[]): Record<ReceiptPositionState, number> {
		const sum = (key: keyof TotalAmountsByState) => totals.reduce((total, next) => total + Number(next[key]), 0);
		return { Planned: sum('planned'), Payable: sum('payable'), Completed: sum('completed') };
	}

	const byStateCards: Record<
		ByStateCard,
		{ title: string; amounts: (totals: FiscalYearTotalAmounts) => Record<ReceiptPositionState, number> }
	> = {
		moneyByState: {
			title: 'Gesamtstand (Konto + Kasse)',
			amounts: (totals) => sumByState(totals.totalCashAmount, totals.totalBankAmount)
		},
		depositByState: { title: 'Pfandbestand', amounts: (totals) => sumByState(totals.totalDepositAmount) }
	};

	const completedCards: Record<CompletedCard, { title: string; amount: (totals: FiscalYearTotalAmounts) => number }> = {
		completedMoney: {
			title: 'Gesamtstand (Konto + Kasse)',
			amount: (totals) => Number(totals.totalCashAmount.completed) + Number(totals.totalBankAmount.completed)
		},
		completedBank: { title: 'Kontostand', amount: (totals) => Number(totals.totalBankAmount.completed) },
		completedCash: { title: 'Kassenstand', amount: (totals) => Number(totals.totalCashAmount.completed) },
		completedDeposit: { title: 'Pfandbestand', amount: (totals) => Number(totals.totalDepositAmount.completed) }
	};

	/**
	 * Each state includes the positions of the later states, so planned is the sum of all positions. The boxes are
	 * nested in this order to show that.
	 */
	const nestedStates: ReceiptPositionState[] = ['Planned', 'Payable', 'Completed'];

	/** Tinted like the badges of the states */
	const stateBoxClasses: Record<ReceiptPositionState, string> = {
		Planned: 'border-blue-200 bg-blue-50 dark:border-blue-500/30 dark:bg-blue-500/10',
		Payable: 'border-yellow-200 bg-yellow-50 dark:border-yellow-500/30 dark:bg-yellow-500/10',
		Completed: 'border-emerald-200 bg-emerald-50 dark:border-emerald-500/30 dark:bg-emerald-500/10'
	};

	/** Like the balances in the table, only negative amounts are colored */
	function amountColor(amount: number): string | undefined {
		return amount < 0 ? 'text-destructive' : undefined;
	}
</script>

<script lang="ts">
	import * as Card from '#lib/components/ui/card/index.js';
	import { Skeleton } from '#lib/components/ui/skeleton/index.js';
	import ErrorAlert from '#lib/components/ErrorAlert.svelte';
	import ReceiptStateBadge from '#lib/components/receipts/ReceiptStateBadge.svelte';
	import { formatMoney } from '#lib/texts/money.js';
	import HelpHint from "#lib/components/HelpHint.svelte";

	interface Props {
		cards: TotalAmountCard[];
		/** Undefined while loading */
		totals?: FiscalYearTotalAmounts;
		error?: string;
		onRetry: () => void;
	}

	let { cards, totals, error, onRetry }: Props = $props();

	const shownByStateCards = $derived(cards.filter(isByStateCard));
	const shownCompletedCards = $derived(cards.filter((card): card is CompletedCard => !isByStateCard(card)));
</script>

{#snippet amountText(amount: number | undefined)}
	{#if amount === undefined}
		<Skeleton class="h-8 w-32" />
	{:else}
		<span class={['text-2xl font-semibold whitespace-nowrap tabular-nums', amountColor(amount)]}>
			{formatMoney(amount)}
		</span>
	{/if}
{/snippet}

<!-- The box of a state holds the box of the next one, which is a part of it -->
{#snippet stateBox(amounts: Record<ReceiptPositionState, number> | undefined, index: number)}
	{@const state = nestedStates[index]}
	<div
		class={['flex min-w-0 flex-col gap-3 rounded-lg border p-3 sm:flex-row sm:items-center', stateBoxClasses[state]]}
	>
		<div class="flex shrink-0 flex-col items-start gap-1.5">
			<span>
				<ReceiptStateBadge {state} />
				<HelpHint label="Status">
					{#if state === 'Planned'}
						Die Summe aller Positionen, egal welcher Status.
					{:else if state === 'Payable'}
						Die Summe aller Positionen, außer der geplanten. Diese Summe ist in der Regel verbindlich, da bereits Rechnungen für diese Positionen existieren.
					{:else }
						Die Summe aller abgeschlossenen Positionen. Sie entspricht dem derzeitigen Gesamtbestand (Pfandbestand/Kontostand/Kassenstand)
					{/if}
				</HelpHint>
			</span>
			{@render amountText(amounts?.[state])}
		</div>
		{#if index + 1 < nestedStates.length}
			{@render stateBox(amounts, index + 1)}
		{/if}
	</div>
{/snippet}

{#if error}
	<ErrorAlert message={error} {onRetry} />
{:else}
	<!-- Full width on mobile, otherwise only as wide as their boxes, next to each other while there is space -->
	{#if shownByStateCards.length > 0}
		<div class="flex flex-wrap gap-4">
			{#each shownByStateCards as card (card)}
				{@const { title, amounts } = byStateCards[card]}
				<Card.Root size="sm" class="w-full sm:w-fit sm:max-w-full">
					<Card.Header>
						<Card.Description>{title}</Card.Description>
					</Card.Header>
					<Card.Content>
						{@render stateBox(totals ? amounts(totals) : undefined, 0)}
					</Card.Content>
				</Card.Root>
			{/each}
		</div>
	{/if}

	{#if shownCompletedCards.length > 0}
		<div class="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
			{#each shownCompletedCards as card (card)}
				{@const { title, amount } = completedCards[card]}
				<Card.Root size="sm">
					<Card.Header>
						<Card.Description>{title}</Card.Description>
					</Card.Header>
					<Card.Content>
						{@render amountText(totals ? amount(totals) : undefined)}
					</Card.Content>
				</Card.Root>
			{/each}
		</div>
	{/if}
{/if}
