<script lang="ts" module>
	import type { PaymentType, Receipt, ReceiptPositionState, ReceiptType } from '#lib/api/types.js';
	import type { PotGroup } from '#lib/texts/budget-pots.js';
	import type { FormFile } from './receipt-files.js';

	/** Id of the heading, which names the panel */
	export const TITLE_ID = 'receipt-panel-title';

	/** Limits of the API, see ReceiptValidation in the backend */
	const PURPOSE_MAX_LENGTH = 300;
	const COMMENT_MAX_LENGTH = 200;
	const APPROVAL_COMMENT_MAX_LENGTH = 300;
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
		files: FormFile[];
	}

	interface PositionErrors {
		description?: string;
		amount?: string;
		depositAmount?: string;
	}

	interface FormErrors {
		purpose?: string;
		comment?: string;
		approvalComment?: string;
		receiptAt?: string;
		bookedAt?: string;
		budgetPot?: string;
		positions?: string;
		/** By row key */
		positionRows?: Record<number, PositionErrors>;
		correspondent?: CorrespondentErrors;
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
	const isBlank = (row: PositionRow) =>
		!row.description.trim() && !row.amount.trim() && !row.depositAmount.trim() && row.files.length === 0;

	/** From the earliest to the latest state */
	const STATE_ORDER: ReceiptPositionState[] = ['Planned', 'Payable', 'Booked'];
</script>

<script lang="ts">
	import { untrack } from 'svelte';
	import { toast } from 'svelte-sonner';
	import PlusIcon from '@lucide/svelte/icons/plus';
	import TriangleAlertIcon from '@lucide/svelte/icons/triangle-alert';
	import Trash2Icon from '@lucide/svelte/icons/trash-2';
	import * as Alert from '#lib/components/ui/alert/index.js';
	import { Button } from '#lib/components/ui/button/index.js';
	import * as Field from '#lib/components/ui/field/index.js';
	import { Input } from '#lib/components/ui/input/index.js';
	import * as Select from '#lib/components/ui/select/index.js';
	import { Spinner } from '#lib/components/ui/spinner/index.js';
	import * as Table from '#lib/components/ui/table/index.js';
	import apiClient from '#lib/api/client.js';
	import { isApiError } from '#lib/api/errors.js';
	import { toJsonForm } from '#lib/api/form-data.js';
	import { formatAmountInput, formatMoney, parseAmount } from '#lib/texts/money.js';
	import { amountColor } from '#lib/components/amount-color.js';
	import { formatIban, isValidIban, normalizeIban } from '#lib/texts/iban.js';
	import { paymentTypeLabels, positionStateLabels, receiptTypeLabels } from '#lib/texts/receipts.js';
	import { cn } from '#lib/type-utils.js';
	import { emptyToNull, toFieldErrors } from '#lib/utils.js';
	import ReceiptStateBadge from '#lib/components/receipts/ReceiptStateBadge.svelte';
	import ReceiptTypeBadge from '#lib/components/receipts/ReceiptTypeBadge.svelte';
	import HelpHint from '#lib/components/HelpHint.svelte';
	import { mobile } from '#lib/reactivity/is-mobile.svelte.js';
	import CountedTextarea from '#lib/components/CountedTextarea.svelte';
	import CorrespondentFields, {
		CORRESPONDENT_ADDRESSLINE_MAX_LENGTH,
		CORRESPONDENT_BANK_MAX_LENGTH,
		CORRESPONDENT_NAME_MAX_LENGTH,
		type CorrespondentErrors,
		type CorrespondentInput
	} from './CorrespondentFields.svelte';
	import { isFixedIncomePot } from '#lib/texts/budget-pots.js';
	import PositionInvoice from './PositionInvoice.svelte';
	import ReceiptDocumentButton from './ReceiptDocumentButton.svelte';
	import ReceiptFilesSection from './ReceiptFilesSection.svelte';
	import ReceiptSignaturesSection from './ReceiptSignaturesSection.svelte';
	import {
		downloadReceiptFile,
		getDownloadNames,
		MAX_TOTAL_SIZE_IN_BYTES,
		toFormFile,
		validateReceiptFile,
		type ViewedFile
	} from './receipt-files.js';
	import BudgetPotSelect from '#lib/components/BudgetPotSelect.svelte';

	interface Props {
		accountingUnitKey: string;
		fiscalYearKey: string;
		/** The receipt to edit, creates a new one if undefined */
		receipt?: Receipt;
		/** Groups of the current budget, their pots can be chosen */
		budgetPotGroups: PotGroup[];
		/** Called after the receipt was saved, with its number */
		onSaved: (number: string) => void;
		/** Called after the receipt was signed or a signature withdrawn */
		onSignaturesChanged?: () => void;
		/** The file shown next to the form */
		viewedFile?: ViewedFile;
	}

	let {
		accountingUnitKey,
		fiscalYearKey,
		receipt,
		budgetPotGroups,
		onSaved,
		onSignaturesChanged,
		viewedFile = $bindable()
	}: Props = $props();

	// The initial values are taken once, the form is recreated for another receipt
	const initialReceipt = untrack(() => receipt);
	const isEdit = initialReceipt !== undefined;

	let nextRowKey = 0;
	function createRow(values?: Partial<PositionRow>): PositionRow {
		return { rowKey: nextRowKey++, description: '', amount: '', depositAmount: '', state: 'Planned', files: [], ...values };
	}

	let purpose = $state(initialReceipt?.purpose ?? '');
	const initialComment = initialReceipt?.comment ?? '';
	let comment = $state(initialComment);
	/** Most receipts need no comment, its field is only shown once added or if the receipt has one */
	let showComment = $state(!!initialComment);
	let approvalComment = $state(initialReceipt?.approvalComment ?? '');
	let receiptAt = $state(initialReceipt?.receiptAt ?? todayIso());
	/** Empty while the money is not booked yet */
	let bookedAt = $state(initialReceipt?.bookedAt ?? '');
	let paymentType = $state<PaymentType>(initialReceipt?.paymentType ?? 'Bank');
	let type = $state<ReceiptType>(initialReceipt?.type ?? 'Standard');
	/**
	 * Key of the chosen pot, empty while none is chosen. Only the pot of standard receipts is chosen, the other types are
	 * booked on their fixed income pot by the API. For them it is not sent, but kept in the form in case the type is
	 * changed back.
	 */
	let budgetPotKey = $state(initialReceipt?.type === 'Standard' ? initialReceipt.budgetPot.key : '');
	const needsBudgetPot = $derived(type === 'Standard');
	let correspondent = $state<CorrespondentInput>({
		name: initialReceipt?.correspondent?.name ?? '',
		iban: initialReceipt?.correspondent?.iban ? formatIban(initialReceipt.correspondent.iban) : '',
		bank: initialReceipt?.correspondent?.bank ?? '',
		addressline1: initialReceipt?.correspondent?.addressline1 ?? '',
		addressline2: initialReceipt?.correspondent?.addressline2 ?? ''
	});
	// Cash is paid in person, an IBAN or bank entered before switching to cash is not saved
	const correspondentIban = $derived(paymentType === 'Cash' ? '' : correspondent.iban.trim());
	const correspondentBank = $derived(paymentType === 'Cash' ? '' : correspondent.bank.trim());
	let positions = $state<PositionRow[]>(
		initialReceipt
			? initialReceipt.positions.map((position) =>
					createRow({
						id: Number(position.id),
						description: position.description,
						comment: position.comment,
						amount: formatAmountInput(position.amount),
						depositAmount: formatAmountInput(position.depositAmount),
						state: position.state,
						files: position.files.map(toFormFile)
					})
				)
			: []
	);

	/** Files of the receipt as a whole */
	let files = $state<FormFile[]>(initialReceipt?.files.map(toFormFile) ?? []);
	const savedReceiptKeys = initialReceipt && {
		accountingUnitKey: initialReceipt.accountingUnitKey,
		fiscalYearKey: initialReceipt.fiscalYearKey,
		number: initialReceipt.number
	};

	/** The positions that are saved, blank rows are left out */
	const filledPositions = $derived(positions.filter((row) => !isBlank(row)));

	// Totals of the valid amounts, invalid ones are left out until corrected
	const totalAmount = $derived(filledPositions.reduce((sum, row) => sum + (parseAmount(row.amount) ?? 0), 0));
	const totalDepositAmount = $derived(
		filledPositions.reduce((sum, row) => sum + (parseAmount(row.depositAmount) ?? 0), 0)
	);

	/** The other party receives the money paid out, or pays the money paid in */
	const correspondentLabel = $derived(totalAmount > 0 ? 'Einzahler' : 'Empfänger');
	const hasCorrespondent = $derived(
		[correspondent.name, correspondentIban, correspondentBank, correspondent.addressline1, correspondent.addressline2].some((value) =>
			value.trim()
		)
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

	const allBooked = $derived(filledPositions.length > 0 && filledPositions.every((row) => row.state === 'Booked'));
	/**
	 * Once all positions become booked, the money was most likely booked today. Only on that change and only without a
	 * date, so a receipt opened as booked and a date the user cleared or entered stay as they are.
	 */
	let wasAllBooked = untrack(() => allBooked);
	$effect(() => {
		if (allBooked && !wasAllBooked && !untrack(() => bookedAt)) bookedAt = todayIso();
		wasAllBooked = allBooked;
	});

	// There is always a blank row at the end, so a new position can be entered right away
	$effect.pre(() => {
		const last = positions.at(-1);
		if ((!last || !isBlank(last)) && filledPositions.length < MAX_POSITIONS) {
			untrack(() => positions.push(createRow({ state: receiptState })));
		}
	});

	/** The blank row at the end, it can't be removed */
	const isNewRow = (row: PositionRow) => row === positions.at(-1) && isBlank(row);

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

	/** Whether receipts of the chosen pot require an approval ("Sperrvermerk") */
	const needsApproval = $derived.by(() => {
		if (!needsBudgetPot || !budgetPotKey) return false;
		const pot = currentPots.find((pot) => pot.key === budgetPotKey);
		if (pot) return pot.doReceiptsRequireApproval;
		return initialReceipt?.budgetPot.key === budgetPotKey && initialReceipt.needsApproval;
	});
	/** An approval comment saved before stays visible, so it is not dropped unnoticed */
	const showApprovalComment = $derived(needsApproval || !!initialReceipt?.approvalComment);

	let submitted = $state(false);
	let serverErrors = $state<FormErrors>({});
	let saving = $state(false);

	const errors = $derived<FormErrors>({
		purpose: !purpose.trim()
			? 'Bitte einen Verwendungszweck angeben'
			: purpose.trim().length > PURPOSE_MAX_LENGTH
				? `Höchstens ${PURPOSE_MAX_LENGTH} Zeichen`
				: undefined,
		comment: comment.length > COMMENT_MAX_LENGTH ? `Höchstens ${COMMENT_MAX_LENGTH} Zeichen` : undefined,
		approvalComment:
			showApprovalComment && approvalComment.length > APPROVAL_COMMENT_MAX_LENGTH
				? `Höchstens ${APPROVAL_COMMENT_MAX_LENGTH} Zeichen`
				: undefined,
		receiptAt: receiptAt ? undefined : 'Bitte ein Datum angeben',
		budgetPot: needsBudgetPot && !budgetPotKey ? 'Bitte einen Topf wählen' : undefined,
		positions: filledPositions.length > MAX_POSITIONS ? `Höchstens ${MAX_POSITIONS} Positionen` : undefined,
		positionRows: Object.fromEntries(filledPositions.map((row) => [row.rowKey, validatePosition(row)])),
		correspondent: validateCorrespondent()
	});

	/** A receipt may have no correspondent, but one needs a name */
	function validateCorrespondent(): CorrespondentErrors {
		if (!hasCorrespondent) return {};
		const name = correspondent.name.trim();
		const tooLong = (value: string, maxLength: number) =>
			value.trim().length > maxLength ? `Höchstens ${maxLength} Zeichen` : undefined;
		return {
			name: !name ? 'Bitte einen Namen angeben' : tooLong(name, CORRESPONDENT_NAME_MAX_LENGTH),
			iban: correspondentIban && !isValidIban(correspondentIban) ? 'Keine gültige IBAN' : undefined,
			bank: tooLong(correspondentBank, CORRESPONDENT_BANK_MAX_LENGTH),
			addressline1: tooLong(correspondent.addressline1, CORRESPONDENT_ADDRESSLINE_MAX_LENGTH),
			addressline2: tooLong(correspondent.addressline2, CORRESPONDENT_ADDRESSLINE_MAX_LENGTH)
		};
	}
	const isValid = $derived(
		!errors.purpose &&
			!errors.comment &&
			!errors.approvalComment &&
			!errors.receiptAt &&
			!errors.budgetPot &&
			!errors.positions &&
			!hasErrors(errors.correspondent ?? {}) &&
			Object.values(errors.positionRows ?? {}).every((rowErrors) => !hasErrors(rowErrors))
	);

	/** Client errors are shown after the first save attempt, server errors right away */
	function shownError(
		field: 'purpose' | 'comment' | 'approvalComment' | 'receiptAt' | 'bookedAt' | 'budgetPot' | 'positions'
	) {
		return serverErrors[field] ?? (submitted ? errors[field] : undefined);
	}
	const shownCorrespondentErrors = $derived<CorrespondentErrors>({
		...(submitted ? errors.correspondent : {}),
		...serverErrors.correspondent
	});
	function shownPositionError(row: PositionRow, field: keyof PositionErrors) {
		return serverErrors.positionRows?.[row.rowKey]?.[field] ?? (submitted ? errors.positionRows?.[row.rowKey]?.[field] : undefined);
	}


	function removePosition(row: PositionRow) {
		positions = positions.filter((other) => other.rowKey !== row.rowKey);
	}

	const uploads = $derived(
		[...files, ...filledPositions.flatMap((row) => row.files)].flatMap(({ key, upload }) =>
			upload ? [{ key, file: upload }] : []
		)
	);

	let nextFileKey = 0;
	/** Leaves out files that can't be uploaded and tells why */
	function createFormFiles(selected: File[]): FormFile[] {
		let totalSize = uploads.reduce((sum, { file }) => sum + file.size, 0);
		return selected.flatMap((upload) => {
			const error =
				validateReceiptFile(upload) ??
				(totalSize + upload.size > MAX_TOTAL_SIZE_IN_BYTES
					? 'Es können höchstens 50 MB auf einmal gespeichert werden'
					: undefined);
			if (error) {
				toast.error(`${upload.name}: ${error}`);
				return [];
			}
			totalSize += upload.size;
			return [{ key: `new-${nextFileKey++}`, name: upload.name, size: upload.size, upload }];
		});
	}

	const toViewedFile = (file: FormFile): ViewedFile => ({
		file,
		receipt: savedReceiptKeys,
		// A new receipt has no number yet to name its files after
		getDownloadName: () =>
			(savedReceiptKeys && getDownloadNames(savedReceiptKeys, files, positions).get(file.key)) ?? file.name
	});

	function openFile(file: FormFile) {
		if (viewedFile?.file.key !== file.key) viewedFile = toViewedFile(file);
	}

	async function downloadFile(file: FormFile) {
		const error = await downloadReceiptFile(toViewedFile(file));
		if (error) toast.error(error);
	}

	// Closes the file when it or its position is removed
	$effect(() => {
		const all = [...files, ...positions.flatMap((row) => row.files)];
		if (viewedFile && !all.some(({ key }) => key === viewedFile?.file.key)) viewedFile = undefined;
	});

	function addInvoice(row: PositionRow, selected: File[]) {
		const added = createFormFiles(selected);
		if (added.length === 0) return;
		row.files.push(...added);
		// With an invoice the amount is fixed. Booked positions stay booked.
		if (row.state === 'Planned') row.state = 'Payable';
	}

	function clearServerErrors() {
		if (Object.keys(serverErrors).length > 0) serverErrors = {};
	}

	/** Shows an InvalidInputError of the API at its field, e.g. "Positions[1].Amount" */
	function showInvalidInput(field: string) {
		const message = 'Ungültige Eingabe';
		if (field === 'Purpose') serverErrors = { purpose: message };
		else if (field === 'Comment') serverErrors = { comment: message };
		else if (field === 'ApprovalComment') serverErrors = { approvalComment: message };
		else if (field === 'ReceiptAt') serverErrors = { receiptAt: 'Liegt nicht im Haushaltsjahr' };
		else if (field === 'BookedAt') serverErrors = { bookedAt: message };
		else if (field === 'BudgetPotKey' && needsBudgetPot) serverErrors = { budgetPot: message };
		// The fixed income pot of the other types is only missing without a current budget
		else if (field === 'BudgetPotKey') toast.error(NO_CURRENT_BUDGET_TEXT);
		else if (field === 'Correspondent.Iban') serverErrors = { correspondent: { iban: 'Keine gültige IBAN' } };
		else if (field.startsWith('Correspondent.')) {
			const correspondentField = (
				{ Name: 'name', Bank: 'bank', Addressline1: 'addressline1', Addressline2: 'addressline2' } as const
			)[field.slice('Correspondent.'.length) as 'Name' | 'Bank' | 'Addressline1' | 'Addressline2'];
			if (correspondentField) serverErrors = { correspondent: { [correspondentField]: message } };
			else toast.error('Die Eingaben sind ungültig');
		} else if (/(^|\.)Files/.test(field)) {
			toast.error('Eine der Dateien ist ungültig');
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

	/** The API deletes files that are not sent */
	const toFileInputs = (files: FormFile[]) => files.map(({ id, key }) => (id === undefined ? { content: key } : { id }));

	/** The values of the form as they are sent to the API */
	function toBody() {
		const positions = filledPositions.map((row) => ({
			description: row.description.trim(),
			comment: row.comment ?? null,
			amount: parseAmount(row.amount) ?? 0,
			depositAmount: parseAmount(row.depositAmount) ?? 0,
			state: row.state,
			files: toFileInputs(row.files)
		}));
		return {
			receiptAt,
			bookedAt: bookedAt || null,
			purpose: purpose.trim(),
			comment: emptyToNull(comment),
			approvalComment: showApprovalComment ? emptyToNull(approvalComment) : null,
			paymentType,
			type,
			budgetPotKey: needsBudgetPot ? budgetPotKey : null,
			correspondent: hasCorrespondent
				? {
						name: correspondent.name.trim(),
						iban: correspondentIban ? normalizeIban(correspondentIban) : null,
						bank: correspondentBank || null,
						addressline1: emptyToNull(correspondent.addressline1),
						addressline2: emptyToNull(correspondent.addressline2)
					}
				: null,
			positions,
			files: toFileInputs(files)
		};
	}

	const savedBody = untrack(() => JSON.stringify(toBody()));
	const hasUnsavedChanges = $derived(JSON.stringify(toBody()) !== savedBody);

	function send() {
		const values = toBody();
		const bodySerializer = (body: { data: unknown }) => toJsonForm(body, uploads);

		if (initialReceipt) {
			return apiClient.PUT('/api/manage-receipts/update-receipt', {
				params: { query: { accountingUnitKey, fiscalYearKey, number: initialReceipt.number } },
				body: {
					data: {
						...values,
						updatedAt: initialReceipt.updatedAt,
						positions: values.positions.map((position, index) => ({ ...position, id: filledPositions[index].id ?? null }))
					}
				},
				bodySerializer
			});
		}
		return apiClient.POST('/api/manage-receipts/create-receipt', {
			body: { data: { ...values, accountingUnitKey, fiscalYearKey } },
			bodySerializer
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
			} else if (response.status === 413) {
				toast.error('Die Dateien sind zu groß');
			} else if (response.status === 409 && isEdit) {
				toast.error('Die Abrechnung wurde inzwischen von jemand anderem geändert. Bitte neu öffnen und die Änderungen erneut eintragen');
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
	/** Fixed widths of the fields in the row of dates, payment type and pot, the pot takes the remaining space */
	const dateFieldClass = '@xl/field-group:w-36 @xl/field-group:shrink-0';
	const paymentTypeFieldClass = '@xl/field-group:w-36 @xl/field-group:shrink-0';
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
			<Field.Field data-invalid={!!shownError('purpose') || undefined}>
				<div class="flex items-center gap-1">
					<Field.Label for="receipt-purpose" class="w-auto">Verwendungszweck</Field.Label>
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
						id="receipt-purpose"
						bind:value={purpose}
						maxlength={PURPOSE_MAX_LENGTH}
						placeholder="z. B. Sommerfest Getränke"
						class="min-w-0 flex-1 text-base font-semibold"
						aria-invalid={!!shownError('purpose') || undefined}
						aria-required="true"
						autofocus={!isEdit}
					/>
					{#if !showComment}
						<Button variant="outline" class="shrink-0" onclick={() => (showComment = true)}>
							<PlusIcon />
							Kommentar
						</Button>
					{/if}
				</div>
				<Field.Error errors={toFieldErrors(shownError('purpose'))} />
			</Field.Field>

			{#if showComment}
				<Field.Field data-invalid={!!shownError('comment') || undefined}>
					<Field.Label for="receipt-comment">Kommentar</Field.Label>
					<!-- Added by the button, so the user wants to type right away; an existing comment is not focused -->
					<CountedTextarea
						id="receipt-comment"
						bind:value={comment}
						maxlength={COMMENT_MAX_LENGTH}
						rows={2}
						autofocus={!initialComment}
						aria-invalid={!!shownError('comment') || undefined}
					/>
					<Field.Error errors={toFieldErrors(shownError('comment'))} />
				</Field.Field>
			{/if}

			<!-- One row on wide panels: the dates and the payment type have fixed widths, the pot fills the rest -->
			<div class="grid gap-4 @sm/field-group:grid-cols-2 @xl/field-group:flex">
				<Field.Field class={dateFieldClass} data-invalid={!!shownError('receiptAt') || undefined}>
					<Field.Label for="receipt-date">Datum</Field.Label>
					<Input
						id="receipt-date"
						type="date"
						bind:value={receiptAt}
						aria-invalid={!!shownError('receiptAt') || undefined}
					/>
					<Field.Error errors={toFieldErrors(shownError('receiptAt'))} />
				</Field.Field>

				<Field.Field class={dateFieldClass} data-invalid={!!shownError('bookedAt') || undefined}>
					<div class="flex items-center gap-1">
						<Field.Label for="receipt-booked-at" class="w-auto">Buchungsdatum</Field.Label>
						<HelpHint label="Buchungsdatum">
							<p>Tag, an dem das Geld auf dem Konto bzw. in der Kasse gebucht wurde. Leer lassen, solange es noch nicht gebucht ist.</p>
						</HelpHint>
					</div>
					<Input
						id="receipt-booked-at"
						type="date"
						bind:value={bookedAt}
						aria-invalid={!!shownError('bookedAt') || undefined}
					/>
					<Field.Error errors={toFieldErrors(shownError('bookedAt'))} />
				</Field.Field>

				<Field.Field class={paymentTypeFieldClass}>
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

				{#if needsBudgetPot}
					<Field.Field
						class="min-w-0 @sm/field-group:col-span-2 @xl/field-group:flex-1"
						data-invalid={!!shownError('budgetPot') || undefined}
					>
						<Field.Label for="receipt-pot">Topf</Field.Label>
						<BudgetPotSelect
							id="receipt-pot"
							value={budgetPotKey}
							groups={selectableGroups}
							{otherPot}
							invalid={!!shownError('budgetPot')}
							onChange={(key) => {
								budgetPotKey = key;
								clearServerErrors();
							}}
						/>
						<Field.Error errors={toFieldErrors(shownError('budgetPot'))} />
					</Field.Field>
				{/if}

			</div>

			{#if needsApproval}
				<Alert.Root variant="warning">
					<TriangleAlertIcon />
					<Alert.Title>Diese Abrechnung muss freigegeben werden</Alert.Title>
					<Alert.Description>
						Der gewählte Topf hat einen Sperrvermerk. Bitte im Feld unten vermerken, durch wen und wann die Freigabe
						erteilt wurde.
					</Alert.Description>
				</Alert.Root>
			{/if}

			{#if showApprovalComment}
				<Field.Field data-invalid={!!shownError('approvalComment') || undefined}>
					<div class="flex items-center gap-1">
						<Field.Label for="receipt-approval-comment" class="w-auto">Freigabe (Sperrvermerk)</Field.Label>
						<HelpHint label="Sperrvermerk">
							<p>
								{needsApproval
									? 'Abrechnungen dieses Topfes müssen freigegeben werden. Hier wird die Freigabe vermerkt, z. B. durch wen und wann sie erteilt wurde.'
									: 'Der gewählte Topf erfordert keine Freigabe mehr. Der bisherige Vermerk bleibt erhalten, solange er nicht geleert wird.'}
							</p>
						</HelpHint>
					</div>
					<CountedTextarea
						id="receipt-approval-comment"
						bind:value={approvalComment}
						maxlength={APPROVAL_COMMENT_MAX_LENGTH}
						rows={2}
						aria-invalid={!!shownError('approvalComment') || undefined}
					/>
					<Field.Error errors={toFieldErrors(shownError('approvalComment'))} />
				</Field.Field>
			{/if}

		</Field.Group>

		<CorrespondentFields
			{accountingUnitKey}
			bind:correspondent
			label={correspondentLabel}
			{paymentType}
			errors={shownCorrespondentErrors}
			onSelect={clearServerErrors}
		/>


		<section class="flex flex-col gap-3" aria-labelledby="receipt-positions-heading">
			<h3 id="receipt-positions-heading" class="font-semibold">Positionen</h3>

			<div class="overflow-x-auto rounded-lg ring-1 ring-foreground/10">
				<Table.Root>
					<Table.Header>
						<Table.Row>
							<Table.Head class="min-w-[140px] pl-3">Beschreibung</Table.Head>
							<Table.Head class="w-[128px] min-w-[128px]">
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
							<Table.Head class="w-[100px]">
								<div class="flex items-center gap-1">
									Rechnung
									<HelpHint label="Rechnung">
										<p>
											Eine Rechnung oder ein Eigenbeleg als PDF, PNG oder JPG, höchstens 10 MB. Geplante Positionen werden
											beim Hinzufügen auf <ReceiptStateBadge state="Payable" /> gesetzt.
										</p>
										<p class="mt-2">
											{#if mobile.current}
												Ein Tippen auf die Datei lädt sie herunter.
											{:else}
												Ein Klick auf die Datei öffnet sie, Umschalt + Klick lädt sie herunter.
											{/if}
										</p>
									</HelpHint>
								</div>
							</Table.Head>
							<Table.Head class="w-[130px]">
								<div class="flex items-center gap-1">
									Status
									<HelpHint label="Status">
										<p><ReceiptStateBadge state="Planned" /> - Positionen bei denen bisher noch kein Geld geflossen ist, sie also nur geplant sind. Beträge können sich demanch noch frei ändern.</p>
										<p><ReceiptStateBadge state="Payable" /> - Positionen bei denen noch kein Geld des Haushalts geflossen ist, welche aber bereits von jemandem bezahlt / eingenommen wurden. Es existiert normalerweise bereits eine Rechnung oder Eigenbeleg und der Betrag ist fest.</p>
										<p><ReceiptStateBadge state="Booked" /> - Positionen bei denen Geld des Haushalts geflossen ist. Es wurde also bereits ein-/ausgezahlt.</p>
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
									<PositionInvoice
										files={row.files}
										positionNumber={index + 1}
										onOpen={openFile}
										onDownload={downloadFile}
										onAdd={(selected) => addInvoice(row, selected)}
										onRemove={(file) => (row.files = row.files.filter(({ key }) => key !== file.key))}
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
							<Table.Cell></Table.Cell>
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

		<ReceiptFilesSection
			{files}
			onOpen={openFile}
			onDownload={downloadFile}
			onAdd={(selected) => files.push(...createFormFiles(selected))}
			onRemove={(file) => (files = files.filter(({ key }) => key !== file.key))}
		/>

		{#if initialReceipt}
			<ReceiptSignaturesSection
				{accountingUnitKey}
				{fiscalYearKey}
				receipt={initialReceipt}
				{hasUnsavedChanges}
				onChanged={onSignaturesChanged}
			/>
		{/if}
	</div>

	<footer class="flex flex-wrap items-center gap-2 border-t px-6 py-4">
		<!-- The documents show the saved receipt, so there are none for a new one -->
		{#if initialReceipt}
			<ReceiptDocumentButton
				{accountingUnitKey}
				{fiscalYearKey}
				numbers={[initialReceipt.number]}
				documentType="Receipt"
				{hasUnsavedChanges}
			/>
			{#if initialReceipt.paymentType === 'Cash'}
				<ReceiptDocumentButton
					{accountingUnitKey}
					{fiscalYearKey}
					numbers={[initialReceipt.number]}
					documentType="CashPaymentOrder"
					{hasUnsavedChanges}
				/>
			{/if}
		{/if}
		<Button type="submit" class="ml-auto" disabled={saving}>
			{#if saving}<Spinner />{/if}
			{isEdit ? 'Speichern' : 'Erstellen'}
		</Button>
	</footer>
</form>
