<script lang="ts" module>
	import type { PaymentType, Receipt, ReceiptPositionState } from '#lib/api/types.js';

	/** Pot of new receipts until budget pots can be selected */
	const DEFAULT_BUDGET_POT_ID = 1;

	/** Id of the heading, which names the panel */
	export const TITLE_ID = 'receipt-panel-title';

	/** Limits of the API, see ReceiptValidation in the backend */
	const TITLE_MAX_LENGTH = 300;
	const POSITION_DESCRIPTION_MAX_LENGTH = 300;
	const MAX_POSITIONS = 20;

	interface PositionRow {
		/** Identifies the row while editing, new rows have no id yet */
		rowKey: number;
		/** Id of an existing position */
		id?: number;
		description: string;
		/** Not editable here, kept so saving does not drop it */
		comment?: string | null;
		amount: string;
		depositAmount: string;
		state: ReceiptPositionState;
	}

	interface PositionErrors {
		description?: string;
		amount?: string;
		depositAmount?: string;
	}

	interface FormErrors {
		title?: string;
		receiptAt?: string;
		positions?: string;
		/** By row key */
		positionRows?: Record<number, PositionErrors>;
		receiver?: ReceiverErrors;
	}

	function todayIso() {
		const now = new Date();
		const pad = (value: number) => String(value).padStart(2, '0');
		return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`;
	}

	function validatePosition(row: PositionRow): PositionErrors {
		const errors: PositionErrors = {};
		const description = row.description.trim();
		if (!description) errors.description = 'Bitte eine Beschreibung angeben';
		else if (description.length > POSITION_DESCRIPTION_MAX_LENGTH)
			errors.description = `Höchstens ${POSITION_DESCRIPTION_MAX_LENGTH} Zeichen`;
		if (parseAmount(row.amount) === undefined) errors.amount = 'Ungültiger Betrag';
		if (row.depositAmount.trim() && parseAmount(row.depositAmount) === undefined)
			errors.depositAmount = 'Ungültiger Betrag';
		return errors;
	}

	const hasErrors = (errors: object) => Object.values(errors).some(Boolean);
</script>

<script lang="ts">
	import { untrack } from 'svelte';
	import { toast } from 'svelte-sonner';
	import PlusIcon from '@lucide/svelte/icons/plus';
	import Trash2Icon from '@lucide/svelte/icons/trash-2';
	import { Button } from '#lib/components/ui/button/index.js';
	import * as Field from '#lib/components/ui/field/index.js';
	import { Input } from '#lib/components/ui/input/index.js';
	import * as Select from '#lib/components/ui/select/index.js';
	import { Spinner } from '#lib/components/ui/spinner/index.js';
	import * as Table from '#lib/components/ui/table/index.js';
	import apiClient from '#lib/api/client.js';
	import { isApiError } from '#lib/api/errors.js';
	import { formatAmountInput, formatMoney, parseAmount } from '#lib/texts/money.js';
	import { formatIban, isValidIban, normalizeIban } from '#lib/texts/iban.js';
	import { paymentTypeLabels, positionStateLabels } from '#lib/texts/receipts.js';
	import { cn } from '#lib/type-utils.js';
	import { emptyToNull, toFieldErrors } from '#lib/utils.js';
	import ReceiverFields, {
		RECEIVER_ADDRESSLINE_MAX_LENGTH,
		RECEIVER_NAME_MAX_LENGTH,
		type ReceiverErrors,
		type ReceiverInput
	} from './ReceiverFields.svelte';

	interface Props {
		accountingUnitKey: string;
		fiscalYearKey: string;
		/** The receipt to edit, creates a new one if undefined */
		receipt?: Receipt;
		/** Called after the receipt was saved, with its number */
		onSaved: (number: string) => void;
		onCancel: () => void;
	}

	let { accountingUnitKey, fiscalYearKey, receipt, onSaved, onCancel }: Props = $props();

	// The initial values are taken once, the form is recreated for another receipt
	const initialReceipt = untrack(() => receipt);
	const isEdit = initialReceipt !== undefined;

	let nextRowKey = 0;
	function createRow(values?: Partial<PositionRow>): PositionRow {
		return { rowKey: nextRowKey++, description: '', amount: '', depositAmount: '', state: 'Planned', ...values };
	}

	let title = $state(initialReceipt?.description ?? '');
	let receiptAt = $state(initialReceipt?.receiptAt ?? todayIso());
	let paymentType = $state<PaymentType>(initialReceipt?.paymentType ?? 'Bank');
	let receiver = $state<ReceiverInput>({
		name: initialReceipt?.receiver?.name ?? '',
		iban: initialReceipt?.receiver?.iban ? formatIban(initialReceipt.receiver.iban) : '',
		addressline1: initialReceipt?.receiver?.addressline1 ?? '',
		addressline2: initialReceipt?.receiver?.addressline2 ?? ''
	});
	// Cash is paid in person, an IBAN entered before switching to cash is not saved
	const receiverIban = $derived(paymentType === 'Cash' ? '' : receiver.iban.trim());
	const hasReceiver = $derived(
		[receiver.name, receiverIban, receiver.addressline1, receiver.addressline2].some((value) => value.trim())
	);
	let positions = $state<PositionRow[]>(
		initialReceipt
			? initialReceipt.positions.map((position) =>
					createRow({
						id: Number(position.id),
						description: position.description,
						comment: position.comment,
						amount: formatAmountInput(position.amount),
						depositAmount: formatAmountInput(position.depositAmount),
						state: position.state
					})
				)
			: [createRow()]
	);

	let submitted = $state(false);
	let serverErrors = $state<FormErrors>({});
	let saving = $state(false);

	const errors = $derived<FormErrors>({
		title: title.trim().length > TITLE_MAX_LENGTH ? `Höchstens ${TITLE_MAX_LENGTH} Zeichen` : undefined,
		receiptAt: receiptAt ? undefined : 'Bitte ein Datum angeben',
		positions: positions.length > MAX_POSITIONS ? `Höchstens ${MAX_POSITIONS} Positionen` : undefined,
		positionRows: Object.fromEntries(positions.map((row) => [row.rowKey, validatePosition(row)])),
		receiver: validateReceiver()
	});

	/** A receipt may have no receiver, but one needs a name */
	function validateReceiver(): ReceiverErrors {
		if (!hasReceiver) return {};
		const name = receiver.name.trim();
		const tooLong = (value: string, maxLength: number) =>
			value.trim().length > maxLength ? `Höchstens ${maxLength} Zeichen` : undefined;
		return {
			name: !name ? 'Bitte einen Namen angeben' : tooLong(name, RECEIVER_NAME_MAX_LENGTH),
			iban: receiverIban && !isValidIban(receiverIban) ? 'Keine gültige IBAN' : undefined,
			addressline1: tooLong(receiver.addressline1, RECEIVER_ADDRESSLINE_MAX_LENGTH),
			addressline2: tooLong(receiver.addressline2, RECEIVER_ADDRESSLINE_MAX_LENGTH)
		};
	}
	const isValid = $derived(
		!errors.title &&
			!errors.receiptAt &&
			!errors.positions &&
			!hasErrors(errors.receiver ?? {}) &&
			Object.values(errors.positionRows ?? {}).every((rowErrors) => !hasErrors(rowErrors))
	);

	/** Client errors are shown after the first save attempt, server errors right away */
	function shownError(field: 'title' | 'receiptAt' | 'positions') {
		return serverErrors[field] ?? (submitted ? errors[field] : undefined);
	}
	const shownReceiverErrors = $derived<ReceiverErrors>({
		...(submitted ? errors.receiver : {}),
		...serverErrors.receiver
	});
	function shownPositionError(row: PositionRow, field: keyof PositionErrors) {
		return serverErrors.positionRows?.[row.rowKey]?.[field] ?? (submitted ? errors.positionRows?.[row.rowKey]?.[field] : undefined);
	}

	// Totals of the valid amounts, invalid ones are left out until corrected
	const totalAmount = $derived(positions.reduce((sum, row) => sum + (parseAmount(row.amount) ?? 0), 0));
	const totalDepositAmount = $derived(
		positions.reduce((sum, row) => sum + (parseAmount(row.depositAmount) ?? 0), 0)
	);

	const budgetPotId = initialReceipt ? Number(initialReceipt.budgetPotId) : DEFAULT_BUDGET_POT_ID;

	function addPosition() {
		positions.push(createRow());
	}

	function removePosition(row: PositionRow) {
		positions = positions.filter((other) => other.rowKey !== row.rowKey);
	}

	function clearServerErrors() {
		if (Object.keys(serverErrors).length > 0) serverErrors = {};
	}

	/** Shows an InvalidInputError of the API at its field, e.g. "Positions[1].Amount" */
	function showInvalidInput(field: string) {
		const message = 'Ungültige Eingabe';
		if (field === 'Description') serverErrors = { title: message };
		else if (field === 'ReceiptAt') serverErrors = { receiptAt: 'Liegt nicht im Haushaltsjahr' };
		else if (field === 'Receiver.Iban') serverErrors = { receiver: { iban: 'Keine gültige IBAN' } };
		else if (field.startsWith('Receiver.')) {
			const receiverField = ({ Name: 'name', Addressline1: 'addressline1', Addressline2: 'addressline2' } as const)[
				field.slice('Receiver.'.length) as 'Name' | 'Addressline1' | 'Addressline2'
			];
			if (receiverField) serverErrors = { receiver: { [receiverField]: message } };
			else toast.error('Die Eingaben sind ungültig');
		} else {
			const match = /^Positions\[(\d+)\]\.(\w+)$/.exec(field);
			const row = match ? positions[Number(match[1])] : undefined;
			const positionField = ({ Description: 'description', Amount: 'amount', DepositAmount: 'depositAmount' } as const)[
				match?.[2] as 'Description' | 'Amount' | 'DepositAmount'
			];
			if (row && positionField) serverErrors = { positionRows: { [row.rowKey]: { [positionField]: message } } };
			else if (field.startsWith('Positions')) serverErrors = { positions: message };
			else toast.error('Die Eingaben sind ungültig');
		}
	}

	function send(potId: number) {
		const positionBodies = positions.map((row) => ({
			description: row.description.trim(),
			comment: row.comment ?? null,
			amount: parseAmount(row.amount) ?? 0,
			depositAmount: parseAmount(row.depositAmount) ?? 0,
			state: row.state
		}));
		const body = {
			receiptAt,
			description: emptyToNull(title),
			paymentType,
			budgetPotId: potId,
			receiver: hasReceiver
				? {
						name: receiver.name.trim(),
						iban: receiverIban ? normalizeIban(receiverIban) : null,
						addressline1: emptyToNull(receiver.addressline1),
						addressline2: emptyToNull(receiver.addressline2)
					}
				: null
		};

		if (initialReceipt) {
			return apiClient.PUT('/api/manage-receipts/update-receipt', {
				params: { query: { accountingUnitKey, fiscalYearKey, number: initialReceipt.number } },
				body: {
					...body,
					positions: positionBodies.map((position, index) => ({ ...position, id: positions[index].id ?? null }))
				}
			});
		}
		return apiClient.POST('/api/manage-receipts/create-receipt', {
			body: { ...body, accountingUnitKey, fiscalYearKey, positions: positionBodies }
		});
	}

	async function handleSubmit(event: SubmitEvent) {
		event.preventDefault();
		submitted = true;
		if (!isValid) return;

		const failureText = isEdit ? 'Abrechnung konnte nicht gespeichert werden' : 'Abrechnung konnte nicht erstellt werden';

		saving = true;
		try {
			const { data, response, error } = await send(budgetPotId);

			if (response.ok) {
				const number = data && 'number' in data ? data.number : initialReceipt?.number;
				toast.success(isEdit ? 'Abrechnung wurde gespeichert' : `Abrechnung ${number} wurde erstellt`);
				if (number) onSaved(number);
			} else if (response.status === 400 && isApiError(error, 'InvalidInputError')) {
				showInvalidInput(error.field);
			} else if (response.status === 400) {
				toast.error('Die Eingaben sind ungültig');
			} else if (response.status === 404) {
				toast.error(isEdit ? 'Die Abrechnung oder eine ihrer Positionen existiert nicht mehr' : 'Haushaltsjahr oder Topf existieren nicht mehr');
			} else if (response.status === 409) {
				toast.error('Es konnte keine freie Abrechnungsnummer gefunden werden');
			} else {
				toast.error(`${failureText} (HTTP ${response.status})`);
			}
		} catch {
			toast.error(failureText);
		} finally {
			saving = false;
		}
	}

	const cellInputClass = 'h-8';
</script>

<form class="flex min-h-0 flex-1 flex-col" onsubmit={handleSubmit} oninput={clearServerErrors} novalidate>
	<!-- Space on the right for the close button of the panel -->
	<header class="border-b py-4 pr-14 pl-6">
		<h2 id={TITLE_ID} class="flex items-center gap-3 text-lg font-semibold">
			{#if initialReceipt}
				<span class="rounded-md bg-muted px-2 py-0.5 font-mono text-base font-semibold">{initialReceipt.number}</span>
				Abrechnung
			{:else}
				Neue Abrechnung
			{/if}
		</h2>
	</header>

	<div class="flex min-h-0 flex-1 flex-col gap-6 overflow-y-auto px-6 py-5">
		<Field.Group>
			<Field.Field data-invalid={!!shownError('title') || undefined}>
				<Field.Label for="receipt-title">Titel</Field.Label>
				<Input
					id="receipt-title"
					bind:value={title}
					maxlength={TITLE_MAX_LENGTH}
					placeholder="z. B. Sommerfest Getränke"
					class="text-base font-semibold"
					aria-invalid={!!shownError('title') || undefined}
					autofocus={!isEdit}
				/>
				<Field.Error errors={toFieldErrors(shownError('title'))} />
			</Field.Field>

			<div class="grid gap-4 sm:grid-cols-3">
				<Field.Field data-invalid={!!shownError('receiptAt') || undefined}>
					<Field.Label for="receipt-date">Datum</Field.Label>
					<Input
						id="receipt-date"
						type="date"
						bind:value={receiptAt}
						aria-invalid={!!shownError('receiptAt') || undefined}
					/>
					<Field.Error errors={toFieldErrors(shownError('receiptAt'))} />
				</Field.Field>

				<Field.Field>
					<Field.Label for="receipt-pot">Topf</Field.Label>
					<Input
						id="receipt-pot"
						value={String(budgetPotId)}
						readonly
						disabled
					/>
				</Field.Field>

				<Field.Field>
					<Field.Label for="receipt-payment-type">Zahlungsart</Field.Label>
					<Select.Root type="single" bind:value={paymentType}>
						<Select.Trigger id="receipt-payment-type" class="w-full">{paymentTypeLabels[paymentType]}</Select.Trigger>
						<Select.Content>
							{#each Object.entries(paymentTypeLabels) as [value, label] (value)}
								<Select.Item {value} {label} />
							{/each}
						</Select.Content>
					</Select.Root>
				</Field.Field>
			</div>
		</Field.Group>

		<ReceiverFields
			{accountingUnitKey}
			bind:receiver
			{paymentType}
			errors={shownReceiverErrors}
			onSelect={clearServerErrors}
		/>

		<section class="flex flex-col gap-3" aria-labelledby="receipt-positions-heading">
			<div class="flex items-center justify-between gap-2">
				<h3 id="receipt-positions-heading" class="font-semibold">Positionen</h3>
				<Button variant="outline" size="sm" onclick={addPosition} disabled={positions.length >= MAX_POSITIONS}>
					<PlusIcon />
					Position hinzufügen
				</Button>
			</div>

			<div class="overflow-x-auto rounded-lg ring-1 ring-foreground/10">
				<Table.Root>
					<Table.Header>
						<Table.Row>
							<Table.Head class="min-w-[200px] pl-3">Beschreibung</Table.Head>
							<Table.Head class="w-[120px] text-right">Betrag</Table.Head>
							<Table.Head class="w-[120px] text-right">Pfand</Table.Head>
							<Table.Head class="w-[130px]">Status</Table.Head>
							<Table.Head class="w-10 pr-3"><span class="sr-only">Aktionen</span></Table.Head>
						</Table.Row>
					</Table.Header>
					<Table.Body>
						{#each positions as row, index (row.rowKey)}
							{@const descriptionError = shownPositionError(row, 'description')}
							{@const amountError = shownPositionError(row, 'amount')}
							{@const depositError = shownPositionError(row, 'depositAmount')}
							<Table.Row class="align-top hover:bg-transparent">
								<Table.Cell class="pl-3">
									<Input
										bind:value={row.description}
										class={cellInputClass}
										maxlength={POSITION_DESCRIPTION_MAX_LENGTH}
										aria-label={`Beschreibung der Position ${index + 1}`}
										aria-invalid={!!descriptionError || undefined}
										title={descriptionError}
									/>
								</Table.Cell>
								<Table.Cell>
									<Input
										bind:value={row.amount}
										class={cn(cellInputClass, 'text-right tabular-nums')}
										inputmode="decimal"
										placeholder="0,00"
										aria-label={`Betrag der Position ${index + 1}`}
										aria-invalid={!!amountError || undefined}
										title={amountError}
									/>
								</Table.Cell>
								<Table.Cell>
									<Input
										bind:value={row.depositAmount}
										class={cn(cellInputClass, 'text-right tabular-nums')}
										inputmode="decimal"
										placeholder="0,00"
										aria-label={`Pfand der Position ${index + 1}`}
										aria-invalid={!!depositError || undefined}
										title={depositError}
									/>
								</Table.Cell>
								<Table.Cell>
									<Select.Root type="single" bind:value={row.state}>
										<Select.Trigger size="sm" class="w-full" aria-label={`Status der Position ${index + 1}`}>
											{positionStateLabels[row.state]}
										</Select.Trigger>
										<Select.Content>
											{#each Object.entries(positionStateLabels) as [value, label] (value)}
												<Select.Item {value} {label} />
											{/each}
										</Select.Content>
									</Select.Root>
								</Table.Cell>
								<Table.Cell class="pr-3 text-right">
									<Button
										variant="ghost"
										size="icon-sm"
										class="text-destructive hover:bg-destructive/10 hover:text-destructive"
										aria-label={`Position ${index + 1} entfernen`}
										title="Entfernen"
										onclick={() => removePosition(row)}
									>
										<Trash2Icon />
									</Button>
								</Table.Cell>
							</Table.Row>
						{:else}
							<Table.Row>
								<Table.Cell colspan={5} class="py-6 text-center text-muted-foreground">Keine Positionen</Table.Cell>
							</Table.Row>
						{/each}
					</Table.Body>
					{#if positions.length > 0}
						<Table.Footer>
							<Table.Row>
								<Table.Cell class="pl-3 font-semibold">Summe</Table.Cell>
								<Table.Cell class="text-right font-semibold tabular-nums">{formatMoney(totalAmount)}</Table.Cell>
								<Table.Cell class="text-right font-semibold tabular-nums">{formatMoney(totalDepositAmount)}</Table.Cell>
								<Table.Cell colspan={2}></Table.Cell>
							</Table.Row>
						</Table.Footer>
					{/if}
				</Table.Root>
			</div>
			<Field.Error errors={toFieldErrors(shownError('positions'))} />
			{#if submitted && !isValid && !shownError('positions')}
				<p class="text-sm text-destructive">Bitte die markierten Positionen korrigieren</p>
			{/if}
		</section>
	</div>

	<footer class="flex items-center justify-end gap-2 border-t px-6 py-4">
		<Button variant="outline" onclick={onCancel}>Abbrechen</Button>
		<Button type="submit" disabled={saving}>
			{#if saving}<Spinner />{/if}
			{isEdit ? 'Speichern' : 'Erstellen'}
		</Button>
	</footer>
</form>
