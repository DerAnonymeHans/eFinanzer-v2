import apiClient from '#lib/api/client.js';
import { useDataLoader, type LoadFunctionResult } from '#lib/api/data-loading.svelte.js';
import type { Receipt } from '#lib/api/types.js';
import { saveFile } from './receipt-documents.js';

// Mirrors ReceiptFileValidation in the backend
const EXTENSIONS = ['.pdf', '.png', '.jpg', '.jpeg'];
const MAX_SIZE_IN_BYTES = 5 * 1024 * 1024;
export const MAX_TOTAL_SIZE_IN_BYTES = 30 * 1024 * 1024;

/** For the `accept` attribute of a file input */
export const RECEIPT_FILE_ACCEPT = EXTENSIONS.join(',');

/** A saved file, or a new one that is uploaded when the receipt is saved */
export interface FormFile {
	/** Unique in the receipt. Also the name of the form field of a new file. */
	key: string;
	name: string;
	size: number;
	/** Only of a saved file */
	id?: number;
	/** Only of a new file */
	upload?: File;
}

export function toFormFile(file: Receipt['files'][number]): FormFile {
	return { key: `saved-${file.fileName}`, id: Number(file.id), name: file.fileName, size: Number(file.sizeInBytes) };
}

export function validateReceiptFile(file: File): string | undefined {
	const name = file.name.toLowerCase();
	if (!EXTENSIONS.some((extension) => name.endsWith(extension))) return 'Nur PDF-, PNG- oder JPG-Dateien';
	if (file.size === 0) return 'Die Datei ist leer';
	if (file.size > MAX_SIZE_IN_BYTES) return 'Höchstens 10 MB';
	return undefined;
}

export function formatFileSize(bytes: number): string {
	const [value, unit] = bytes < 1024 * 1024 ? [Math.ceil(bytes / 1024), 'KB'] : [bytes / 1024 / 1024, 'MB'];
	return `${value.toLocaleString('de-DE', { maximumFractionDigits: 1 })} ${unit}`;
}

export interface SavedReceiptKeys {
	accountingUnitKey: string;
	fiscalYearKey: string;
	number: string;
}

/** A file shown in the viewer. New files have no receipt they could be loaded from. */
export interface ViewedFile {
	file: FormFile;
	receipt?: SavedReceiptKeys;
	/** Asked when downloading, as the description of the position may change until then */
	getDownloadName: () => string;
}

export const isPdf = (fileName: string) => fileName.toLowerCase().endsWith('.pdf');

/** Set by the extension, so that no other content is ever shown, e.g. HTML */
function withContentType(content: Blob, fileName: string): Blob {
	const type = isPdf(fileName) ? 'application/pdf' : fileName.toLowerCase().endsWith('.png') ? 'image/png' : 'image/jpeg';
	return new Blob([content], { type });
}

const LOAD_FAILURE_MESSAGE = 'Die Datei konnte nicht geladen werden';

/** Loads a saved file from the API, a new one is already here */
async function fetchReceiptFile({ file, receipt }: ViewedFile): LoadFunctionResult<Blob> {
	if (file.upload) return { value: withContentType(file.upload, file.name) };
	if (!receipt) return { error: LOAD_FAILURE_MESSAGE };
	const { data, response } = await apiClient.GET('/api/manage-receipts/get-receipt-file', {
		params: { query: { ...receipt, fileName: file.name } },
		parseAs: 'blob'
	});
	if (response.ok && data) return { value: withContentType(data as Blob, file.name) };
	return { error: response.status === 404 ? 'Die Datei existiert nicht mehr' : response };
}

export const useReceiptFileLoader = () => useDataLoader(fetchReceiptFile, LOAD_FAILURE_MESSAGE);

/** Returns a message if it failed */
export async function downloadReceiptFile(viewed: ViewedFile): Promise<string | undefined> {
	const loader = useReceiptFileLoader();
	await loader.load(viewed);
	if (loader.value) saveFile(loader.value, viewed.getDownloadName());
	return loader.error;
}

const ESCAPED_MAX_LENGTH = 80;
const TRANSLITERATIONS: Record<string, string> = { ä: 'ae', ö: 'oe', ü: 'ue', Ä: 'Ae', Ö: 'Oe', Ü: 'Ue', ß: 'ss', ẞ: 'SS' };

/** Transliterates umlauts and replaces everything else that may be a problem in file names by '-' */
function escapeName(value: string, fallback: string): string {
	const escaped = value
		// macOS writes umlauts as a letter followed by the dots
		.normalize('NFC')
		.replace(/[äöüÄÖÜßẞ]/g, (letter) => TRANSLITERATIONS[letter])
		.normalize('NFD')
		.replace(/\p{Mn}/gu, '')
		.replace(/[^a-zA-Z0-9_-]+/g, '-')
		.replace(/^[-_]+/, '')
		.slice(0, ESCAPED_MAX_LENGTH)
		.replace(/[-_]+$/, '');
	return escaped || fallback;
}

/**
 * `{accounting unit}_{fiscal year}_{receipt number}_Rechnung_{position}` for files of a position, else
 * `{accounting unit}_{fiscal year}_{receipt number}_{file name}`. Duplicates get a number. By file key.
 */
export function getDownloadNames(
	receipt: SavedReceiptKeys,
	receiptFiles: FormFile[],
	positions: { description: string; files: FormFile[] }[]
): Map<string, string> {
	const prefix = `${receipt.accountingUnitKey}_${receipt.fiscalYearKey}_${receipt.number}`;
	const names = new Map<string, string>();
	const usedNames = new Set<string>();

	function add(file: FormFile, name: string) {
		const extension = file.name.slice(file.name.lastIndexOf('.')).toLowerCase();
		let unique = name + extension;
		for (let i = 2; usedNames.has(unique.toLowerCase()); i++) unique = `${name}_${i}${extension}`;
		usedNames.add(unique.toLowerCase());
		names.set(file.key, unique);
	}

	for (const file of receiptFiles)
		add(file, `${prefix}_${escapeName(file.name.slice(0, file.name.lastIndexOf('.')), 'Datei')}`);
	for (const { description, files } of positions)
		for (const file of files) add(file, `${prefix}_Rechnung_${escapeName(description, 'Position')}`);
	return names;
}
