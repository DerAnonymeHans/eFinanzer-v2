<script lang="ts">
	import { untrack } from 'svelte';
	import { toast } from 'svelte-sonner';
	import { Button } from '#lib/components/ui/button/index.js';
	import * as Card from '#lib/components/ui/card/index.js';
	import * as Field from '#lib/components/ui/field/index.js';
	import { Input } from '#lib/components/ui/input/index.js';
	import { Spinner } from '#lib/components/ui/spinner/index.js';
	import { Textarea } from '#lib/components/ui/textarea/index.js';
	import { confirm } from '#lib/components/confirm-dialog/confirmDialog.svelte.js';
	import apiClient from '#lib/api/client.js';
	import { isApiError } from '#lib/api/errors.js';
	import type { Budget, FiscalYear } from '#lib/api/types.js';
	import { amountColor } from '#lib/components/amount-color.js';
	import { formatMoney, formatMoneyDifference } from '#lib/texts/money.js';
	import { emptyToNull, toFieldErrors } from '#lib/utils.js';
	import ApproveBudgetDialog from './ApproveBudgetDialog.svelte';
	import BudgetTable from '#lib/components/budget-table/BudgetTable.svelte';
	import BudgetTemplatePicker from './BudgetTemplatePicker.svelte';
	import CompareBudgetButton from './CompareBudgetButton.svelte';
	import ResolveDifferenceDialog from './ResolveDifferenceDialog.svelte';
	import type { BudgetComparisons } from './comparisons.svelte.js';
	import { nonDefaultColumns } from './budget-comparison-url.js';
	import {
		numberedPotCount,
		balancesByPotKey,
		createDefaultGroupRow,
		createIncomeGroupRows,
		createPotRow,
		toGroupRows,
		type BudgetColumn,
		type BudgetTableBudget
	} from '#lib/components/budget-table/budget-rows.js';
	import {
		hasFormErrors,
		KEY_MAX_LENGTH,
		potSum,
		rejectedSide,
		TITLE_MAX_LENGTH,
		toGroupInputs,
		toServerErrors,
		validateBudgetForm,
		type BudgetFormErrors
	} from './budget-form.js';
	import { emptyTableErrors } from '#lib/components/budget-table/budget-table-errors.js';

	/** Columns of the edited budget, the pots are entered there */
	const EDIT_COLUMNS: BudgetColumn[] = ['description', 'approval', 'cappedBy', 'amount'];

	interface Props {
		accountingUnitKey: string;
		fiscalYearKey: string;
		/** The Haushaltsjahre of the Haushalt, templates and comparisons can be taken from all of them */
		fiscalYears: FiscalYear[];
		/** The unapproved budget to change, creates a new one if undefined. Its values are taken once. */
		existing?: Budget;
		comparisons: BudgetComparisons;
		/** Where "Abbrechen" leads */
		cancelHref: string;
		/** Called after the budget was saved as draft, with its key */
		onSaved: (key: string) => void;
		/** Called after an existing budget was approved */
		onApproved?: () => void;
	}

	let {
		accountingUnitKey,
		fiscalYearKey,
		fiscalYears,
		existing,
		comparisons,
		cancelHref,
		onSaved,
		onApproved
	}: Props = $props();

	const initial = untrack(() => existing);
	const isCreate = initial === undefined;

	let key = $state(initial?.key ?? '');
	let title = $state(initial?.title ?? '');
	let description = $state(initial?.description ?? '');
	let validFrom = $state(initial?.validFrom ?? '');
	const label = initial ? initial.title?.trim() || initial.key : 'Neuer Haushaltsplan';
	/** The columns chosen before, e.g. restored from the URL, are taken once */
	const initialColumns = untrack(() => comparisons.referenceColumns ?? EDIT_COLUMNS);
	/** A new budget starts with the income pots every budget has */
	let income = $state<BudgetTableBudget>({
		label,
		groups: initial ? toGroupRows(initial.incomeGroups) : createIncomeGroupRows(),
		balances: initial ? balancesByPotKey(initial.incomeGroups) : {},
		columns: initialColumns
	});
	/** A new budget starts with an empty pot without a group to fill in */
	let expenditure = $state<BudgetTableBudget>({
		label,
		groups: initial ? toGroupRows(initial.expenditureGroups) : [createDefaultGroupRow([createPotRow()])],
		balances: initial ? balancesByPotKey(initial.expenditureGroups) : {},
		columns: initialColumns
	});

	let submitted = $state(false);
	let serverErrors = $state<BudgetFormErrors>({ table: emptyTableErrors() });
	let saving = $state(false);
	let approveDialogOpen = $state(false);
	let resolveDialogOpen = $state(false);

	const form = $derived({
		key,
		title,
		description,
		validFrom,
		incomeGroups: income.groups,
		expenditureGroups: expenditure.groups
	});
	const errors = $derived(validateBudgetForm(form, { isCreate }));
	const incomeSum = $derived(potSum(income.groups));
	const expenditureSum = $derived(potSum(expenditure.groups));
	/** What is left of the income, in cents to avoid rounding errors. A draft may be unbalanced, an approved budget not. */
	const balance = $derived((Math.round(incomeSum * 100) - Math.round(expenditureSum * 100)) / 100);
	/** The budget itself can't be compared with */
	const excluded = $derived(
		initial ? [...comparisons.entries, { fiscalYearKey, key: initial.key }] : comparisons.entries
	);

	/** Client errors are shown after the first save attempt, server errors right away */
	function shownError(field: 'key' | 'title') {
		return serverErrors[field] ?? (submitted ? errors[field] : undefined);
	}
	const shownTableErrors = $derived({
		groups: { ...(submitted ? errors.table.groups : {}), ...serverErrors.table.groups },
		pots: { ...(submitted ? errors.table.pots : {}), ...serverErrors.table.pots }
	});

	/** Whether anything that a template replaces was entered, the fixed income pots only count with an amount */
	const hasTemplateFields = $derived(
		!!description.trim() ||
			income.groups.length > 1 ||
			expenditure.groups.length > 1 ||
			[...income.groups, ...expenditure.groups].some((group) =>
				group.pots.some((pot) => (!pot.fixed && (pot.key.trim() || pot.name.trim())) || pot.amount.trim())
			)
	);

	/** Both tables show the same columns */
	function setColumns(columns: BudgetColumn[]) {
		income.columns = columns;
		expenditure.columns = columns;
		comparisons.referenceColumns = nonDefaultColumns(columns, EDIT_COLUMNS);
	}

	/** Fills in everything but key, title and start date from the template */
	function applyTemplate(template: Budget, templateFiscalYearKey: string) {
		// Pots of the same Haushaltsjahr exist already and are continued, those of another one are new in this one
		const sameFiscalYear = templateFiscalYearKey === fiscalYearKey;
		const name = template.title?.trim() || template.key;
		const apply = () => {
			description = template.description ?? '';
			income.groups = toGroupRows(template.incomeGroups, { keysLocked: sameFiscalYear });
			income.balances = sameFiscalYear ? balancesByPotKey(template.incomeGroups) : {};
			expenditure.groups = toGroupRows(template.expenditureGroups, { keysLocked: sameFiscalYear });
			expenditure.balances = sameFiscalYear ? balancesByPotKey(template.expenditureGroups) : {};
			submitted = false;
			serverErrors = { table: emptyTableErrors() };
			toast.success(`„${name}“ wurde als Vorlage übernommen`);
		};

		if (!hasTemplateFields) apply();
		else {
			confirm({
				title: `„${name}“ als Vorlage nutzen?`,
				description: 'Beschreibung, Einnahmen, Gruppen und Töpfe werden durch die der Vorlage ersetzt.',
				confirmText: 'Ersetzen',
				onConfirm: apply
			});
		}
	}

	function clearServerErrors() {
		if (hasFormErrors(serverErrors)) serverErrors = { table: emptyTableErrors() };
	}

	function send() {
		const body = {
			title: emptyToNull(title),
			description: emptyToNull(description),
			validFrom: validFrom || null,
			incomeGroups: toGroupInputs(income.groups, 'income'),
			expenditureGroups: toGroupInputs(expenditure.groups, 'expenditure')
		};
		if (initial) {
			return apiClient.PUT('/api/manage-budgets/update-budget', {
				params: { query: { accountingUnitKey, fiscalYearKey, key: initial.key } },
				body
			});
		}
		return apiClient.POST('/api/manage-budgets/create-budget', {
			body: { ...body, accountingUnitKey, fiscalYearKey, key: key.trim() }
		});
	}

	/** Saves the form as draft, returns whether that worked. Problems are shown at the fields or as message. */
	async function save(): Promise<boolean> {
		submitted = true;
		if (hasFormErrors(errors)) return false;

		const failureText = isCreate ? 'Haushaltsplan konnte nicht erstellt werden' : 'Haushaltsplan konnte nicht gespeichert werden';
		saving = true;
		try {
			const { response, error } = await send();

			if (response.ok) {
				return true;
			} else if (response.status === 409 && isCreate) {
				serverErrors = { key: 'Dieser Schlüssel ist bereits vergeben', table: emptyTableErrors() };
			} else if (response.status === 409) {
				toast.error('Der Haushaltsplan wurde inzwischen beschlossen und kann nicht mehr geändert werden');
			} else if (response.status === 400 && isApiError(error, 'InvalidInputError')) {
				const fieldErrors = toServerErrors(error.field, form);
				if (fieldErrors) serverErrors = fieldErrors;
				else if (rejectedSide(error.field))
					toast.error(
						'Ein Topf wird in einem anderen Haushaltsplan dieses Haushaltsjahres auf der anderen Seite (Einnahmen oder Ausgaben) geführt'
					);
				else toast.error('Die Eingaben sind ungültig');
			} else if (response.status === 400) {
				toast.error('Die Eingaben sind ungültig');
			} else if (response.status === 404) {
				toast.error(isCreate ? 'Das Haushaltsjahr existiert nicht mehr' : 'Der Haushaltsplan existiert nicht mehr');
			} else {
				toast.error(`${failureText} (HTTP ${response.status})`);
			}
		} catch {
			toast.error(failureText);
		} finally {
			saving = false;
		}
		return false;
	}

	async function handleSubmit(event: SubmitEvent) {
		event.preventDefault();
		const savedKey = initial?.key ?? key.trim();
		if (!(await save())) return;
		toast.success(isCreate ? `Haushaltsplan ${savedKey} wurde erstellt` : 'Haushaltsplan wurde als Entwurf gespeichert');
		onSaved(savedKey);
	}

	/**
	 * The API approves the saved budget, so the form is saved first. Without loading it again, which would replace the
	 * editor and close the dialog.
	 */
	async function openApproveDialog() {
		if (await save()) approveDialogOpen = true;
	}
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

