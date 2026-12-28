<script lang="ts" module>
	import apiClient from '#lib/api/client.js';
	import type { LoadFunctionResult } from '#lib/api/data-loading.svelte.js';
	import type { ReceiptSignature } from '#lib/api/types.js';

	async function fetchSignatures(
		accountingUnitKey: string,
		fiscalYearKey: string,
		number: string
	): LoadFunctionResult<ReceiptSignature[]> {
		const { data, response } = await apiClient.GET('/api/manage-receipts/list-receipt-signatures', {
			params: { query: { accountingUnitKey, fiscalYearKey, number } }
		});
		return response.ok && data ? { value: data } : { error: response };
	}
</script>

<script lang="ts">
	import { toast } from 'svelte-sonner';
	import CircleCheckIcon from '@lucide/svelte/icons/circle-check';
	import SignatureIcon from '@lucide/svelte/icons/signature';
	import TriangleAlertIcon from '@lucide/svelte/icons/triangle-alert';
	import type { Receipt, ReceiptDocumentType } from '#lib/api/types.js';
	import { useDataLoader } from '#lib/api/data-loading.svelte.js';
	import { isApiError } from '#lib/api/errors.js';
	import { getAuth } from '#lib/auth/auth.svelte.js';
	import { confirm } from '#lib/components/confirm-dialog/confirmDialog.svelte.js';
	import ErrorAlert from '#lib/components/ErrorAlert.svelte';
	import { Button } from '#lib/components/ui/button/index.js';
	import { Skeleton } from '#lib/components/ui/skeleton/index.js';
	import { useUserAccess } from '#lib/stores/user-access.svelte.js';
	import { formatDateTime } from '#lib/texts/date-time.js';
	import { documentTitles, getDocumentTypes, signatureSlots, type SignatureSlot } from './receipt-signatures.js';

	interface Props {
		accountingUnitKey: string;
		fiscalYearKey: string;
		/** The saved receipt, which is what gets signed */
		receipt: Receipt;
		hasUnsavedChanges: boolean;
		/** Called after a signature was added or withdrawn */
		onChanged?: () => void;
	}

	let { accountingUnitKey, fiscalYearKey, receipt, hasUnsavedChanges, onChanged }: Props = $props();

	const auth = getAuth();
	const userAccess = useUserAccess();
	const userRoles = $derived(
		userAccess.value?.accountingUnits.find((unit) => unit.key === accountingUnitKey)?.accountingUnitRoles ?? []
	);

	const signaturesLoader = useDataLoader(fetchSignatures, 'Unterschriften konnten nicht geladen werden');
	const load = () => signaturesLoader.load(accountingUnitKey, fiscalYearKey, receipt.number);

	$effect(() => {
		void load();
	});

	const signatures = $derived(signaturesLoader.value ?? []);
	const findSignature = (documentType: ReceiptDocumentType, slot: SignatureSlot) =>
		signatures.find((other) => other.documentType === documentType && other.signatureType === slot.signatureType);

	/** Everyone signs a document only once */
	const canSign = (documentType: ReceiptDocumentType, slot: SignatureSlot) =>
		slot.roles.some((role) => userRoles.includes(role)) &&
		!signatures.some((other) => other.documentType === documentType && other.userId === auth.username);

	const canSignAny = $derived(
		getDocumentTypes(receipt.paymentType).some((documentType) =>
			signatureSlots[documentType].some((slot) => !findSignature(documentType, slot) && canSign(documentType, slot))
		)
	);

	function signFailureText(status: number, error: unknown): string {
		if (isApiError(error, 'ReceiptChangedError'))
			return 'Die Abrechnung wurde inzwischen geändert. Bitte neu öffnen und prüfen';
		if (isApiError(error, 'SignatureSlotTakenError')) return 'Hier hat inzwischen schon jemand unterschrieben';
		if (isApiError(error, 'DocumentAlreadySignedError')) return 'Du hast dieses Dokument bereits unterschrieben';
		if (isApiError(error, 'ReceiptFileAlteredError') || isApiError(error, 'LoadReceiptFileError'))
			return 'Eine Datei der Abrechnung fehlt oder ist beschädigt, daher kann nicht unterschrieben werden';
		if (status === 403) return 'Für diese Unterschrift fehlt die Berechtigung';
		if (status === 404) return 'Die Abrechnung existiert nicht mehr';
		return `Unterschreiben ist fehlgeschlagen (HTTP ${status})`;
	}

	async function sign(documentType: ReceiptDocumentType, { signatureType }: SignatureSlot) {
		try {
			const { response, error } = await apiClient.POST('/api/manage-receipts/sign-receipt', {
				params: { query: { accountingUnitKey, fiscalYearKey, number: receipt.number } },
				body: { documentType, signatureType, updatedAt: receipt.updatedAt }
			});
			if (response.ok) toast.success(`${documentTitles[documentType]} wurde unterschrieben`);
			else toast.error(signFailureText(response.status, error));
		} catch {
			toast.error('Unterschreiben ist fehlgeschlagen');
		}
		await refresh();
	}

	async function withdraw(documentType: ReceiptDocumentType, { signatureType }: SignatureSlot) {
		try {
			const { response } = await apiClient.POST('/api/manage-receipts/withdraw-receipt-signature', {
				params: { query: { accountingUnitKey, fiscalYearKey, number: receipt.number } },
				body: { documentType, signatureType }
			});
			// With 404 it is already gone
			if (response.ok || response.status === 404) toast.success('Unterschrift wurde zurückgezogen');
			else toast.error(`Unterschrift konnte nicht zurückgezogen werden (HTTP ${response.status})`);
		} catch {
			toast.error('Unterschrift konnte nicht zurückgezogen werden');
		}
		await refresh();
	}

	// After failures too, someone else may have changed the signatures
	async function refresh() {
		onChanged?.();
		await load();
	}

	function confirmSign(documentType: ReceiptDocumentType, slot: SignatureSlot) {
		confirm({
			title: `${documentTitles[documentType]} ${receipt.number} unterschreiben?`,
			description: `Du unterschreibst als „${slot.label}“ mit deinem Namen (${auth.displayName}) und bestätigst, dass du die Angaben und Dateien geprüft hast.`,
			confirmText: 'Unterschreiben',
			onConfirm: () => sign(documentType, slot)
		});
	}

	function confirmWithdraw(documentType: ReceiptDocumentType, slot: SignatureSlot) {
		confirm({
			title: 'Unterschrift zurückziehen?',
			description: `Deine Unterschrift als „${slot.label}“ auf dem Dokument „${documentTitles[documentType]}“ gilt dann nicht mehr.`,
			confirmText: 'Zurückziehen',
			destructive: true,
			onConfirm: () => withdraw(documentType, slot)
		});
	}
