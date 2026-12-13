<script lang="ts" module>
	import type { BudgetColumn } from '#lib/components/budget-table/budget-rows.js';

	/** A read only budget shows what was planned next to what was spent */
	const VIEW_COLUMNS: BudgetColumn[] = [
		'description',
		'expenditureAmount',
		'plannedBalance',
		'payableBalance',
		'completedBalance'
	];
</script>

<script lang="ts">
	import type { Snippet } from 'svelte';
	import * as Card from '#lib/components/ui/card/index.js';
	import UserName from '#lib/components/UserName.svelte';
	import type { Budget, FiscalYear } from '#lib/api/types.js';
	import { formatDate, formatDateTime } from '#lib/texts/date-time.js';
	import { formatMoney } from '#lib/texts/money.js';
	import BudgetStateBadge from './BudgetStateBadge.svelte';
	import BudgetTable from '#lib/components/budget-table/BudgetTable.svelte';
	import CompareBudgetButton from './CompareBudgetButton.svelte';
	import type { BudgetComparisons } from './comparisons.svelte.js';
	import { toTableBudget } from '#lib/components/budget-table/budget-rows.js';

	interface Props {
		budget: Budget;
		accountingUnitKey: string;
		fiscalYearKey: string;
		/** The Haushaltsjahre of the Haushalt, comparisons can be taken from all of them */
		fiscalYears: FiscalYear[];
		comparisons: BudgetComparisons;
		/** The budget applies today */
		current?: boolean;
		/** Buttons in the corner of the summary, e.g. to withdraw the approval */
		actions?: Snippet;
	}

	let { budget, accountingUnitKey, fiscalYearKey, fiscalYears, comparisons, current = false, actions }: Props = $props();

	const name = $derived(budget.title?.trim() || budget.key);
	/** The user can hide the description and the actual amounts while comparing */
	let referenceColumns = $state(VIEW_COLUMNS);
	const reference = $derived(toTableBudget(budget, name, referenceColumns));
	/** The budget itself can't be compared with */
	const excluded = $derived([...comparisons.entries, { fiscalYearKey, key: budget.key }]);
</script>

<div class="flex min-w-0 flex-col gap-4">
	<Card.Root size="sm">
		<Card.Header>
			<Card.Title class="flex flex-wrap items-center gap-2 text-lg">
				{name}
				<span class="rounded-md bg-muted px-1.5 py-0.5 font-mono text-sm font-medium">{budget.key}</span>
				<BudgetStateBadge approved={!!budget.approvedAt} {current} />
			</Card.Title>
			{#if actions}
				<Card.Action>{@render actions()}</Card.Action>
			{/if}
		</Card.Header>
		<Card.Content class="flex flex-col gap-4">
			<dl class="grid gap-x-6 gap-y-3 text-sm sm:grid-cols-2 lg:grid-cols-4">
				<div>
					<dt class="text-muted-foreground">Gültig ab</dt>
					<dd class="font-medium">{budget.validFrom ? formatDate(budget.validFrom) : '–'}</dd>
				</div>
				<div>
					<dt class="text-muted-foreground">Gesamtbetrag</dt>
					<dd class="font-medium tabular-nums">{formatMoney(budget.expectedAmount)}</dd>
				</div>
				<div>
					<dt class="text-muted-foreground">Erstellt</dt>
					<dd class="font-medium">
						<UserName username={budget.creatorId} />, {formatDateTime(budget.createdAt)}
					</dd>
				</div>
				{#if budget.approvedAt}
					<div>
						<dt class="text-muted-foreground">Beschlossen</dt>
						<dd class="font-medium">
							{#if budget.setApprovedBy}<UserName username={budget.setApprovedBy} />,{/if}
							{formatDateTime(budget.approvedAt)}
						</dd>
					</div>
				{/if}
			</dl>
			{#if budget.description}
				<p class="text-sm whitespace-pre-line text-muted-foreground">{budget.description}</p>
			{/if}
		</Card.Content>
	</Card.Root>

	<BudgetTable
		{reference}
		comparisons={comparisons.budgets}
		onRemoveComparison={comparisons.remove}
		onComparisonColumnsChange={comparisons.setColumns}
		onReferenceColumnsChange={(columns) => (referenceColumns = columns)}
	>
		{#snippet sideAction()}
			<CompareBudgetButton
				{accountingUnitKey}
				{fiscalYears}
				initialFiscalYearKey={fiscalYearKey}
				{excluded}
				onAdd={comparisons.add}
			/>
		{/snippet}
	</BudgetTable>
</div>
