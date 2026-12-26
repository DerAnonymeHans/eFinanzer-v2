import type { BudgetPot } from '#lib/api/types.js';

/**
 * The fields of a pot returned by the API besides key, name and amount: no approval, no capping, so the balances with
 * and without capping are the same
 */
export function potBalances(
	planned = 0,
	payable = 0,
	booked = 0
): Omit<BudgetPot, 'key' | 'name' | 'amount' | 'description'> {
	return {
		doReceiptsRequireApproval: false,
		cappedByKey: null,
		plannedBalanceWithoutCapping: planned,
		payableBalanceWithoutCapping: payable,
		bookedBalanceWithoutCapping: booked,
		plannedBalanceWithCapping: planned,
		payableBalanceWithCapping: payable,
		bookedBalanceWithCapping: booked
	};
}
