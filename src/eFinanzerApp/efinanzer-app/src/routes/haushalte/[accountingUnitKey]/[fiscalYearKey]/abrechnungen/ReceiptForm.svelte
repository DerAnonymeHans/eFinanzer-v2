<script lang="ts" module>
	import type { PaymentType, Receipt, ReceiptPositionState, ReceiptType } from '#lib/api/types.js';
	import type { PotGroup } from '#lib/texts/budget-pots.js';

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
		budgetPot?: string;
		positions?: string;
		/** By row key */
		positionRows?: Record<number, PositionErrors>;
		receiver?: ReceiverErrors;
	}

	/** Receipts are booked on pots of the current budget, without one there are none to book on */
	const NO_CURRENT_BUDGET_TEXT =
		'Abrechnungen können erst angelegt werden, wenn es einen beschlossenen, gültigen Haushaltsplan gibt';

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

	/** A row without any input, it is not saved. The last one is the row for entering a new position */
	const isBlank = (row: PositionRow) => !row.description.trim() && !row.amount.trim() && !row.depositAmount.trim();

	/** From the earliest to the latest state */
	const STATE_ORDER: ReceiptPositionState[] = ['Planned', 'Payable', 'Completed'];
</script>

<script lang="ts">
	import { untrack } from 'svelte';
	import { toast } from 'svelte-sonner';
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
	import { amountColor } from '#lib/components/amount-color.js';
	import { formatIban, isValidIban, normalizeIban } from '#lib/texts/iban.js';
	import { paymentTypeLabels, positionStateLabels, receiptTypeLabels } from '#lib/texts/receipts.js';
	import { cn } from '#lib/type-utils.js';
	import { emptyToNull, toFieldErrors } from '#lib/utils.js';
	import ReceiptStateBadge from '#lib/components/receipts/ReceiptStateBadge.svelte';
	import ReceiptTypeBadge from '#lib/components/receipts/ReceiptTypeBadge.svelte';
	import HelpHint from '#lib/components/HelpHint.svelte';
	import ReceiverFields, {
		RECEIVER_ADDRESSLINE_MAX_LENGTH,
		RECEIVER_NAME_MAX_LENGTH,
		type ReceiverErrors,
		type ReceiverInput
	} from './ReceiverFields.svelte';
	import { formatPot, isFixedIncomePot } from '#lib/texts/budget-pots.js';

	interface Props {
		accountingUnitKey: string;
		fiscalYearKey: string;
		/** The receipt to edit, creates a new one if undefined */
		receipt?: Receipt;
		/** Groups of the current budget, their pots can be chosen */
		budgetPotGroups: PotGroup[];
		/** Called after the receipt was saved, with its number */
		onSaved: (number: string) => void;
		onCancel: () => void;
	}

	let { accountingUnitKey, fiscalYearKey, receipt, budgetPotGroups, onSaved, onCancel }: Props = $props();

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
	let type = $state<ReceiptType>(initialReceipt?.type ?? 'Standard');
	/**
	 * Key of the chosen pot, empty while none is chosen. Only the pot of standard receipts is chosen, the other types are
	 * booked on their fixed income pot by the API. For them it is not sent, but kept in the form in case the type is
	 * changed back.
	 */
	let budgetPotKey = $state(initialReceipt?.type === 'Standard' ? initialReceipt.budgetPot.key : '');
	const needsBudgetPot = $derived(type === 'Standard');
	let receiver = $state<ReceiverInput>({
		name: initialReceipt?.receiver?.name ?? '',
		iban: initialReceipt?.receiver?.iban ? formatIban(initialReceipt.receiver.iban) : '',
		addressline1: initialReceipt?.receiver?.addressline1 ?? '',
		addressline2: initialReceipt?.receiver?.addressline2 ?? ''
	});
	// Cash is paid in person, an IBAN entered before switching to cash is not saved
	const receiverIban = $derived(paymentType === 'Cash' ? '' : receiver.iban.trim());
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
			: []
	);

	/** The positions that are saved, blank rows are left out */
	const filledPositions = $derived(positions.filter((row) => !isBlank(row)));

	// Totals of the valid amounts, invalid ones are left out until corrected
	const totalAmount = $derived(filledPositions.reduce((sum, row) => sum + (parseAmount(row.amount) ?? 0), 0));
	const totalDepositAmount = $derived(
		filledPositions.reduce((sum, row) => sum + (parseAmount(row.depositAmount) ?? 0), 0)
	);

	/**
	 * Only money paid out goes to a receiver. Otherwise the receiver is hidden and not saved, but kept in the form in
	 * case the total becomes negative again
	 */
	const showReceiver = $derived(totalAmount < 0);
	const hasReceiver = $derived(
		showReceiver &&
			[receiver.name, receiverIban, receiver.addressline1, receiver.addressline2].some((value) => value.trim())
	);

	/** State of the receipt: the earliest state of its positions */
	const receiptState = $derived<ReceiptPositionState>(
		STATE_ORDER.find((state) => filledPositions.some((row) => row.state === state)) ??
			positions.at(-1)?.state ??
			'Planned'
	);

	function setAllStates(state: ReceiptPositionState) {
		for (const row of positions) row.state = state;
	}

	// There is always a blank row at the end, so a new position can be entered right away
	$effect.pre(() => {
		const last = positions.at(-1);
		if ((!last || !isBlank(last)) && filledPositions.length < MAX_POSITIONS) {
			untrack(() => positions.push(createRow({ state: receiptState })));
		}
	});

	/** The blank row at the end, it can't be removed */
	const isNewRow = (row: PositionRow) => row === positions.at(-1) && isBlank(row);

	let submitted = $state(false);
	let serverErrors = $state<FormErrors>({});
	let saving = $state(false);

	const errors = $derived<FormErrors>({
		title: title.trim().length > TITLE_MAX_LENGTH ? `Höchstens ${TITLE_MAX_LENGTH} Zeichen` : undefined,
		receiptAt: receiptAt ? undefined : 'Bitte ein Datum angeben',
		budgetPot: needsBudgetPot && !budgetPotKey ? 'Bitte einen Topf wählen' : undefined,
		positions: filledPositions.length > MAX_POSITIONS ? `Höchstens ${MAX_POSITIONS} Positionen` : undefined,
		positionRows: Object.fromEntries(filledPositions.map((row) => [row.rowKey, validatePosition(row)])),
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
			!errors.budgetPot &&
			!errors.positions &&
			!hasErrors(errors.receiver ?? {}) &&
			Object.values(errors.positionRows ?? {}).every((rowErrors) => !hasErrors(rowErrors))
	);

	/** Client errors are shown after the first save attempt, server errors right away */
	function shownError(field: 'title' | 'receiptAt' | 'budgetPot' | 'positions') {
		return serverErrors[field] ?? (submitted ? errors[field] : undefined);
	}
	const shownReceiverErrors = $derived<ReceiverErrors>({
		...(submitted ? errors.receiver : {}),
		...serverErrors.receiver
	});
	function shownPositionError(row: PositionRow, field: keyof PositionErrors) {
		return serverErrors.positionRows?.[row.rowKey]?.[field] ?? (submitted ? errors.positionRows?.[row.rowKey]?.[field] : undefined);
	}

	/** The fixed income pots are reserved for the receipt types booked on them */
	const selectableGroups = $derived(
		budgetPotGroups.map((group) => ({ ...group, pots: group.pots.filter((pot) => !isFixedIncomePot(pot.key)) }))
	);
	const currentPots = $derived(selectableGroups.flatMap((group) => group.pots));

	/**
	 * The pot of the receipt may be missing in the current budget. It is offered too, so the receipt can be saved
	 * without changing it
	 */
	const otherPot = $derived(
		initialReceipt?.type === 'Standard' && !currentPots.some((pot) => pot.key === initialReceipt.budgetPot.key)
			? initialReceipt.budgetPot
			: undefined
	);

	const budgetPotLabel = $derived.by(() => {
		if (!budgetPotKey) return undefined;
		const pot = currentPots.find((pot) => pot.key === budgetPotKey) ?? otherPot;
		return formatPot(pot ?? { key: budgetPotKey });
	});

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
		else if (field === 'BudgetPotKey' && needsBudgetPot) serverErrors = { budgetPot: message };
		// The fixed income pot of the other types is only missing without a current budget
		else if (field === 'BudgetPotKey') toast.error(NO_CURRENT_BUDGET_TEXT);
		else if (field === 'Receiver.Iban') serverErrors = { receiver: { iban: 'Keine gültige IBAN' } };
		else if (field.startsWith('Receiver.')) {
			const receiverField = ({ Name: 'name', Addressline1: 'addressline1', Addressline2: 'addressline2' } as const)[
				field.slice('Receiver.'.length) as 'Name' | 'Addressline1' | 'Addressline2'
			];
			if (receiverField) serverErrors = { receiver: { [receiverField]: message } };
			else toast.error('Die Eingaben sind ungültig');
		} else {
			const match = /^Positions\[(\d+)\]\.(\w+)$/.exec(field);
			const row = match ? filledPositions[Number(match[1])] : undefined;
			const positionField = ({ Description: 'description', Amount: 'amount', DepositAmount: 'depositAmount' } as const)[
				match?.[2] as 'Description' | 'Amount' | 'DepositAmount'
			];
			if (row && positionField) serverErrors = { positionRows: { [row.rowKey]: { [positionField]: message } } };
			else if (field.startsWith('Positions')) serverErrors = { positions: message };
			else toast.error('Die Eingaben sind ungültig');
		}
	}

	function send() {
		const savedRows = filledPositions;
		const positionBodies = savedRows.map((row) => ({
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
			type,
			budgetPotKey: needsBudgetPot ? budgetPotKey : null,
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
					positions: positionBodies.map((position, index) => ({ ...position, id: savedRows[index].id ?? null }))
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
			const { data, response, error } = await send();

			if (response.ok) {
				const number = data && 'number' in data ? data.number : initialReceipt?.number;
				toast.success(isEdit ? 'Abrechnung wurde gespeichert' : `Abrechnung ${number} wurde erstellt`);
				if (number) onSaved(number);
			} else if (response.status === 400 && isApiError(error, 'InvalidInputError')) {
				showInvalidInput(error.field);
			} else if (response.status === 400) {
				toast.error('Die Eingaben sind ungültig');
			} else if (response.status === 404 && !needsBudgetPot && isApiError(error, 'NotFoundError') && error.entity === 'BudgetPot') {
				// No budget of the Haushaltsjahr has the fixed income pot yet
				toast.error(NO_CURRENT_BUDGET_TEXT);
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

{#snippet stateItems()}
	{#each Object.entries(positionStateLabels) as [value, label] (value)}
		<Select.Item {value} {label}>
			<ReceiptStateBadge state={value as ReceiptPositionState} />
		</Select.Item>
	{/each}
{/snippet}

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
				<div class="flex items-center gap-1">
					<Field.Label for="receipt-title" class="w-auto">Titel</Field.Label>
					<HelpHint label="Abrechnungstyp">
						<p><ReceiptTypeBadge type="Standard" showStandard /> - eine normale Abrechnung, also bspw. ein Kauf, eine Veranstaltung oder eine Pfandrückgabe</p>
						<p><ReceiptTypeBadge type="BudgetInstallment" showStandard /> - Einnahmen durch den StuRa</p>
						<p><ReceiptTypeBadge type="Carryover" showStandard /> - mit diesem Typ beginnt das Haushaltjahr. Damit werden die offenen Bestände (Kasse, Konto, Pfand) des vorherigen Haushaltsjahres, ins neue Haushaltsjahr übernommen.</p>
					</HelpHint>
				</div>
				<div class="flex gap-2">
					<Select.Root type="single" bind:value={type}>
						<Select.Trigger class="shrink-0" aria-label="Typ">
							<ReceiptTypeBadge {type} showStandard />
						</Select.Trigger>
						<!--	preventScroll is set to false because else selecting the select removes the main pages scroll bar
									which moves the whole panel by a few pixels -->
						<Select.Content preventScroll={false}>
							{#each Object.entries(receiptTypeLabels) as [value, label] (value)}
								<Select.Item {value} {label}>
									<ReceiptTypeBadge type={value as ReceiptType} showStandard />
								</Select.Item>
							{/each}
						</Select.Content>
					</Select.Root>
					<Input
						id="receipt-title"
						bind:value={title}
						maxlength={TITLE_MAX_LENGTH}
						placeholder="z. B. Sommerfest Getränke"
						class="min-w-0 flex-1 text-base font-semibold"
						aria-invalid={!!shownError('title') || undefined}
						autofocus={!isEdit}
					/>
				</div>
				<Field.Error errors={toFieldErrors(shownError('title'))} />
			</Field.Field>

			<div class="grid gap-4 @sm/field-group:grid-cols-2 @lg/field-group:grid-cols-3">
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

				{#if needsBudgetPot}
					<Field.Field data-invalid={!!shownError('budgetPot') || undefined}>
						<Field.Label for="receipt-pot">Topf</Field.Label>
						<Select.Root
							type="single"
							bind:value={budgetPotKey}
							onValueChange={clearServerErrors}
						>
							<Select.Trigger
								id="receipt-pot"
								class="w-full"
								aria-invalid={!!shownError('budgetPot') || undefined}
							>
								{#if budgetPotLabel}
									<span class="truncate">{budgetPotLabel}</span>
								{:else}
									<span class="text-muted-foreground">Topf wählen</span>
								{/if}
							</Select.Trigger>
							<Select.Content preventScroll={false}>
								{#if otherPot}
									<Select.Group>
										<Select.GroupHeading>Nicht im aktuellen Haushaltsplan</Select.GroupHeading>
										<Select.Item value={otherPot.key} label={formatPot(otherPot)} />
									</Select.Group>
								{/if}
								{#each selectableGroups as group (group.id)}
									{#if group.pots.length > 0}
										<Select.Group>
											<Select.GroupHeading>{group.heading}</Select.GroupHeading>
											{#each group.pots as pot (pot.key)}
												<Select.Item value={pot.key} label={formatPot(pot)} />
											{/each}
										</Select.Group>
									{/if}
								{/each}
								{#if !otherPot && currentPots.length === 0}
									<p class="px-2 py-1.5 text-sm text-muted-foreground">Der aktuelle Haushaltsplan hat keine Töpfe</p>
								{/if}
							</Select.Content>
						</Select.Root>
						<Field.Error errors={toFieldErrors(shownError('budgetPot'))} />
					</Field.Field>
				{/if}

				<Field.Field>
					<Field.Label for="receipt-payment-type">Zahlungsart</Field.Label>
					<Select.Root type="single" bind:value={paymentType}>
						<Select.Trigger id="receipt-payment-type" class="w-full">{paymentTypeLabels[paymentType]}</Select.Trigger>
						<Select.Content preventScroll={false}>
							{#each Object.entries(paymentTypeLabels) as [value, label] (value)}
								<Select.Item {value} {label} />
							{/each}
						</Select.Content>
					</Select.Root>
				</Field.Field>
			</div>
		</Field.Group>

		{#if showReceiver}
			<ReceiverFields
				{accountingUnitKey}
				bind:receiver
				{paymentType}
				errors={shownReceiverErrors}
				onSelect={clearServerErrors}
			/>
		{/if}

		<section class="flex flex-col gap-3" aria-labelledby="receipt-positions-heading">
			<h3 id="receipt-positions-heading" class="font-semibold">Positionen</h3>

			<div class="overflow-x-auto rounded-lg ring-1 ring-foreground/10">
				<Table.Root>
					<Table.Header>
						<Table.Row>
							<Table.Head class="min-w-[200px] pl-3">Beschreibung</Table.Head>
							<Table.Head class="w-[120px]">
								<!-- Right-aligned like the amounts, a flex row needs justify-end for that -->
								<div class="flex items-center justify-end gap-1">
									<HelpHint label="Betrag">
										<p><b>negativ</b> - Auszahlung/Ausgabe</p>
										<p><b>positiv</b> - Einzahlung/Einnahme</p>
									</HelpHint>
									Betrag
								</div>
							</Table.Head>
							<Table.Head class="w-[120px]">
								<div class="flex items-center justify-end gap-1">
									<HelpHint label="Pfand">
										<p><b>negativ</b> - Pfandbestand wird kleiner -> Pfandrückgabe</p>
										<p><b>positiv</b> - Pfandbestand wird größer -> Pfand wurde gekauft</p>
									</HelpHint>
									Pfand
								</div></Table.Head>
							<Table.Head class="w-[130px]">
								<div class="flex items-center gap-1">
									Status
									<HelpHint label="Status">
										<p><ReceiptStateBadge state="Planned" /> - Positionen bei denen bisher noch kein Geld geflossen ist, sie also nur geplant sind. Beträge können sich demanch noch frei ändern.</p>
										<p><ReceiptStateBadge state="Payable" /> - Positionen bei denen noch kein Geld des Haushalts geflossen ist, welche aber bereits von jemandem bezahlt / eingenommen wurden. Es existiert normalerweise bereits eine Rechnung oder Eigenbeleg und der Betrag ist fest.</p>
										<p><ReceiptStateBadge state="Completed" /> - Positionen bei denen Geld des Haushalts geflossen ist. Es wurde also bereits ein-/ausgezahlt.</p>
									</HelpHint>
								</div>
							</Table.Head>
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
										class={cn(cellInputClass, 'text-right tabular-nums', amountColor(parseAmount(row.amount)))}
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
										class={cn(cellInputClass, 'text-right tabular-nums', amountColor(parseAmount(row.depositAmount)))}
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
											<ReceiptStateBadge state={row.state} />
										</Select.Trigger>
										<Select.Content preventScroll={false}>
											{@render stateItems()}
										</Select.Content>
									</Select.Root>
								</Table.Cell>
								<Table.Cell class="pr-3 text-right">
									{#if !isNewRow(row)}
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
									{/if}
								</Table.Cell>
							</Table.Row>
						{/each}
					</Table.Body>
					<Table.Footer>
						<Table.Row>
							<Table.Cell class="pl-3 font-semibold">Summe</Table.Cell>
							<Table.Cell class={cn('text-right font-semibold tabular-nums', amountColor(totalAmount))}>
								{formatMoney(totalAmount)}
							</Table.Cell>
							<Table.Cell class={cn('text-right font-semibold tabular-nums', amountColor(totalDepositAmount))}>
								{formatMoney(totalDepositAmount)}
							</Table.Cell>
							<Table.Cell>
								<!-- Shows the earliest state of the positions, choosing one sets it for all of them -->
								<Select.Root
									type="single"
									bind:value={() => receiptState, (value) => setAllStates(value as ReceiptPositionState)}
								>
									<Select.Trigger size="sm" class="w-full font-normal" aria-label="Status der Abrechnung">
										<ReceiptStateBadge state={receiptState} />
									</Select.Trigger>
									<Select.Content preventScroll={false}>
										{@render stateItems()}
									</Select.Content>
								</Select.Root>
							</Table.Cell>
							<Table.Cell></Table.Cell>
						</Table.Row>
					</Table.Footer>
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
