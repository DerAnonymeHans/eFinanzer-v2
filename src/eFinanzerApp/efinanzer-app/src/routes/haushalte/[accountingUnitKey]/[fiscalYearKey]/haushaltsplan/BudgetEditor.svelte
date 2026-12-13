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
	import { formatAmountInput, formatMoney, parseAmount } from '#lib/texts/money.js';
	import { emptyToNull, toFieldErrors } from '#lib/utils.js';
	import ApproveBudgetDialog from './ApproveBudgetDialog.svelte';
	import BudgetTable from '#lib/components/budget-table/BudgetTable.svelte';
	import BudgetTemplatePicker from './BudgetTemplatePicker.svelte';
	import CompareBudgetButton from './CompareBudgetButton.svelte';
	import type { BudgetComparisons } from './comparisons.svelte.js';
	import {
		balancesByPotKey,
		createDefaultGroupRow,
		createPotRow,
		toGroupRows,
		type BudgetColumn,
		type BudgetTableBudget
	} from '#lib/components/budget-table/budget-rows.js';
	import {
		hasFormErrors,
		KEY_MAX_LENGTH,
		potSum,
		TITLE_MAX_LENGTH,
		toGroupInputs,
		toServerErrors,
		validateBudgetForm,
		type BudgetFormErrors
	} from './budget-form.js';
	import { emptyTableErrors } from '#lib/components/budget-table/budget-table-errors.js';

	/** Columns of the edited budget, the pots are entered there */
	const EDIT_COLUMNS: BudgetColumn[] = ['description', 'expenditureAmount'];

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
	let expectedAmount = $state(initial ? formatAmountInput(initial.expectedAmount) : '');
	/** A new budget starts with an empty pot without a group to fill in */
	let budget = $state<BudgetTableBudget>({
		label: initial ? initial.title?.trim() || initial.key : 'Neuer Haushaltsplan',
		groups: initial ? toGroupRows(initial.groups) : [createDefaultGroupRow([createPotRow()])],
		balances: initial ? balancesByPotKey(initial.groups) : {},
		columns: EDIT_COLUMNS
	});

	let submitted = $state(false);
	let serverErrors = $state<BudgetFormErrors>({ table: emptyTableErrors() });
	let saving = $state(false);
	let approveDialogOpen = $state(false);

	const form = $derived({ key, title, description, validFrom, expectedAmount, groups: budget.groups });
	const errors = $derived(validateBudgetForm(form, { isCreate }));
	const sum = $derived(potSum(budget.groups));
	/** The budget itself can't be compared with */
	const excluded = $derived(
		initial ? [...comparisons.entries, { fiscalYearKey, key: initial.key }] : comparisons.entries
	);

	/** Client errors are shown after the first save attempt, server errors right away */
	function shownError(field: 'key' | 'title' | 'expectedAmount') {
		return serverErrors[field] ?? (submitted ? errors[field] : undefined);
	}
	const shownTableErrors = $derived({
		groups: { ...(submitted ? errors.table.groups : {}), ...serverErrors.table.groups },
		pots: { ...(submitted ? errors.table.pots : {}), ...serverErrors.table.pots }
	});

	/** Whether anything that a template replaces was entered */
	const hasTemplateFields = $derived(
		!!description.trim() ||
			!!expectedAmount.trim() ||
			budget.groups.length > 1 ||
			budget.groups.some((group) =>
				group.pots.some((pot) => pot.key.trim() || pot.name.trim() || pot.expenditureAmount.trim())
			)
	);

	/** Fills in everything but key, title and start date from the template */
	function applyTemplate(template: Budget, templateFiscalYearKey: string) {
		// Pots of the same Haushaltsjahr exist already and are continued, those of another one are new in this one
		const sameFiscalYear = templateFiscalYearKey === fiscalYearKey;
		const name = template.title?.trim() || template.key;
		const apply = () => {
			description = template.description ?? '';
			expectedAmount = formatAmountInput(template.expectedAmount);
			budget.groups = toGroupRows(template.groups, { keysLocked: sameFiscalYear });
			budget.balances = sameFiscalYear ? balancesByPotKey(template.groups) : {};
			submitted = false;
			serverErrors = { table: emptyTableErrors() };
			toast.success(`„${name}“ wurde als Vorlage übernommen`);
		};

		if (!hasTemplateFields) apply();
		else {
			confirm({
				title: `„${name}“ als Vorlage nutzen?`,
				description: 'Beschreibung, Gesamtbetrag, Gruppen und Töpfe werden durch die der Vorlage ersetzt.',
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
			expectedAmount: parseAmount(expectedAmount) ?? 0,
			groups: toGroupInputs(budget.groups)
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
				<div class="grid gap-4 @md/field-group:grid-cols-2 @3xl/field-group:grid-cols-4">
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

					<Field.Field data-invalid={!!shownError('expectedAmount') || undefined}>
						<Field.Label for="budget-expected-amount">Gesamtbetrag</Field.Label>
						<Input
							id="budget-expected-amount"
							bind:value={expectedAmount}
							inputmode="decimal"
							placeholder="0,00"
							class="text-right tabular-nums"
							aria-invalid={!!shownError('expectedAmount') || undefined}
						/>
						<Field.Description>Summe der Töpfe: {formatMoney(sum)}</Field.Description>
						<Field.Error errors={toFieldErrors(shownError('expectedAmount'))} />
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

	<section class="flex flex-col gap-3" aria-labelledby="budget-pots-heading">
		<h2 id="budget-pots-heading" class="text-lg font-semibold">Töpfe</h2>
		<BudgetTable
			bind:reference={budget}
			comparisons={comparisons.budgets}
			editable
			errors={shownTableErrors}
			onRemoveComparison={comparisons.remove}
			onComparisonColumnsChange={comparisons.setColumns}
			onReferenceColumnsChange={(columns) => (budget.columns = columns)}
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
		{#if submitted && hasFormErrors({ table: errors.table })}
			<p class="text-sm text-destructive">Bitte die markierten Töpfe korrigieren</p>
		{/if}
	</section>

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

{#if initial}
	<ApproveBudgetDialog
		bind:open={approveDialogOpen}
		{accountingUnitKey}
		{fiscalYearKey}
		budgetKey={initial.key}
		onApproved={() => onApproved?.()}
	/>
{/if}
