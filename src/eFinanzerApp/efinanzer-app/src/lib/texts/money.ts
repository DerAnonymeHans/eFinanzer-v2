const euroFormat = new Intl.NumberFormat('de-DE', { style: 'currency', currency: 'EUR' });
const inputFormat = new Intl.NumberFormat('de-DE', { minimumFractionDigits: 2, maximumFractionDigits: 2, useGrouping: false });

/** At most two decimal places, with a comma or a point */
const AMOUNT_PATTERN = /^-?\d+([.,]\d{1,2})?$/;

/** Amount in euros as shown to the user, e.g. "-1.234,50 €" */
export function formatMoney(amount: number | string): string {
	return euroFormat.format(Number(amount));
}

/** Amount as shown in an input, e.g. "-1234,50" */
export function formatAmountInput(amount: number | string): string {
	return inputFormat.format(Number(amount));
}

/** Amount entered by the user, e.g. "-12,5", undefined if it is no valid amount */
export function parseAmount(text: string): number | undefined {
	const trimmed = text.trim().replace(/\s/g, '');
	return AMOUNT_PATTERN.test(trimmed) ? Number(trimmed.replace(',', '.')) : undefined;
}

const differenceFormat = new Intl.NumberFormat('de-DE', { style: 'currency', currency: 'EUR', signDisplay: 'exceptZero' });
const percentDifferenceFormat = new Intl.NumberFormat('de-DE', {
	style: 'percent',
	maximumFractionDigits: 1,
	signDisplay: 'exceptZero'
});

/** Difference of two amounts with its sign, e.g. "+100,00 €" */
export function formatMoneyDifference(amount: number): string {
	return differenceFormat.format(amount);
}

/** Relative difference with its sign, e.g. "+20 %" for 0.2 */
export function formatPercentDifference(ratio: number): string {
	return percentDifferenceFormat.format(ratio);
}
