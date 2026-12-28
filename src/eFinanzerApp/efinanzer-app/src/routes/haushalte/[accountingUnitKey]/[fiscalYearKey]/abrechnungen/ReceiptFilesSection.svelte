<script lang="ts">
	import PlusIcon from '@lucide/svelte/icons/plus';
	import Trash2Icon from '@lucide/svelte/icons/trash-2';
	import FileSelectButton from '#lib/components/FileSelectButton.svelte';
	import { Button } from '#lib/components/ui/button/index.js';
	import ReceiptFileButton from './ReceiptFileButton.svelte';
	import { formatFileSize, RECEIPT_FILE_ACCEPT, type FormFile } from './receipt-files.js';

	interface Props {
		files: FormFile[];
		onOpen: (file: FormFile) => void;
		onDownload: (file: FormFile) => Promise<void>;
		onAdd: (files: File[]) => void;
		onRemove: (file: FormFile) => void;
	}

	let { files, onOpen, onDownload, onAdd, onRemove }: Props = $props();
</script>

<section class="flex flex-col gap-3" aria-labelledby="receipt-files-heading">
	<div class="flex items-center justify-between gap-2">
		<div>
			<h3 id="receipt-files-heading" class="font-semibold">Weitere Dateien</h3>
			<p class="text-sm text-muted-foreground">PDF, PNG oder JPG, höchstens 10 MB pro Datei</p>
		</div>
		<FileSelectButton
			label="Datei hinzufügen"
			accept={RECEIPT_FILE_ACCEPT}
			variant="outline"
			size="sm"
			multiple
			onSelect={onAdd}
		>
			<PlusIcon />
			Datei
		</FileSelectButton>
	</div>

	{#if files.length > 0}
		<ul class="divide-y rounded-lg ring-1 ring-foreground/10">
			{#each files as file (file.key)}
				<li class="flex items-center gap-2 py-1.5 pr-2 pl-3 text-sm">
					<div class="flex min-w-0 flex-1">
						<ReceiptFileButton {file} {onOpen} {onDownload} variant="link" class="min-w-0 shrink px-0 font-normal text-foreground">
							<span class="truncate">{file.name}</span>
						</ReceiptFileButton>
					</div>
					<span class="shrink-0 text-muted-foreground">
						{file.id === undefined ? 'Noch nicht gespeichert' : formatFileSize(file.size)}
					</span>
					<Button
						type="button"
						variant="ghost"
						size="icon-sm"
						class="text-destructive hover:bg-destructive/10 hover:text-destructive"
						aria-label={`${file.name} entfernen`}
						title="Entfernen"
						onclick={() => onRemove(file)}
					>
						<Trash2Icon />
					</Button>
				</li>
			{/each}
		</ul>
	{/if}
</section>