<form class="flex min-w-0 flex-col gap-6" onsubmit={handleSubmit} oninput={clearServerErrors} novalidate>
	{#if isCreate}
		<BudgetTemplatePicker
			{accountingUnitKey}
			{fiscalYears}
			initialFiscalYearKey={fiscalYearKey}
			onApply={applyTemplate}
		/>
	{/if}

	<Card.Root>
		<Card.Content>
			<Field.Group>
				<div class="grid gap-4 @md/field-group:grid-cols-3">
					<Field.Field data-invalid={!!shownError('key') || undefined}>
						<Field.Label for="budget-key">Schlüssel</Field.Label>
						<!-- The key identifies the budget, it can't be changed later -->
						<Input
							id="budget-key"
							bind:value={key}
							maxlength={KEY_MAX_LENGTH}
							class="font-mono"
							placeholder="z. B. HP2027"
							readonly={!isCreate}
							aria-invalid={!!shownError('key') || undefined}
							autofocus={isCreate}
						/>
						<Field.Error errors={toFieldErrors(shownError('key'))} />
					</Field.Field>

					<Field.Field data-invalid={!!shownError('title') || undefined}>
						<Field.Label for="budget-title">
							Titel <span class="font-normal text-muted-foreground">(optional)</span>
						</Field.Label>
						<Input
							id="budget-title"
							bind:value={title}
							maxlength={TITLE_MAX_LENGTH}
							placeholder="z. B. Haushaltsplan 2027"
							aria-invalid={!!shownError('title') || undefined}
						/>
						<Field.Error errors={toFieldErrors(shownError('title'))} />
					</Field.Field>

					<Field.Field>
						<Field.Label for="budget-valid-from">
							Gültig ab <span class="font-normal text-muted-foreground">(optional)</span>
						</Field.Label>
						<Input id="budget-valid-from" type="date" bind:value={validFrom} />
					</Field.Field>
				</div>

				<Field.Field>
					<Field.Label for="budget-description">
						Beschreibung <span class="font-normal text-muted-foreground">(optional)</span>
					</Field.Label>
					<Textarea id="budget-description" bind:value={description} class="max-h-40 min-h-16" />
				</Field.Field>
			</Field.Group>
		</Card.Content>
	</Card.Root>

	<section class="flex flex-col gap-3" aria-labelledby="budget-income-heading">
		<h2 id="budget-income-heading" class="text-lg font-semibold">Einnahmen</h2>
		<BudgetTable
			side="income"
			bind:reference={income}
			comparisons={comparisons.budgets('income')}
			editable
			errors={shownTableErrors}
			onRemoveComparison={comparisons.remove}
			onComparisonColumnsChange={comparisons.setColumns}
			onReferenceColumnsChange={setColumns}
			sideAction={compareButton}
		/>
	</section>

	<section class="flex flex-col gap-3" aria-labelledby="budget-expenditure-heading">
		<h2 id="budget-expenditure-heading" class="text-lg font-semibold">Ausgaben</h2>
		<BudgetTable
			side="expenditure"
			bind:reference={expenditure}
			potNumberOffset={numberedPotCount(income.groups)}
			comparisons={comparisons.budgets('expenditure')}
			editable
			errors={shownTableErrors}
			onRemoveComparison={comparisons.remove}
			onComparisonColumnsChange={comparisons.setColumns}
			onReferenceColumnsChange={setColumns}
			sideAction={compareButton}
		/>
		{#if submitted && hasFormErrors({ table: errors.table })}
			<p class="text-sm text-destructive">Bitte die markierten Töpfe korrigieren</p>
		{/if}
	</section>

	<!-- A draft may be unbalanced, the hint says what is missing before it can be approved -->
	<Card.Root size="sm">
		<Card.Content class="flex flex-col gap-2">
			<dl class="grid gap-x-6 gap-y-3 text-sm sm:grid-cols-3">
				<div>
					<dt class="text-muted-foreground">Einnahmen</dt>
					<dd class="font-medium tabular-nums" data-testid="budget-income-sum">{formatMoney(incomeSum)}</dd>
				</div>
				<div>
					<dt class="text-muted-foreground">Ausgaben</dt>
					<dd class="font-medium tabular-nums" data-testid="budget-expenditure-sum">{formatMoney(expenditureSum)}</dd>
				</div>
				<div>
					<dt class="text-muted-foreground">Differenz</dt>
					<dd class="flex flex-wrap items-center gap-2 font-medium tabular-nums">
						<span class={amountColor(balance)} data-testid="budget-balance">{formatMoneyDifference(balance)}</span>
						{#if balance !== 0}
							<Button variant="outline" size="xs" onclick={() => (resolveDialogOpen = true)}>Differenz lösen</Button>
						{/if}
					</dd>
				</div>
			</dl>
			{#if balance !== 0}
				<p class="text-sm text-muted-foreground">
					Einnahmen und Ausgaben müssen gleich hoch sein, bevor der Haushaltsplan beschlossen werden kann. Als Entwurf
					kann er trotzdem gespeichert werden.
				</p>
			{/if}
		</Card.Content>
	</Card.Root>

	<div class="flex items-center justify-end gap-2">
		<Button variant="outline" href={cancelHref}>Abbrechen</Button>
		<Button type="submit" variant={isCreate ? 'default' : 'outline'} disabled={saving}>
			{#if saving}<Spinner />{/if}
			{isCreate ? 'Erstellen' : 'Als Entwurf speichern'}
		</Button>
		{#if initial}
			<Button disabled={saving} onclick={openApproveDialog}>Haushalt beschließen</Button>
		{/if}
	</div>
</form>

<ResolveDifferenceDialog
	bind:open={resolveDialogOpen}
	incomeGroups={income.groups}
	expenditureGroups={expenditure.groups}
	{balance}
/>

{#if initial}
	<ApproveBudgetDialog
		bind:open={approveDialogOpen}
		{accountingUnitKey}
		{fiscalYearKey}
		budgetKey={initial.key}
		onApproved={() => onApproved?.()}
	/>
{/if}
