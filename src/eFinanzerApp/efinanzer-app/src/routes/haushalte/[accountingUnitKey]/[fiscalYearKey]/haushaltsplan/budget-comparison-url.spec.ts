import { describe, expect, test } from 'vitest';
import {
	decodeComparisonState,
	DEFAULT_COMPARISON_COLUMNS,
	encodeComparisonState,
	nonDefaultColumns,
	type ComparisonUrlState
} from './budget-comparison-url';

/** The JSON a parameter value holds */
const jsonOf = (value: string | undefined) =>
	value === undefined ? undefined : atob(value.replaceAll('-', '+').replaceAll('_', '/'));

const toParam = (json: unknown) => btoa(JSON.stringify(json)).replace(/=+$/, '');

describe('encodeComparisonState', () => {
	test('needs no parameter while everything is the default', () => {
		expect(encodeComparisonState({ plans: [] }, '2027')).toBeUndefined();
	});

	test('stores a plan of the same Haushaltsjahr with the default columns as its key only', () => {
		const value = encodeComparisonState(
			{ plans: [{ fiscalYearKey: '2027', key: 'N1', columns: DEFAULT_COMPARISON_COLUMNS }] },
			'2027'
		);
		expect(jsonOf(value)).toBe('{"p":["N1"]}');
	});

	test('stores columns as one character each and the Haushaltsjahr only if it differs', () => {
		const value = encodeComparisonState(
			{
				referenceColumns: ['amount', 'completedBalance'],
				plans: [
					{ fiscalYearKey: '2027', key: 'N1', columns: ['amount', 'plannedBalance'] },
					{ fiscalYearKey: '2026', key: 'HP', columns: DEFAULT_COMPARISON_COLUMNS }
				]
			},
			'2027'
		);
		expect(jsonOf(value)).toBe('{"c":"ae","p":[["N1","ap"],["HP","","2026"]]}');
	});

	test('only uses characters that need no escaping in a URL', () => {
		const value = encodeComparisonState(
			{ plans: [{ fiscalYearKey: '2026', key: 'H>?~', columns: ['description', 'payableBalance'] }] },
			'2027'
		);
		expect(value).toMatch(/^[A-Za-z0-9_-]+$/);
	});
});

describe('decodeComparisonState', () => {
	test('restores what was encoded', () => {
		const state: ComparisonUrlState = {
			referenceColumns: ['description', 'amount', 'payableBalance'],
			plans: [
				{ fiscalYearKey: '2027', key: 'N1', columns: ['amount', 'difference', 'completedBalance'] },
				{ fiscalYearKey: '2026', key: 'HP', columns: DEFAULT_COMPARISON_COLUMNS },
				{ fiscalYearKey: '2027', key: 'N2', columns: DEFAULT_COMPARISON_COLUMNS }
			]
		};
		expect(decodeComparisonState(encodeComparisonState(state, '2027') ?? null, '2027')).toEqual(state);
	});

	test('is undefined without a readable parameter', () => {
		expect(decodeComparisonState(null, '2027')).toBeUndefined();
		expect(decodeComparisonState('kein base64!', '2027')).toBeUndefined();
		expect(decodeComparisonState(toParam('text'), '2027')).toBeUndefined();
	});

	test('leaves out what it does not understand', () => {
		const state = decodeComparisonState(toParam({ c: 'dx', p: ['N1', 5, ['', 'a'], ['N1'], ['N2', 'x?']] }), '2027');

		// The budget of the page always shows its amounts and never a difference
		expect(state?.referenceColumns).toEqual(['amount']);
		// Duplicates and plans without key are dropped, unknown columns fall back to the default
		expect(state?.plans).toEqual([
			{ fiscalYearKey: '2027', key: 'N1', columns: DEFAULT_COMPARISON_COLUMNS },
			{ fiscalYearKey: '2027', key: 'N2', columns: DEFAULT_COMPARISON_COLUMNS }
		]);
	});
});

test('nonDefaultColumns is undefined for the default columns', () => {
	expect(nonDefaultColumns(['amount', 'difference'], DEFAULT_COMPARISON_COLUMNS)).toBeUndefined();
	expect(nonDefaultColumns(['amount'], DEFAULT_COMPARISON_COLUMNS)).toEqual(['amount']);
});
