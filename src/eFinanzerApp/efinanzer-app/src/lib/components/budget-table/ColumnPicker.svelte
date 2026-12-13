<script lang="ts">
	import Columns3Icon from '@lucide/svelte/icons/columns-3';
	import { Button } from '#lib/components/ui/button/index.js';
	import { Checkbox } from '#lib/components/ui/checkbox/index.js';
	import { Label } from '#lib/components/ui/label/index.js';
	import * as Popover from '#lib/components/ui/popover/index.js';
	import { sortColumns, type BudgetColumn, type BudgetSide } from './budget-rows.js';
	import BudgetColumnHeader from './BudgetColumnHeader.svelte';

	interface Props {
		/** Unique in the table, for the ids of the checkboxes */
		id: string;
		/** Name of the budget whose columns are chosen */
		label: string;
		columns: BudgetColumn[];
		/** Side of the budget the table shows, the amount column is named by it */
		side: BudgetSide;
		/** The columns that can be chosen, in their order */
		options: BudgetColumn[];
		/** Columns that are always shown, they can't be deselected */
		fixed?: BudgetColumn[];
		onChange: (columns: BudgetColumn[]) => void;
	}

	let { id: pickerId, label, columns, side, options, fixed = [], onChange }: Props = $props();

	function toggle(column: BudgetColumn, checked: boolean) {
		onChange(sortColumns(checked ? [...columns, column] : columns.filter((other) => other !== column)));
	}
</script>

<Popover.Root>
	<Popover.Trigger>
		{#snippet child({ props })}
			<Button
				{...props}
				variant="ghost"
				size="icon-xs"
				class="text-muted-foreground"
				aria-label={`Spalten von ${label} wählen`}
				title="Spalten wählen"
			>
				<Columns3Icon />
			</Button>
		{/snippet}
	</Popover.Trigger>
	<Popover.Content class="flex w-auto min-w-52 flex-col gap-2 p-3" align="end">
		<p class="text-sm font-medium">Spalten</p>
		<div class="flex flex-col gap-2" role="group" aria-label={`Spalten von ${label}`}>
			{#each options as column (column)}
				{@const id = `${pickerId}-${column}`}
				{@const checked = columns.includes(column)}
				<div class="flex items-center gap-2">
					<!-- A budget keeps at least one column, otherwise its header with this picker would disappear -->
					<Checkbox
						{id}
						{checked}
						disabled={fixed.includes(column) || (checked && columns.length === 1)}
						onCheckedChange={(value) => toggle(column, value)}
					/>
					<Label for={id} class="font-normal"><BudgetColumnHeader {column} {side} /></Label>
				</div>
			{/each}
		</div>
	</Popover.Content>
</Popover.Root>
