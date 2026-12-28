<script lang="ts">
	import FileCheckIcon from '@lucide/svelte/icons/file-check';
	import FileUpIcon from '@lucide/svelte/icons/file-up';
	import XIcon from '@lucide/svelte/icons/x';
	import FileSelectButton from '#lib/components/FileSelectButton.svelte';
	import { Button } from '#lib/components/ui/button/index.js';
	import ReceiptFileButton from './ReceiptFileButton.svelte';
	import { RECEIPT_FILE_ACCEPT, type FormFile } from './receipt-files.js';

	interface Props {
		files: FormFile[];
		/** Starts at 1 */
		positionNumber: number;
		onOpen: (file: FormFile) => void;
		onDownload: (file: FormFile) => Promise<void>;
		onAdd: (files: File[]) => void;
		onRemove: (file: FormFile) => void;
	}

	let { files, positionNumber, onOpen, onDownload, onAdd, onRemove }: Props = $props();
</script>

{#each files as file (file.key)}
	<div class="flex items-center">
		<ReceiptFileButton {file} {onOpen} {onDownload} variant="ghost" size="icon-sm">
			<FileCheckIcon />
		</ReceiptFileButton>
		<Button
			type="button"
			variant="ghost"
			size="icon-sm"
			class="text-muted-foreground"
			aria-label={`Rechnung der Position ${positionNumber} entfernen`}
			title="Rechnung entfernen"
			onclick={() => onRemove(file)}
		>
			<XIcon />
		</Button>
	</div>
{:else}
	<FileSelectButton
		label={`Rechnung zu Position ${positionNumber} hinzufügen`}
		title="Rechnung hinzufügen"
		accept={RECEIPT_FILE_ACCEPT}
		variant="outline"
		size="icon-sm"
		onSelect={onAdd}
	>
		<FileUpIcon />
	</FileSelectButton>
{/each}
