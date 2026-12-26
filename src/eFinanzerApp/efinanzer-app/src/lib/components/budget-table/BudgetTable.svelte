<script lang="ts" module>
	import {
		BUDGET_COLUMN_ORDER,
		type BalancesByState,
		type BudgetColumn,
		type BudgetSide
	} from './budget-rows.js';

	/** The width of the description is chosen by the user, see descriptionWidth */
	const columnWidths: Record<BudgetColumn, string> = {
		description: '',
		approval: 'w-28',
		cappedBy: 'w-40',
		amount: 'w-36',
		difference: 'w-44',
		plannedBalance: 'w-40',
		payableBalance: 'w-40',
		bookedBalance: 'w-40'
	};

	/** The columns a compared budget can show, the difference only makes sense for them */
	const COMPARISON_COLUMN_OPTIONS = BUDGET_COLUMN_ORDER;
	/** The reference always shows its planned amounts, the difference of the others refers to them */
	const REFERENCE_COLUMN_OPTIONS = BUDGET_COLUMN_ORDER.filter((column) => column !== 'difference');

	/** Columns showing a setting of the pot, they have no sum in group rows and the footer */
	const isSettingColumn = (column: BudgetColumn): column is 'description' | 'approval' | 'cappedBy' =>
		column === 'description' || column === 'approval' || column === 'cappedBy';
	const REFERENCE_FIXED_COLUMNS: BudgetColumn[] = ['amount'];

	/** Texts naming the pots of a side. The groups are named the same in both tables. */
	const sideTexts: Record<
		BudgetSide,
		{ pot: string; empty: string; difference: string }
	> = {
		income: {
			pot: 'Einnahme',
			empty: 'Noch keine Einnahmen',
			difference: 'Einnahmen des Referenzplans minus die dieses Plans'
		},
		expenditure: {
			pot: 'Ausgabe',
			empty: 'Noch keine Ausgaben',
			difference: 'Ausgaben des Referenzplans minus die dieses Plans'
		}
	};

	type AmountColumn = Exclude<BudgetColumn, 'description' | 'approval' | 'cappedBy' | 'difference'>;
	type BalanceColumn = Exclude<AmountColumn, 'amount'>;

	const balanceStates: Record<BalanceColumn, keyof BalancesByState> = {
		plannedBalance: 'planned',
		payableBalance: 'payable',
		bookedBalance: 'booked'
	};

	/** Height of the sticky top bar of the AppLayout on mobile (h-14) */
	const MOBILE_TOP_BAR_HEIGHT = 56;
</script>

