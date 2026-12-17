import { describe, expect, test } from 'vitest';
import {
	buildLayout,
	createIncomeGroupRows,
	createRowKey,
	DEFAULT_GROUP_KEY,
	OTHER_POTS_GROUP_NAME,
	toGroupRows,
	type BudgetGroupRow,
	type BudgetTableLayout
} from './budget-rows';
import { potBalances } from '#lib/components/budget-table/budget-test-data.js';

/** Groups by group key with the keys of their pots, e.g. { G1: ['A', 'B'] } */
function groups(potKeysByGroupKey: Record<string, string[]>): BudgetGroupRow[] {
	return Object.entries(potKeysByGroupKey).map(([key, potKeys]) => ({
		rowKey: createRowKey(),
		key,
		keyManual: true,
		name: `Gruppe ${key}`,
		description: null,
		pots: potKeys.map((potKey) => ({
			rowKey: createRowKey(),
			key: potKey,
			keyManual: true,
			keyLocked: true,
			fixed: false,
			name: `Topf ${potKey}`,
			description: null,
			amount: '0',
			doReceiptsRequireApproval: false,
			cappedByKey: null
		}))
	}));
}

/** The layout as group names with their pot keys, or the pot keys without groups */
function summary(layout: BudgetTableLayout) {
	return layout.grouped
		? layout.groups.map((group) => [group.name, group.rows.map((row) => row.potKey)])
		: layout.rows.map((row) => row.potKey);
}

test('toGroupRows puts the default group first and adds it if missing', () => {
	const pot = {
		key: 'A',
		name: 'A',
		amount: 1,
		...potBalances(0, 0, 0)
	};
	expect(
		toGroupRows([
			{ key: 'G1', pots: [pot] },
			{ key: DEFAULT_GROUP_KEY, pots: [pot] }
		]).map((g) => g.key)
	).toEqual([DEFAULT_GROUP_KEY, 'G1']);
	expect(toGroupRows([{ key: 'G1', pots: [pot] }]).map((g) => [g.key, g.pots.length])).toEqual([
		[DEFAULT_GROUP_KEY, 0],
		['G1', 1]
	]);
});

test('toGroupRows locks the keys of the fixed income pots, even those of a template', () => {
	const pot = { name: 'A', amount: 1, ...potBalances(0, 0, 0) };
	const [group] = toGroupRows(
		[
			{
				key: DEFAULT_GROUP_KEY,
				pots: [
					{ ...pot, key: 'Ueber' },
					{ ...pot, key: 'SPEN' }
				]
			}
		],
		{ keysLocked: false }
	);

	expect(group.pots.map((row) => [row.key, row.fixed, row.keyLocked])).toEqual([
		['Ueber', true, true],
		['SPEN', false, false]
	]);
});

test('createIncomeGroupRows starts with the income pots every budget has', () => {
	const groups = createIncomeGroupRows();

	expect(groups.map((group) => group.key)).toEqual([DEFAULT_GROUP_KEY]);
	expect(groups[0].pots.map((pot) => [pot.key, pot.fixed])).toEqual([
		['Ueber', true],
		['HRate', true]
	]);
});

describe('buildLayout', () => {
	test('shows the union of the pots in their groups, the reference first', () => {
		const reference = groups({ G1: ['A', 'B'], G2: ['C'] });
		const layout = buildLayout(reference, [groups({ G1: ['A', 'D'], G3: ['E'] })], false);

		expect(summary(layout)).toEqual([
			['Gruppe G1', ['A', 'B', 'D']],
			['Gruppe G2', ['C']],
			['Gruppe G3', ['E']]
		]);
	});

	test('links the rows to the pots of the reference only', () => {
		const reference = groups({ G1: ['A'] });
		const layout = buildLayout(reference, [groups({ G1: ['A', 'B'] })], false);

		const rows = layout.grouped ? layout.groups[0].rows : [];
		expect(rows[0].referencePot).toBe(reference[0].pots[0]);
		expect(rows[1].referencePot).toBeUndefined();
	});

	test('shows the pots without groups if a pot is in another group in a compared budget', () => {
		const layout = buildLayout(groups({ G1: ['A', 'B'] }), [groups({ G1: ['A'], G2: ['B', 'C'] })], false);

		expect(summary(layout)).toEqual(['A', 'B', 'C']);
	});

	test('keeps the groups of the reference while editing, other pots are grouped at the end', () => {
		const layout = buildLayout(groups({ G1: ['A', 'B'] }), [groups({ G1: ['A'], G2: ['B', 'C'] })], true);

		expect(summary(layout)).toEqual([
			['Gruppe G1', ['A', 'B']],
			[OTHER_POTS_GROUP_NAME, ['C']]
		]);
	});
});
