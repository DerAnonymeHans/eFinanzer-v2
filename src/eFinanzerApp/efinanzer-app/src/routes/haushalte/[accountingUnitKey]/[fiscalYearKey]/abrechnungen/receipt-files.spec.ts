import { expect, test, vi } from 'vitest';
import { getDownloadNames, type FormFile } from './receipt-files.js';

vi.mock('#lib/api/client.js', () => ({ default: {} }));

const receipt = { accountingUnitKey: 'fsr', fiscalYearKey: '2026', number: 'A1B' };
const file = (name: string): FormFile => ({ key: name, name, size: 1 });
const names = (files: string[], positions: [description: string, ...files: string[]][] = []) => [
	...getDownloadNames(
		receipt,
		files.map(file),
		positions.map(([description, ...names]) => ({ description, files: names.map(file) }))
	).values()
];

test('names files of the receipt after their upload name', () => {
	expect(names(['Protokoll März.pdf', 'a.b.PDF', '???.png'])).toEqual([
		'fsr_2026_A1B_Protokoll-Maerz.pdf',
		'fsr_2026_A1B_a-b.pdf',
		'fsr_2026_A1B_Datei.png'
	]);
});

test('names invoices after their position and numbers duplicates', () => {
	expect(
		names(
			['scan.pdf'],
			[
				['Getränke & Eis (Größe L)', 'scan_2.pdf', 'Scan_3.PDF'],
				['../..', 'foto.jpg'],
				['Getränke / Eis Größe L', 'scan_4.pdf', 'bild.png']
			]
		)
	).toEqual([
		'fsr_2026_A1B_scan.pdf',
		'fsr_2026_A1B_Rechnung_Getraenke-Eis-Groesse-L.pdf',
		'fsr_2026_A1B_Rechnung_Getraenke-Eis-Groesse-L_2.pdf',
		'fsr_2026_A1B_Rechnung_Position.jpg',
		'fsr_2026_A1B_Rechnung_Getraenke-Eis-Groesse-L_3.pdf',
		'fsr_2026_A1B_Rechnung_Getraenke-Eis-Groesse-L.png'
	]);
});

test('handles decomposed umlauts, accents and long names', () => {
	expect(names(['Ma\u0308rz Café.pdf', `${'a'.repeat(100)}.pdf`])).toEqual([
		'fsr_2026_A1B_Maerz-Cafe.pdf',
		`fsr_2026_A1B_${'a'.repeat(80)}.pdf`
	]);
});