<script lang="ts">
	import type { Snippet } from 'svelte';
	import LockIcon from '@lucide/svelte/icons/lock';
	import PlusIcon from '@lucide/svelte/icons/plus';
	import Trash2Icon from '@lucide/svelte/icons/trash-2';
	import XIcon from '@lucide/svelte/icons/x';
	import { Button } from '#lib/components/ui/button/index.js';
	import { Checkbox } from '#lib/components/ui/checkbox/index.js';
	import { Input } from '#lib/components/ui/input/index.js';
	import BudgetPotSelect, { type SelectablePotGroup } from '#lib/components/BudgetPotSelect.svelte';
	import * as InputGroup from '#lib/components/ui/input-group/index.js';
	import * as Table from '#lib/components/ui/table/index.js';
	import { amountColor } from '#lib/components/amount-color.js';
	import ReceiptTypeBadge from '#lib/components/receipts/ReceiptTypeBadge.svelte';
	import { fixedPotReceiptType, formatPotKey, isFixedIncomePot } from '#lib/texts/budget-pots.js';
	import { stickyTableHeader } from '#lib/attachments/sticky-table-header.js';
	import { mobile } from '#lib/reactivity/is-mobile.svelte.js';
	import { formatMoney, formatMoneyDifference, formatPercentDifference, parseAmount } from '#lib/texts/money.js';
	import { cn } from '#lib/type-utils.js';
	import {
		amountOf,
		buildLayout,
		columnsOfSide,
		createGroupRow,
		createPotRow,
		isDefaultGroupAt,
		markKeyManual,
		potsByKey,
		updateSuggestedKey,
		type BudgetGroupRow,
		type BudgetPotRow,
		type BudgetTableBudget,
		type LayoutGroup,
		type LayoutRow
	} from './budget-rows.js';
	import { GROUP_KEY_MAX_LENGTH, POT_KEY_MAX_LENGTH, type BudgetTableErrors } from './budget-table-errors.js';
	import { GROUP_KEY_PREFIX, POT_KEY_PREFIX } from './key-suggestion.js';
	import ColumnPicker from './ColumnPicker.svelte';
	import BudgetColumnHeader from './BudgetColumnHeader.svelte';
	import ColumnResizeHandle from './ColumnResizeHandle.svelte';
	import {
		DESCRIPTION_WIDTH_DEFAULT,
		DESCRIPTION_WIDTH_MAX,
		DESCRIPTION_WIDTH_MIN,
		descriptionWidth,
		setDescriptionWidth
	} from './description-width.svelte.js';

	interface Props {
		/** The side of the budgets the table shows */
		side: BudgetSide;
		/** The budget the others are compared to, its groups are changed in place while editable */
		reference: BudgetTableBudget;
		/** Budgets shown next to the reference, read only */
		comparisons?: BudgetTableBudget[];
		/** Shows inputs to change, add and remove the groups and pots of the reference */
		editable?: boolean;
		/** Errors of the groups and pots of the reference while editable */
		errors?: BudgetTableErrors;
		/** Shown along the right edge of the table, e.g. a button to add a budget to compare with */
		sideAction?: Snippet;
		/** Shows a button to remove a compared budget, called with its index in the comparisons */
		onRemoveComparison?: (index: number) => void;
		/** Shows a button to choose the columns of a compared budget, called with its index and the new columns */
		onComparisonColumnsChange?: (index: number, columns: BudgetColumn[]) => void;
		/** Shows a button to choose the columns of the reference */
		onReferenceColumnsChange?: (columns: BudgetColumn[]) => void;
		/**
		 * Numbers of the pots before this side, see potNumbers. The expenditure side continues the numbers of the income
		 * side, so a pot has the same number as when choosing it for a receipt.
		 */
		potNumberOffset?: number;
	}

	let {
		side,
		reference = $bindable(),
		comparisons = [],
		editable = false,
		errors,
		sideAction,
		onRemoveComparison,
		onComparisonColumnsChange,
		onReferenceColumnsChange,
		potNumberOffset = 0
	}: Props = $props();

	const texts = $derived(sideTexts[side]);

	/** The last column holds the buttons to remove groups and pots */
	const showActions = $derived(editable);

	/** The groups stay the same objects, so the reference is still edited in place */
	const budgets = $derived(
		[reference, ...comparisons].map((budget) => ({ ...budget, columns: columnsOfSide(budget.columns, side) }))
	);
	const columnOptions = (options: BudgetColumn[]) => columnsOfSide(options, side);

	/**
	 * Running numbers of the pots of the reference, shown in front of their keys and searchable when choosing a pot. The
	 * fixed income pots have none, like when choosing the pot of a receipt.
	 */
	const potNumbers = $derived(
		new Map(
			reference.groups
				.flatMap((group) => group.pots)
				.filter((pot) => !isFixedIncomePot(pot.key.trim()))
				.map((pot, index) => [pot, potNumberOffset + index + 1])
		)
	);
	const potNumbersByKey = $derived(new Map([...potNumbers].map(([pot, number]) => [pot.key.trim(), number])));

	/** The expenditure pots of the reference that can cap the given pot, by their groups: all others with a key */
	function cappingPotGroups(pot: BudgetPotRow): SelectablePotGroup[] {
		return reference.groups.map((group, index) => ({
			id: String(group.rowKey),
			// Without other groups, the pots need no heading
			heading: !isDefaultGroupAt(reference.groups, index)
				? group.name.trim() || `${GROUP_KEY_PREFIX}${group.key.trim()}`
				: reference.groups.length > 1
					? 'Ohne Gruppe'
					: undefined,
			pots: group.pots
				.filter((other) => other !== pot && other.key.trim() !== '')
				.map((other) => ({ key: other.key.trim(), name: other.name }))
		}));
	}
	const comparisonPots = $derived(comparisons.map((budget) => potsByKey(budget.groups)));
	const comparisonGroups = $derived(
		comparisons.map((budget) => new Map(budget.groups.map((group) => [group.key, group])))
	);
	const layout = $derived(
		buildLayout(
			reference.groups,
			comparisons.map((budget) => budget.groups),
			editable
		)
	);
	const columnCount = $derived(
		2 + budgets.reduce((count, budget) => count + budget.columns.length, 0) + (showActions ? 1 : 0)
	);
	const rowCount = $derived(
		layout.grouped ? layout.groups.reduce((count, group) => count + group.rows.length, 0) : layout.rows.length
	);

	/** The pot of the row in the budget at the index, undefined if the budget does not have it */
	function potOf(budgetIndex: number, row: LayoutRow): BudgetPotRow | undefined {
		return budgetIndex === 0 ? row.referencePot : comparisonPots[budgetIndex - 1].get(row.potKey);
	}

	/** The group in the budget at the index, undefined if the budget does not have it */
	function groupOf(budgetIndex: number, group: LayoutGroup): BudgetGroupRow | undefined {
		return budgetIndex === 0 ? group.referenceGroup : comparisonGroups[budgetIndex - 1].get(group.key);
	}

	/**
	 * The actual amount of a balance, with the sign of the planned amounts of the side: money received is positive for
	 * income, money spent is positive for expenditures. The API counts money spent negative, like the receipts. 0 stays 0
	 * instead of becoming -0, shown as "-0,00 €".
	 */
	const actualAmount = (balance: number | undefined) => (balance ? (side === 'income' ? balance : -balance) : 0);

	function value(budget: BudgetTableBudget, pot: BudgetPotRow, column: AmountColumn): number {
		if (column === 'amount') return amountOf(pot.amount);
		return actualAmount(budget.balances[pot.key.trim()]?.[balanceStates[column]]);
	}

	/** The balance of the pot without the capping, if the capping changed it */
	function valueWithoutCapping(budget: BudgetTableBudget, pot: BudgetPotRow, column: AmountColumn): number | undefined {
		if (column === 'amount') return undefined;
		const balances = budget.balances[pot.key.trim()];
		if (!balances) return undefined;
		const state = balanceStates[column];
		return balances.withoutCapping[state] === balances[state] ? undefined : actualAmount(balances.withoutCapping[state]);
	}

	/** The sum of the pots of the group the budget has, undefined if it has none of them */
	function groupSum(budgetIndex: number, group: LayoutGroup, column: AmountColumn): number | undefined {
		const pots = group.rows.map((row) => potOf(budgetIndex, row)).filter((pot) => pot !== undefined);
		if (pots.length === 0) return undefined;
		return pots.reduce((sum, pot) => sum + value(budgets[budgetIndex], pot, column), 0);
	}

	/** The sum of all pots of the budget */
	function totalSum(budgetIndex: number, column: AmountColumn): number {
		const budget = budgets[budgetIndex];
		return budget.groups
			.flatMap((group) => group.pots)
			.reduce((sum, pot) => sum + value(budget, pot, column), 0);
	}

	/**
	 * Whether the actual amount is worse than planned: more was spent, or less was received. In cents, to avoid
	 * rounding errors.
	 */
	function missesPlan(actual: number, planned: number): boolean {
		const [actualCents, plannedCents] = [Math.round(actual * 100), Math.round(planned * 100)];
		return side === 'income' ? actualCents < plannedCents : actualCents > plannedCents;
	}

	/** Key and name come from the reference, or from the first compared budget having the pot */
	function displayPot(row: LayoutRow): BudgetPotRow | undefined {
		return row.referencePot ?? comparisonPots.map((pots) => pots.get(row.potKey)).find((pot) => pot !== undefined);
	}

	/** Number of the group in labels, counting only the groups with a group row */
	function groupNumber(group: LayoutGroup): number {
		return layout.grouped ? layout.groups.filter((other) => !other.isDefault).indexOf(group) + 1 : 0;
	}

	function potLabel(group: LayoutGroup | undefined, potIndex: number): string {
		return group && !group.isDefault
			? `${texts.pot} ${potIndex + 1} der Gruppe ${groupNumber(group)}`
			: `${texts.pot} ${potIndex + 1}`;
	}

	function removeGroup(group: BudgetGroupRow) {
		reference.groups = reference.groups.filter((other) => other.rowKey !== group.rowKey);
	}

	function removePot(group: BudgetGroupRow, pot: BudgetPotRow) {
		group.pots = group.pots.filter((other) => other.rowKey !== pot.rowKey);
	}

	/** Columns of a budget start with a line, separating them from the previous budget */
	const startClass = (budgetIndex: number, columnIndex: number) =>
		columnIndex === 0 && budgetIndex > 0 ? budgetStartClass : '';

	// Compact, so many pots fit on a page
	const cellClass = 'py-0.5';
	/** Cells with an input have no padding, the input fills the whole cell */
	const inputCellClass = 'relative h-6 p-0';
	/**
	 * While editing, the lines of the table separate the cells like in a spreadsheet. The inputs fill their cell and
	 * only show their border on hover, focus and errors. They reach 1px beyond the cell, so their border lies exactly on
	 * the lines of the cell; the background stays inside the border so it does not cover the lines. The focus and error
	 * rings are inside, the neighboring cells would cover them outside. The padding keeps the text in line with the text
	 * of the cells without input.
	 */
	const cellInputClass =
		'absolute -top-px -left-px h-[calc(100%+2px)] w-[calc(100%+2px)] rounded-none bg-clip-padding px-2 border-transparent shadow-none ring-inset hover:border-input focus-visible:ring-2 aria-invalid:ring-2 dark:bg-transparent';
	const cellInputGroupClass =
		'absolute -inset-px h-auto w-auto rounded-none border-transparent bg-clip-padding shadow-none ring-inset hover:border-input has-[[data-slot=input-group-control]:focus-visible]:ring-2 has-[[data-slot][aria-invalid=true]]:ring-2 dark:bg-transparent';
	/** Separates the columns of all rows, a cell spanning the whole row has none */
	const columnLinesClass = '[&_tr>td:not(:first-child)]:border-l';

	/**
	 * Lines of the header cells. Not borders: the table draws those and they stay in place while the sticky header is
	 * moved, so they are drawn by the cells themselves
	 */
	const headLineClass = 'relative before:absolute before:inset-y-0 before:left-0 before:w-px before:bg-border';
	const headBudgetStartClass =
		'relative before:absolute before:inset-y-0 before:left-0 before:w-0.5 before:bg-foreground/25';

	/** The line in front of a header cell: thicker for the first column of a compared budget, thin between columns while editing */
	function headStartClass(budgetIndex: number, columnIndex: number): string {
		if (columnIndex === 0 && budgetIndex > 0) return headBudgetStartClass;
		return editable ? headLineClass : '';
	}
	const amountCellClass = 'py-0.5 text-right tabular-nums whitespace-nowrap';
	/** Thicker and darker than the lines between the columns, important to win against them while editing */
	const budgetStartClass = 'border-l-2! border-l-foreground/25!';
	/** Cells of a budget that does not have the pot or group */
	const missingClass = 'bg-muted/60 text-muted-foreground';
	const removeButtonClass = 'text-destructive hover:bg-destructive/10 hover:text-destructive';
