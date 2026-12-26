<script lang="ts" module>
	import type { Budget } from '#lib/api/types.js';
	import { numberedPotCount, sortColumns, type BudgetColumn } from '#lib/components/budget-table/budget-rows.js';

	/**
	 * A read only budget shows what was planned next to what was spent. The approval and capping of the pots only if
	 * the budget uses them.
	 */
	function viewColumns(budget: Budget): BudgetColumn[] {
		const pots = [...budget.incomeGroups, ...budget.expenditureGroups].flatMap((group) => group.pots);
		return sortColumns([
			'description',
			'amount',
			'plannedBalance',
			'payableBalance',
			'bookedBalance',
			...(pots.some((pot) => pot.doReceiptsRequireApproval) ? (['approval'] as const) : []),
			...(pots.some((pot) => pot.cappedByKey) ? (['cappedBy'] as const) : [])
		]);
	}
</script>

<script lang="ts">
	import type { Snippet } from 'svelte';
	import * as Card from '#lib/components/ui/card/index.js';
	import UserName from '#lib/components/UserName.svelte';
	import type { FiscalYear } from '#lib/api/types.js';
	import { formatDate, formatDateTime } from '#lib/texts/date-time.js';
	import { formatMoney } from '#lib/texts/money.js';
	import BudgetStateBadge from './BudgetStateBadge.svelte';
	import BudgetTable from '#lib/components/budget-table/BudgetTable.svelte';
	import CompareBudgetButton from './CompareBudgetButton.svelte';
	import type { BudgetComparisons } from './comparisons.svelte.js';
	import { nonDefaultColumns } from './budget-comparison-url.js';
	import { plannedTotal, toTableBudget } from '#lib/components/budget-table/budget-rows.js';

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
	const defaultColumns = $derived(viewColumns(budget));
	const referenceColumns = $derived(comparisons.referenceColumns ?? defaultColumns);

	function setReferenceColumns(columns: BudgetColumn[]) {
		comparisons.referenceColumns = nonDefaultColumns(columns, defaultColumns);
	}
	const income = $derived(toTableBudget(budget, 'income', name, referenceColumns));
	const expenditure = $derived(toTableBudget(budget, 'expenditure', name, referenceColumns));
	const totalIncome = $derived(plannedTotal(budget, 'income'));
	const totalExpenditure = $derived(plannedTotal(budget, 'expenditure'));
	/** The budget itself can't be compared with */
	const excluded = $derived([...comparisons.entries, { fiscalYearKey, key: budget.key }]);
</script>

<!-- Shown at the side of both tables, a compared budget is always added to both -->
{#snippet compareButton()}
	<CompareBudgetButton
		{accountingUnitKey}
		{fiscalYears}
		initialFiscalYearKey={fiscalYearKey}
		{excluded}
		onAdd={comparisons.add}
	/>
{/snippet}

<div class="flex min-w-0 flex-col gap-6">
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
				{#if budget.approvedAt}
					<div>
						<dt class="text-muted-foreground">Beschlossen</dt>
						<dd class="font-medium">
							{#if budget.setApprovedBy}<UserName username={budget.setApprovedBy} />,{/if}
							{formatDateTime(budget.approvedAt)}
						</dd>
						{#if budget.approvalComment}
							<dd class="mt-0.5 whitespace-pre-line text-muted-foreground">{budget.approvalComment}</dd>
						{/if}
					</div>
				{/if}
				<!-- Income and expenditure of an approved budget are equal, only a draft can differ -->
				{#if totalIncome === totalExpenditure}
					<div>
						<dt class="text-muted-foreground">Größe</dt>
						<dd class="font-medium tabular-nums">{formatMoney(totalIncome)}</dd>
					</div>
				{:else}
					<div>
						<dt class="text-muted-foreground">Einnahmen</dt>
						<dd class="font-medium tabular-nums">{formatMoney(totalIncome)}</dd>
					</div>
					<div>
						<dt class="text-muted-foreground">Ausgaben</dt>
						<dd class="font-medium tabular-nums">{formatMoney(totalExpenditure)}</dd>
					</div>
				{/if}
				<div>
					<dt class="text-muted-foreground">Erstellt</dt>
					<dd class="font-medium">
						<UserName username={budget.creatorId} />, {formatDateTime(budget.createdAt)}
					</dd>
				</div>
			</dl>
			{#if budget.description}
				<p class="text-sm whitespace-pre-line text-muted-foreground">{budget.description}</p>
			{/if}
		</Card.Content>
	</Card.Root>

	<section class="flex flex-col gap-3" aria-labelledby="budget-income-heading">
		<h2 id="budget-income-heading" class="text-lg font-semibold">Einnahmen</h2>
		<BudgetTable
			side="income"
			reference={income}
			comparisons={comparisons.budgets('income')}
			onRemoveComparison={comparisons.remove}
			onComparisonColumnsChange={comparisons.setColumns}
			onReferenceColumnsChange={setReferenceColumns}
			sideAction={compareButton}
		/>
	</section>

	<section class="flex flex-col gap-3" aria-labelledby="budget-expenditure-heading">
		<h2 id="budget-expenditure-heading" class="text-lg font-semibold">Ausgaben</h2>
		<BudgetTable
			side="expenditure"
			reference={expenditure}
			potNumberOffset={numberedPotCount(income.groups)}
			comparisons={comparisons.budgets('expenditure')}
			onRemoveComparison={comparisons.remove}
			onComparisonColumnsChange={comparisons.setColumns}
			onReferenceColumnsChange={setReferenceColumns}
			sideAction={compareButton}
		/>
	</section>
</div>
