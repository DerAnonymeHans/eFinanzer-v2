<script lang="ts" module>
	import type { ReceiptListItem } from '#lib/api/types.js';

	interface MonthAmounts {
		/** "YYYY-MM" */
		month: string;
		income: number;
		/** Positive, so the bars of both series grow upwards */
		expenses: number;
	}

	const shortMonthFormat = new Intl.DateTimeFormat('de-DE', { month: 'short', year: '2-digit', timeZone: 'UTC' });

	/** "2026-10" → "Okt. 26" */
	function formatShortMonth(month: string): string {
		return shortMonthFormat.format(new Date(`${month}-01T00:00:00Z`));
	}

	/** Income and expenses per month, from the first to the last month with receipts, months without any included */
	function toMonthAmounts(receipts: ReceiptListItem[]): MonthAmounts[] {
		const byMonth: Record<string, MonthAmounts> = {};
		for (const receipt of receipts) {
			const month = receipt.receiptAt.slice(0, 7);
			const amounts = (byMonth[month] ??= { month, income: 0, expenses: 0 });
			const amount = Number(receipt.totalAmount);
			if (amount > 0) amounts.income += amount;
			else amounts.expenses -= amount;
		}

		const months = Object.keys(byMonth).sort();
		if (months.length === 0) return [];
		const result: MonthAmounts[] = [];
		let [year, month] = months[0].split('-').map(Number);
		const last = months[months.length - 1];
		for (;;) {
			const key = `${year}-${String(month).padStart(2, '0')}`;
			result.push(byMonth[key] ?? { month: key, income: 0, expenses: 0 });
			if (key >= last) break;
			month++;
			if (month > 12) {
				month = 1;
				year++;
			}
		}
		return result;
	}
</script>

<script lang="ts">
	import { BarChart } from 'layerchart';
	import * as Chart from '#lib/components/ui/chart/index.js';
	import { formatMoney } from '#lib/texts/money.js';

	let { receipts }: { receipts: ReceiptListItem[] } = $props();

	// Same colors as the amounts in the tables: income green, expenses red
	const chartConfig = {
		income: { label: 'Einnahmen', color: 'var(--color-emerald-600)' },
		expenses: { label: 'Ausgaben', color: 'var(--destructive)' }
	} satisfies Chart.ChartConfig;

	const data = $derived(toMonthAmounts(receipts));
</script>

<Chart.Container config={chartConfig} class="aspect-auto h-72 w-full">
	<BarChart
		{data}
		x="month"
		axis="x"
		seriesLayout="group"
		series={[
			{ key: 'income', label: chartConfig.income.label, color: chartConfig.income.color },
			{ key: 'expenses', label: chartConfig.expenses.label, color: chartConfig.expenses.color }
		]}
		legend
		props={{
			bars: { stroke: 'none', rounded: 'top', radius: 4 },
			xAxis: { format: formatShortMonth },
			highlight: { area: { fill: 'none' } }
		}}
	>
		{#snippet tooltip()}
			<Chart.Tooltip labelFormatter={(month: string) => formatShortMonth(month)}>
				{#snippet formatter({ value, name, item })}
					<div class="flex w-full items-center gap-2">
						<div class="size-2.5 shrink-0 rounded-[2px]" style="background-color: {item.color}"></div>
						<span class="flex-1 text-muted-foreground">{name}</span>
						<span class="font-mono font-medium tabular-nums">{formatMoney(Number(value))}</span>
					</div>
				{/snippet}
			</Chart.Tooltip>
		{/snippet}
	</BarChart>
</Chart.Container>
