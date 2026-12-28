import { zipSync } from 'fflate';
import apiClient from '#lib/api/client.js';
import { isApiError } from '#lib/api/errors.js';
import type { ReceiptDocumentType } from '#lib/api/types.js';

/** Start of the names of the downloaded files */
const fileNamePrefixes: Record<ReceiptDocumentType, { one: string; many: string }> = {
	Receipt: { one: 'Abrechnung', many: 'Abrechnungen' },
	CashPaymentOrder: { one: 'Zahlungsanweisung', many: 'Zahlungsanweisungen' }
};

/** The API compiles only a few documents at once for all users, a large selection must not take all of them */
const MAX_PARALLEL_REQUESTS = 3;

export interface ReceiptDocumentsRequest {
	accountingUnitKey: string;
	fiscalYearKey: string;
	/** Numbers of the saved receipts */
	numbers: string[];
	documentType: ReceiptDocumentType;
}

interface RenderFailure {
	number: string;
	reason: string;
}

async function renderDocument(
	{ accountingUnitKey, fiscalYearKey, documentType }: ReceiptDocumentsRequest,
	number: string
): Promise<{ content: Blob } | { reason: string }> {
	try {
		const { data, response, error } = await apiClient.GET('/api/manage-receipts/render-receipt-document', {
			params: { query: { accountingUnitKey, fiscalYearKey, number, documentType } },
			parseAs: 'blob'
		});
		if (response.ok && data) return { content: data };
		if (isApiError(error, 'NotFoundError') && error.entity === 'ReceiptTemplate')
			return { reason: 'Für dieses Dokument ist keine Vorlage hinterlegt' };
		if (response.status === 404) return { reason: 'Die Abrechnung existiert nicht mehr' };
		if (response.status === 403) return { reason: 'Die Berechtigung fehlt' };
		if (isApiError(error, 'TypstCompilationError')) return { reason: 'Die Vorlage ist fehlerhaft' };
		return { reason: `HTTP ${response.status}` };
	} catch {
		return { reason: 'Der Server ist nicht erreichbar' };
	}
}

export function saveFile(content: Blob, fileName: string) {
	const url = URL.createObjectURL(content);
	const link = document.createElement('a');
	link.href = url;
	link.download = fileName;
	link.click();
	// Revoked later, some browsers only start reading the file after the click
	setTimeout(() => URL.revokeObjectURL(url), 10_000);
}

function failureMessage(failures: RenderFailure[], totalCount: number): string | undefined {
	if (failures.length === 0) return undefined;
	const reasons = new Set(failures.map((failure) => failure.reason));
	const reason = reasons.size === 1 ? `: ${failures[0].reason}` : '';
	if (totalCount === 1) return `PDF konnte nicht erstellt werden${reason}`;
	if (failures.length === totalCount) return `Die PDFs konnten nicht erstellt werden${reason}`;
	const numbers = failures.map((failure) => failure.number).join(', ');
	return `${failures.length} von ${totalCount} PDFs konnten nicht erstellt werden (${numbers})${reason}`;
}

/**
 * Renders a document for each receipt and downloads them: a single receipt as a PDF, several ones as a ZIP file, as
 * browsers block or ask about many downloads at once. Documents that could not be rendered are left out.
 */
export async function downloadReceiptDocuments(
	request: ReceiptDocumentsRequest
): Promise<{ downloadedCount: number; error?: string }> {
	const { accountingUnitKey, fiscalYearKey, documentType } = request;
	const numbers = [...request.numbers];
	const prefix = fileNamePrefixes[documentType];
	const yearName = `${accountingUnitKey}-${fiscalYearKey}`;

	const documents: { fileName: string; content: Blob }[] = [];
	const failures: RenderFailure[] = [];
	const queue = [...numbers];
	async function renderNext() {
		for (let number = queue.shift(); number !== undefined; number = queue.shift()) {
			const result = await renderDocument(request, number);
			if ('content' in result)
				documents.push({ fileName: `${prefix.one}-${yearName}-${number}.pdf`, content: result.content });
			else failures.push({ number, reason: result.reason });
		}
	}
	await Promise.all(Array.from({ length: MAX_PARALLEL_REQUESTS }, renderNext));

	if (numbers.length === 1 && documents.length === 1) {
		saveFile(documents[0].content, documents[0].fileName);
	} else if (documents.length > 0) {
		const files: Record<string, Uint8Array> = {};
		for (const { fileName, content } of documents) files[fileName] = new Uint8Array(await content.arrayBuffer());
		// Not compressed, PDFs already are
		const zip = zipSync(files, { level: 0 });
		saveFile(new Blob([zip], { type: 'application/zip' }), `${prefix.many}-${yearName}.zip`);
	}
	return { downloadedCount: documents.length, error: failureMessage(failures, numbers.length) };
}
