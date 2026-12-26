<script lang="ts" module>
	import type { ReceiptDocumentType } from '#lib/api/types.js';

	const labels: Record<ReceiptDocumentType, string> = {
		Receipt: 'PDF',
		CashPaymentOrder: 'Zahlungsanweisung'
	};
</script>

<script lang="ts">
	import { toast } from 'svelte-sonner';
	import DownloadIcon from '@lucide/svelte/icons/download';
	import { Button, type ButtonSize } from '#lib/components/ui/button/index.js';
	import { Spinner } from '#lib/components/ui/spinner/index.js';
	import { downloadReceiptDocuments, type ReceiptDocumentsRequest } from './receipt-documents.js';

	interface Props extends ReceiptDocumentsRequest {
		/** The API renders the saved receipt, so changes in the form are missing in the PDF */
		hasUnsavedChanges?: boolean;
		size?: ButtonSize;
	}

	let { accountingUnitKey, fiscalYearKey, numbers, documentType, hasUnsavedChanges = false, size }: Props = $props();

	let loading = $state(false);

	async function download() {
		const unsavedChanges = hasUnsavedChanges;

		loading = true;
		try {
			const { downloadedCount, error } = await downloadReceiptDocuments({
				accountingUnitKey,
				fiscalYearKey,
				numbers,
				documentType
			});
			if (error) toast.error(error);
			if (downloadedCount > 0 && unsavedChanges)
				toast.warning('Nicht gespeicherte Änderungen sind im PDF nicht enthalten');
		} catch {
			toast.error('Der Download ist fehlgeschlagen');
		} finally {
			loading = false;
		}
	}
</script>

<Button variant="outline" {size} disabled={loading} onclick={download}>
	{#if loading}<Spinner />{:else}<DownloadIcon />{/if}
	{labels[documentType]}
</Button>
