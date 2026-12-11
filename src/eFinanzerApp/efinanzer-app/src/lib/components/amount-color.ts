/** Positive amounts add to the capital and are green, negative ones take from it and are red */
export function amountColor(amount: number | string | undefined): string | undefined {
	const value = Number(amount);
	if (value > 0) return 'text-emerald-600 dark:text-emerald-400';
	if (value < 0) return 'text-destructive';
	return undefined;
}