</script>

<section class="flex flex-col gap-3" aria-labelledby="receipt-signatures-heading">
	<div>
		<h3 id="receipt-signatures-heading" class="font-semibold">Unterschriften</h3>
		{#if hasUnsavedChanges && canSignAny}
			<p class="text-sm text-muted-foreground">Zum Unterschreiben bitte zuerst die Änderungen speichern</p>
		{/if}
	</div>

	{#if signaturesLoader.error}
		<ErrorAlert message={signaturesLoader.error} onRetry={() => void load()} />
	{:else}
		{#each getDocumentTypes(receipt.paymentType) as documentType (documentType)}
			{@const title = documentTitles[documentType]}
			<div class="rounded-lg ring-1 ring-foreground/10" role="group" aria-label={`Unterschriften ${title}`}>
				<h4 class="border-b bg-muted/50 px-3 py-2 text-sm font-medium">{title}</h4>
				<div class="grid divide-y sm:auto-cols-fr sm:grid-flow-col sm:divide-x sm:divide-y-0">
					{#each signatureSlots[documentType] as slot (slot.signatureType)}
						{@const signature = findSignature(documentType, slot)}
						<div class="flex min-h-24 flex-col gap-1 p-3 text-sm" role="group" aria-label={slot.label}>
							<span class="text-xs text-muted-foreground">{slot.label}</span>
							{#if signaturesLoader.initialLoading}
								<Skeleton class="h-4 w-32" />
							{:else if signature}
								<span class="flex items-center gap-1.5 font-medium">
									{#if signature.isValid}
										<CircleCheckIcon class="size-4 shrink-0 text-emerald-600 dark:text-emerald-400" />
									{:else}
										<TriangleAlertIcon class="size-4 shrink-0 text-destructive" />
									{/if}
									<span class="min-w-0 break-words">{signature.userName}</span>
								</span>
								<span class="text-muted-foreground">{formatDateTime(signature.signedAt)}</span>
								{#if !signature.isValid}
									<span class="text-destructive">Ungültig: Unterschrift oder Abrechnung wurde verändert</span>
								{/if}
								{#if signature.userId === auth.username}
									<Button
										variant="link"
										size="sm"
										class="mt-auto h-auto self-start p-0 text-muted-foreground"
										onclick={() => confirmWithdraw(documentType, slot)}
									>
										Zurückziehen
									</Button>
								{/if}
							{:else}
								<span class="text-destructive">Unterschrift fehlt</span>
								{#if canSign(documentType, slot)}
									<Button
										variant="outline"
										size="sm"
										class="mt-auto self-start"
										disabled={hasUnsavedChanges}
										aria-label={`${title} als ${slot.label} unterschreiben`}
										onclick={() => confirmSign(documentType, slot)}
									>
										<SignatureIcon />
										Unterschreiben
									</Button>
								{/if}
							{/if}
						</div>
					{/each}
				</div>
			</div>
		{/each}
	{/if}
</section>