</script>

{#snippet referenceColumnPicker()}
	{#if onReferenceColumnsChange}
		<ColumnPicker
			id={`budget-columns-${side}-reference`}
			label={reference.label}
			columns={reference.columns}
			{side}
			options={columnOptions(REFERENCE_COLUMN_OPTIONS)}
			fixed={REFERENCE_FIXED_COLUMNS}
			onChange={onReferenceColumnsChange}
		/>
	{/if}
{/snippet}

<!-- Red for actual amounts above the planned expenditure or below the planned income -->
{#snippet amount(amountValue: number, overspent: boolean, className: string, withoutCapping?: number)}
	<Table.Cell class={cn(amountCellClass, overspent && 'text-destructive', className)}>
		{#if withoutCapping === undefined}
			{formatMoney(amountValue)}
		{:else}
			<!-- The capping moved overspend to or from the pot, the dotted line hints at the tooltip -->
			<span
				class="cursor-help underline decoration-dotted underline-offset-2"
				title={`Mit Deckelung, ohne: ${formatMoney(withoutCapping)}`}
			>
				{formatMoney(amountValue)}
			</span>
		{/if}
	</Table.Cell>
{/snippet}

{#snippet approvalCell(pot: BudgetPotRow, editableCell: boolean, label: string, className: string)}
	<Table.Cell class={cn(cellClass, className)}>
		<!-- The checkbox is a flex box, text-center does not center it -->
		<div class="flex justify-center">
			{#if editableCell}
				<Checkbox
					bind:checked={pot.doReceiptsRequireApproval}
					aria-label={`Sperrvermerk für ${label}`}
					title="Abrechnungen dieses Topfes müssen freigegeben werden"
				/>
			{:else if pot.doReceiptsRequireApproval}
				<span class="inline-flex text-muted-foreground" title="Abrechnungen dieses Topfes müssen freigegeben werden">
					<LockIcon class="size-4" aria-hidden="true" />
					<span class="sr-only">Sperrvermerk</span>
				</span>
			{/if}
		</div>
	</Table.Cell>
{/snippet}

{#snippet cappedByCell(pot: BudgetPotRow, editableCell: boolean, label: string, error: string | undefined, className: string)}
	{#if editableCell}
		<Table.Cell class={cn(cellClass, inputCellClass, className)}>
			<BudgetPotSelect
				value={pot.cappedByKey ?? ''}
				groups={cappingPotGroups(pot)}
				indexByKey={potNumbersByKey}
				noneLabel="Nicht gedeckelt"
				placeholder="–"
				keyOnly
				invalid={!!error}
				title={error}
				aria-label={`Gedeckelt durch, ${label}`}
				class={cn(cellInputClass, 'h-[calc(100%+2px)]')}
				onChange={(key) => (pot.cappedByKey = key || null)}
			/>
		</Table.Cell>
	{:else}
		<Table.Cell class={cn(cellClass, className)}>
			{#if pot.cappedByKey}
				<span class="font-mono">{formatPotKey(pot.cappedByKey)}</span>
			{/if}
		</Table.Cell>
	{/if}
{/snippet}

{#snippet missingCell(className: string)}
	<Table.Cell class={cn(amountCellClass, missingClass, className)}>
		<span class="sr-only">nicht enthalten</span>
	</Table.Cell>
{/snippet}

{#snippet emptyCell(className: string)}
	<Table.Cell class={cn(cellClass, className)}></Table.Cell>
{/snippet}

<!-- How much the reference differs from the compared budget, relative to the compared budget -->
{#snippet difference(referenceAmount: number, comparedAmount: number, className: string)}
	{@const diff = referenceAmount - comparedAmount}
	<Table.Cell class={cn(amountCellClass, amountColor(diff), className)}>
		{formatMoneyDifference(diff)}
		<span class="ml-1 text-xs opacity-75">
			({comparedAmount === 0 ? '–' : formatPercentDifference(diff / comparedAmount)})
		</span>
	</Table.Cell>
{/snippet}

{#snippet descriptionText(description: string | null | undefined, className: string)}
	<Table.Cell class={cn(cellClass, className)}>
		<!-- Cut off at the width of the column, the full text is in the tooltip -->
		<span
			class="block truncate text-muted-foreground"
			style:max-width={`${descriptionWidth.current}px`}
			title={description ?? undefined}
		>
			{description}
		</span>
	</Table.Cell>
{/snippet}

{#snippet descriptionInput(row: BudgetGroupRow | BudgetPotRow, label: string, className: string)}
	<Table.Cell class={cn(cellClass, inputCellClass, className)}>
		<Input
			bind:value={() => row.description ?? '', (text) => (row.description = text.trim() ? text : null)}
			class={cellInputClass}
			aria-label={label}
			title={row.description ?? undefined}
		/>
	</Table.Cell>
{/snippet}

{#snippet removeButton(label: string, title: string, onclick: () => void)}
	<Button variant="ghost" size="icon-xs" class={removeButtonClass} aria-label={label} {title} {onclick}>
		<Trash2Icon />
	</Button>
{/snippet}

<!-- Fixed width, so the keys of one- and two-digit numbers line up -->
{#snippet potNumber(number: number | undefined)}
	<span class="mr-1 inline-block w-5 text-right font-sans text-xs text-muted-foreground tabular-nums">
		{#if number !== undefined}{number}.{/if}
	</span>
{/snippet}

<!-- The prefix is only shown, it is not part of the key -->
{#snippet keyInput(
	row: BudgetGroupRow | BudgetPotRow,
	prefix: string,
	maxlength: number,
	label: string,
	error: string | undefined,
	className: string,
	number?: number
)}
	{@const locked = 'keyLocked' in row && row.keyLocked}
	<InputGroup.Root class={cn(cellInputGroupClass, locked && 'bg-muted', className)}>
		<InputGroup.Addon class="pr-0 font-mono">
			{#if number !== undefined}{@render potNumber(number)}{/if}<span>{prefix}</span>
		</InputGroup.Addon>
		<InputGroup.Input
			bind:value={row.key}
			oninput={() => markKeyManual(row)}
			readonly={locked}
			class="pl-0! font-mono"
			{maxlength}
			aria-label={label}
			aria-invalid={!!error || undefined}
			title={locked ? 'Der Schlüssel eines bestehenden Topfs kann nicht geändert werden' : error}
		/>
	</InputGroup.Root>
{/snippet}

{#snippet potRow(row: LayoutRow, label: string, referenceGroup: BudgetGroupRow | undefined)}
	{@const shown = displayPot(row)}
	{@const potErrors = row.referencePot ? errors?.pots[row.referencePot.rowKey] : undefined}
	<Table.Row class={editable ? 'hover:bg-transparent' : undefined}>
		<!-- The fixed income pots are shown as the type of the receipts booked on them, their keys can't be changed -->
		{@const fixedType = shown ? fixedPotReceiptType(shown.key) : undefined}
		<Table.Cell class={cn(cellClass, editable && row.referencePot && !fixedType ? inputCellClass : 'pl-4')}>
			{#if fixedType && shown}
				<span title={`${POT_KEY_PREFIX}${shown.key}`}><ReceiptTypeBadge type={fixedType} /></span>
			{:else if editable && row.referencePot}
				{@render keyInput(
					row.referencePot,
					POT_KEY_PREFIX,
					POT_KEY_MAX_LENGTH,
					`Schlüssel von ${label}`,
					potErrors?.key,
					'',
					potNumbers.get(row.referencePot)
				)}
			{:else if shown}
				<!-- Pots only the compared budgets have get no number, an empty one keeps the keys in line -->
				<span class="font-mono whitespace-nowrap">
					{@render potNumber(row.referencePot && potNumbers.get(row.referencePot))}{POT_KEY_PREFIX}{shown.key}
				</span>
			{/if}
		</Table.Cell>
		<Table.Cell class={cn(cellClass, editable && row.referencePot && inputCellClass)}>
			{#if editable && row.referencePot}
				{@const referencePot = row.referencePot}
				<Input
					bind:value={referencePot.name}
					oninput={() => updateSuggestedKey(referencePot)}
					class={cellInputClass}
					aria-label={`Name von ${label}`}
					aria-invalid={!!potErrors?.name || undefined}
					title={potErrors?.name}
				/>
			{:else}
				{shown?.name}
			{/if}
		</Table.Cell>
		{#each budgets as budget, budgetIndex (budgetIndex)}
			{@const pot = potOf(budgetIndex, row)}
			{#each budget.columns as column, columnIndex (column)}
				{@const start = startClass(budgetIndex, columnIndex)}
				{#if !pot}
					{@render missingCell(start)}
				{:else if column === 'description'}
					{#if editable && budgetIndex === 0}
						{@render descriptionInput(pot, `Beschreibung von ${label}`, start)}
					{:else}
						{@render descriptionText(pot.description, start)}
					{/if}
				{:else if column === 'approval'}
					{@render approvalCell(pot, editable && budgetIndex === 0, label, start)}
				{:else if column === 'cappedBy'}
					{@render cappedByCell(pot, editable && budgetIndex === 0, label, potErrors?.cappedBy, start)}
				{:else if column === 'difference'}
					{#if budgetIndex === 0}
						{@render emptyCell(start)}
					{:else}
						<!-- A pot the reference does not have counts as 0 there -->
						{@const referenceAmount = row.referencePot ? amountOf(row.referencePot.amount) : 0}
						{@render difference(referenceAmount, amountOf(pot.amount), start)}
					{/if}
				{:else if editable && budgetIndex === 0 && column === 'amount'}
					{@const error =
						potErrors?.amount ??
						(pot.amount.trim() && parseAmount(pot.amount) === undefined ? 'Ungültiger Betrag' : undefined)}
					<Table.Cell class={cn(amountCellClass, inputCellClass, start)}>
						<Input
							bind:value={pot.amount}
							class={cn(cellInputClass, 'text-right tabular-nums')}
							inputmode="decimal"
							placeholder="0,00"
							aria-label={`Betrag von ${label}`}
							aria-invalid={!!error || undefined}
							title={error}
						/>
					</Table.Cell>
				{:else}
					{@const amountValue = value(budget, pot, column)}
					{@const overspent = column !== 'amount' && missesPlan(amountValue, amountOf(pot.amount))}
					{@render amount(amountValue, overspent, start, valueWithoutCapping(budget, pot, column))}
				{/if}
			{/each}
		{/each}
		{#if showActions}
			<Table.Cell class={cn(cellClass, 'py-0 pr-3 text-right')}>
				<!-- The fixed income pots are part of every budget -->
				{#if editable && row.referencePot && referenceGroup && !row.referencePot.fixed}
					{@const referencePot = row.referencePot}
					{@render removeButton(`${label} entfernen`, `${texts.pot} entfernen`, () => removePot(referenceGroup, referencePot))}
				{/if}
			</Table.Cell>
		{/if}
	</Table.Row>
{/snippet}

{#snippet groupRow(group: LayoutGroup)}
	{@const referenceGroup = group.referenceGroup}
	{@const groupErrors = referenceGroup ? errors?.groups[referenceGroup.rowKey] : undefined}
	{@const number = groupNumber(group)}
	<Table.Row class="bg-muted font-semibold hover:bg-muted">
		<Table.Cell class={cn(cellClass, editable && referenceGroup ? inputCellClass : 'pl-4')}>
			{#if editable && referenceGroup}
				{@render keyInput(
					referenceGroup,
					GROUP_KEY_PREFIX,
					GROUP_KEY_MAX_LENGTH,
					`Schlüssel der Gruppe ${number}`,
					groupErrors?.key,
					''
				)}
			{:else if group.key}
				<span class="font-mono">{GROUP_KEY_PREFIX}{group.key}</span>
			{/if}
		</Table.Cell>
		<Table.Cell class={cn(cellClass, editable && referenceGroup && inputCellClass)}>
			{#if editable && referenceGroup}
				<Input
					bind:value={referenceGroup.name}
					oninput={() => updateSuggestedKey(referenceGroup)}
					class={cellInputClass}
					placeholder="Name der Gruppe"
					aria-label={`Name der Gruppe ${number}`}
					aria-invalid={!!groupErrors?.name || undefined}
					title={groupErrors?.name}
				/>
			{:else if group.name}
				{group.name}
			{:else}
				<span class="text-muted-foreground">Ohne Name</span>
			{/if}
		</Table.Cell>
		{#each budgets as budget, budgetIndex (budgetIndex)}
			{#each budget.columns as column, columnIndex (column)}
				{@const start = startClass(budgetIndex, columnIndex)}
				{@const budgetGroup = groupOf(budgetIndex, group)}
				{@const planned = groupSum(budgetIndex, group, 'amount')}
				{#if column === 'description'}
					{#if editable && budgetIndex === 0 && referenceGroup}
						{@render descriptionInput(referenceGroup, `Beschreibung der Gruppe ${number}`, start)}
					{:else if budgetGroup}
						{@render descriptionText(budgetGroup.description, cn(start, 'font-normal'))}
					{:else}
						{@render missingCell(cn(start, 'bg-foreground/5'))}
					{/if}
				{:else if isSettingColumn(column)}
					{@render emptyCell(start)}
				{:else if column === 'difference'}
					{#if budgetIndex === 0}
						{@render emptyCell(start)}
					{:else if planned === undefined}
						{@render missingCell(cn(start, 'bg-foreground/5'))}
					{:else}
						{@render difference(groupSum(0, group, 'amount') ?? 0, planned, start)}
					{/if}
				{:else}
					{@const sum = groupSum(budgetIndex, group, column)}
					{#if sum === undefined}
						{@render missingCell(cn(start, 'bg-foreground/5'))}
					{:else}
						{@render amount(sum, column !== 'amount' && missesPlan(sum, planned ?? 0), start)}
					{/if}
				{/if}
			{/each}
		{/each}
		{#if showActions}
			<Table.Cell class={cn(cellClass, 'py-0 pr-3 text-right')}>
				<!-- A group with a fixed income pot can't be removed, the pot would be lost with it -->
				{#if editable && referenceGroup && !referenceGroup.pots.some((pot) => pot.fixed)}
					{@render removeButton(`Gruppe ${number} entfernen`, 'Gruppe entfernen', () =>
						removeGroup(referenceGroup)
					)}
				{/if}
			</Table.Cell>
		{/if}
	</Table.Row>
{/snippet}

<!-- The side action stays visible while the table scrolls horizontally -->
<div class="flex overflow-hidden rounded-xl bg-card ring-1 ring-foreground/10">
	<div class="min-w-0 flex-1 overflow-x-auto">
		<Table.Root class={editable ? columnLinesClass : undefined}>
			<!--
				Stays at the top of the window while scrolling, below the top bar on mobile. The lines between and below its
				rows are shadows, the borders of a collapsed table don't move with it. A shadow shows that it is stuck
			-->
			<Table.Header
				class="relative z-10 bg-card shadow-[0_1px_0_var(--color-border)] data-stuck:shadow-[0_1px_0_var(--color-border),0_4px_6px_-2px_rgb(0_0_0/0.12)] [&_tr]:border-b-0 [&_tr:not(:last-child)>th]:shadow-[inset_0_-1px_0_var(--color-border)]"
				{@attach stickyTableHeader(() => (mobile.current ? MOBILE_TOP_BAR_HEIGHT : 0))}
			>
				{#if comparisons.length > 0}
					<Table.Row>
						<Table.Head colspan={2} class="h-8"></Table.Head>
						{#each budgets as budget, budgetIndex (budgetIndex)}
							{#if budget.columns.length > 0}
								<Table.Head
									colspan={budget.columns.length}
									class={cn('h-8 text-center text-foreground', headStartClass(budgetIndex, 0))}
								>
									<span class="inline-flex items-center gap-1">
										{budget.label}
										{#if budgetIndex === 0}
											{@render referenceColumnPicker()}
										{/if}
										{#if budgetIndex > 0 && onComparisonColumnsChange}
											<ColumnPicker
												id={`budget-columns-${side}-comparison-${budgetIndex}`}
												label={budget.label}
												columns={budget.columns}
												{side}
												options={columnOptions(COMPARISON_COLUMN_OPTIONS)}
												onChange={(columns) => onComparisonColumnsChange(budgetIndex - 1, columns)}
											/>
										{/if}
										{#if budgetIndex > 0 && onRemoveComparison}
											<Button
												variant="ghost"
												size="icon-xs"
												class="text-muted-foreground"
												aria-label={`Vergleich mit ${budget.label} entfernen`}
												title="Vergleich entfernen"
												onclick={() => onRemoveComparison(budgetIndex - 1)}
											>
												<XIcon />
											</Button>
										{/if}
									</span>
								</Table.Head>
							{/if}
						{/each}
						{#if showActions}<Table.Head class={cn('h-8', headLineClass)}></Table.Head>{/if}
					</Table.Row>
				{/if}
				<Table.Row>
					<Table.Head class="h-8 w-28 pl-4">Schlüssel</Table.Head>
					<Table.Head class={cn('h-8 min-w-[240px]', editable && headLineClass)}>
						<!-- Without comparisons there is no row with the names of the budgets, the picker is shown here -->
						<span class="flex items-center justify-between gap-1">
							Name
							{#if comparisons.length === 0}
								{@render referenceColumnPicker()}
							{/if}
						</span>
					</Table.Head>
					{#each budgets as budget, budgetIndex (budgetIndex)}
						{#each budget.columns as column, columnIndex (column)}
							<Table.Head
								class={cn(
									'h-8',
									columnWidths[column],
									column === 'approval' && 'text-center',
									!isSettingColumn(column) && 'text-right',
									headStartClass(budgetIndex, columnIndex),
									// For the resize handle, the line in front of the cell already makes some of them relative
									column === 'description' && 'relative'
								)}
								style={column === 'description'
									? `width: ${descriptionWidth.current}px; min-width: ${descriptionWidth.current}px; max-width: ${descriptionWidth.current}px`
									: undefined}
								title={column === 'difference' ? texts.difference : undefined}
							>
								<BudgetColumnHeader {column} {side} />
								{#if column === 'description'}
									{#each ['left', 'right'] as const as edge (edge)}
										<ColumnResizeHandle
											{edge}
											width={descriptionWidth.current}
											min={DESCRIPTION_WIDTH_MIN}
											max={DESCRIPTION_WIDTH_MAX}
											defaultWidth={DESCRIPTION_WIDTH_DEFAULT}
											label="Beschreibung"
											onResize={setDescriptionWidth}
										/>
									{/each}
								{/if}
							</Table.Head>
						{/each}
					{/each}
					{#if showActions}
						<Table.Head class={cn('h-8 w-10 pr-3', headLineClass)}><span class="sr-only">Aktionen</span></Table.Head>
					{/if}
				</Table.Row>
			</Table.Header>
			<Table.Body>
				{#if layout.grouped}
					{#each layout.groups as group (group.id)}
						{@const referenceGroup = group.referenceGroup}
						<!-- The pots without a group are shown without a group row -->
						{#if !group.isDefault}
							{@render groupRow(group)}
						{/if}

						{#each group.rows as row, potIndex (row.id)}
							{@render potRow(row, potLabel(group, potIndex), referenceGroup)}
						{/each}

						{#if editable && referenceGroup}
							<Table.Row class="hover:bg-transparent">
								<Table.Cell colspan={columnCount} class={cn(cellClass, 'pl-4')}>
									<Button variant="ghost" size="xs" onclick={() => referenceGroup.pots.push(createPotRow())}>
										<PlusIcon />
										{group.isDefault
											? `${texts.pot} ohne Gruppe hinzufügen`
											: `${texts.pot} zur Gruppe ${groupNumber(group)} hinzufügen`}
									</Button>
								</Table.Cell>
							</Table.Row>
						{/if}
					{/each}
				{:else}
					{#each layout.rows as row, potIndex (row.id)}
						{@render potRow(row, potLabel(undefined, potIndex), undefined)}
					{/each}
				{/if}

				{#if rowCount === 0 && !editable}
					<Table.Row class="hover:bg-transparent">
						<Table.Cell colspan={columnCount} class="py-6 text-center text-muted-foreground">{texts.empty}</Table.Cell>
					</Table.Row>
				{/if}
			</Table.Body>
			{#if rowCount > 0}
				<Table.Footer>
					<Table.Row class="font-semibold">
						<Table.Cell colspan={2} class={cn(cellClass, 'pl-4')}>Summe</Table.Cell>
						{#each budgets as budget, budgetIndex (budgetIndex)}
							{#each budget.columns as column, columnIndex (column)}
								{@const start = startClass(budgetIndex, columnIndex)}
								{#if isSettingColumn(column)}
									{@render emptyCell(start)}
								{:else if column === 'difference'}
									{#if budgetIndex === 0}
										{@render emptyCell(start)}
									{:else}
										{@render difference(totalSum(0, 'amount'), totalSum(budgetIndex, 'amount'), start)}
									{/if}
								{:else}
									{@const sum = totalSum(budgetIndex, column)}
									{@render amount(sum, column !== 'amount' && missesPlan(sum, totalSum(budgetIndex, 'amount')), start)}
								{/if}
							{/each}
						{/each}
						{#if showActions}
							{@render emptyCell('')}
						{/if}
					</Table.Row>
				</Table.Footer>
			{/if}
		</Table.Root>

		{#if editable}
			<div class="border-t p-2">
				<Button variant="outline" size="sm" onclick={() => reference.groups.push(createGroupRow())}>
					<PlusIcon />
					Gruppe hinzufügen
				</Button>
			</div>
		{/if}
	</div>
	{#if sideAction}
		<div class="flex shrink-0 border-l">{@render sideAction()}</div>
	{/if}
</div>
