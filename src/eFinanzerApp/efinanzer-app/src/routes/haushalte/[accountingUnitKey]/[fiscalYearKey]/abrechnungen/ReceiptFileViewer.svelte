<script lang="ts">
	import { fly } from 'svelte/transition';
	import DownloadIcon from '@lucide/svelte/icons/download';
	import XIcon from '@lucide/svelte/icons/x';
	import { Button } from '#lib/components/ui/button/index.js';
	import ErrorAlert from '#lib/components/ErrorAlert.svelte';
	import PageSpinner from '#lib/components/PageSpinner.svelte';
	import { saveFile } from './receipt-documents.js';
	import { isPdf, useReceiptFileLoader, type ViewedFile } from './receipt-files.js';

	interface Props {
		viewed: ViewedFile;
		onClose: () => void;
	}

	let { viewed, onClose }: Props = $props();

	const TITLE_ID = 'receipt-file-viewer-title';

	const loader = useReceiptFileLoader();
	$effect(() => void loader.load(viewed));

	const loaded = $derived(loader.loading ? undefined : loader.value);
	let url = $state<string>();
	$effect(() => {
		if (!loaded) return;
		const objectUrl = URL.createObjectURL(loaded);
		url = objectUrl;
		return () => {
			url = undefined;
			URL.revokeObjectURL(objectUrl);
		};
	});
</script>

<!-- Below the receipt panel (z-40), whose left edge is at 50vw, and slides out from underneath it -->
<div
	class="fixed top-8 right-[calc(50vw-1px)] bottom-8 z-30 flex w-[42vw] flex-col overflow-hidden rounded-l-2xl border bg-popover text-popover-foreground shadow-2xl"
	role="dialog"
	aria-labelledby={TITLE_ID}
	transition:fly={{ x: '100%', opacity: 1, duration: 250 }}
>
	<header class="flex items-center gap-1 border-b py-3 pr-3.5 pl-6">
		<h2 id={TITLE_ID} class="min-w-0 flex-1 truncate font-semibold" title={viewed.file.name}>{viewed.file.name}</h2>
		<Button
			variant="ghost"
			size="icon-sm"
			aria-label="Datei herunterladen"
			title="Herunterladen"
			disabled={!loaded}
			onclick={() => loaded && saveFile(loaded, viewed.getDownloadName())}
		>
			<DownloadIcon />
		</Button>
		<Button variant="ghost" size="icon-sm" aria-label="Datei schließen" title="Schließen" onclick={onClose}>
			<XIcon />
		</Button>
	</header>

	{#if loader.error && !loader.loading}
		<div class="p-6"><ErrorAlert message={loader.error} onRetry={() => void loader.load(viewed)} /></div>
	{:else if !url}
		<PageSpinner />
	{:else if !isPdf(viewed.file.name)}
		<div class="min-h-0 flex-1 overflow-auto bg-muted p-4">
			<img src={url} alt={viewed.file.name} class="mx-auto max-w-full" />
		</div>
	{:else if navigator.pdfViewerEnabled}
		<!-- Without the toolbar of Chrome and Edge, its download button would not use the download name -->
		<iframe src={`${url}#toolbar=0`} title={viewed.file.name} class="min-h-0 w-full flex-1"></iframe>
	{:else}
		<p class="p-6 text-muted-foreground">Dieser Browser kann keine PDFs anzeigen, die Datei kann nur heruntergeladen werden.</p>
	{/if}
</div>
