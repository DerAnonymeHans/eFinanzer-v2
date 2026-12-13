<script lang="ts">
	import { goto } from '$app/navigation';
	import { resolve } from '$app/paths';
	import * as Table from '#lib/components/ui/table/index.js';
	import EmptyState from '#lib/components/EmptyState.svelte';
	import ErrorAlert from '#lib/components/ErrorAlert.svelte';
	import PageSpinner from '#lib/components/PageSpinner.svelte';
	import UserName from '#lib/components/UserName.svelte';
	import { useDataLoader } from '#lib/api/data-loading.svelte.js';
	import { formatDate, formatDateOnly } from '#lib/texts/date-time.js';
	import { formatMoney } from '#lib/texts/money.js';
	import BudgetStateBadge from './BudgetStateBadge.svelte';
	import { fetchFiscalYearBudgets } from './budget-api.js';

	interface Props {
		accountingUnitKey: string;
		fiscalYearKey: string;
		/** Key of the budget that applies today, it is marked */
		currentKey?: string;
	}

	let { accountingUnitKey, fiscalYearKey, currentKey }: Props = $props();

	const budgetsLoader = useDataLoader(fetchFiscalYearBudgets, 'Haushaltspläne konnten nicht geladen werden');

	$effect(() => {
		void budgetsLoader.load(accountingUnitKey, fiscalYearKey);
	});

	/** The budgets of the previous Haushaltsjahr are never shown */
	const budgets = $derived(
		budgetsLoader.value?.fiscalYearKey === fiscalYearKey ? budgetsLoader.value.value : undefined
	);

	const budgetPath = (budgetKey: string) =>
		resolve('/haushalte/[accountingUnitKey]/[fiscalYearKey]/haushaltsplan/[budgetKey]', {
			accountingUnitKey,
			fiscalYearKey,
			budgetKey
		});
</script>

{#if budgetsLoader.error}
	<ErrorAlert message={budgetsLoader.error} onRetry={() => void budgetsLoader.load(accountingUnitKey, fiscalYearKey)} />
{:else if !budgets}
	<PageSpinner />
{:else if budgets.length === 0}
	<EmptyState description="In diesem Haushaltsjahr gibt es noch keine Haushaltspläne" />
{:else}
	<div class="overflow-x-auto rounded-xl bg-card ring-1 ring-foreground/10">
		<Table.Root>
			<Table.Header>
				<Table.Row>
					<Table.Head class="w-28 pl-4">Schlüssel</Table.Head>
					<Table.Head class="min-w-[200px]">Titel</Table.Head>
					<Table.Head class="w-44">Status</Table.Head>
					<Table.Head class="w-28">Gültig ab</Table.Head>
					<Table.Head class="w-36 text-right">Einnahmen</Table.Head>
					<Table.Head class="w-36 text-right">Ausgaben</Table.Head>
					<Table.Head class="w-56 pr-4">Erstellt</Table.Head>
				</Table.Row>
			</Table.Header>
			<Table.Body>
				{#each budgets as budget (budget.key)}
					<!-- The whole row opens the budget, the link makes it reachable by keyboard -->
					<Table.Row class="cursor-pointer" onclick={() => void goto(budgetPath(budget.key))}>
						<Table.Cell class="pl-4">
							<a
								href={budgetPath(budget.key)}
								class="rounded font-mono font-semibold hover:underline focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
								onclick={(event) => event.stopPropagation()}
							>
								{budget.key}
							</a>
						</Table.Cell>
						<Table.Cell>
							{#if budget.title}
								{budget.title}
							{:else}
								<span class="text-muted-foreground">–</span>
							{/if}
						</Table.Cell>
						<Table.Cell>
							<BudgetStateBadge approved={!!budget.approvedAt} current={budget.key === currentKey} />
						</Table.Cell>
						<Table.Cell>{budget.validFrom ? formatDate(budget.validFrom) : '–'}</Table.Cell>
						<Table.Cell class="text-right tabular-nums">{formatMoney(budget.totalIncome)}</Table.Cell>
						<Table.Cell class="text-right tabular-nums">{formatMoney(budget.totalExpenditure)}</Table.Cell>
						<Table.Cell class="pr-4">
							<UserName username={budget.creatorId} />,
							<span class="text-muted-foreground">{formatDateOnly(budget.createdAt)}</span>
						</Table.Cell>
					</Table.Row>
				{/each}
			</Table.Body>
		</Table.Root>
	</div>
{/if}
