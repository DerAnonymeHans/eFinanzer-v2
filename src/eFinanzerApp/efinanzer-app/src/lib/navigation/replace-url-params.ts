import { goto } from '$app/navigation';
import { page } from '$app/state';
import { SvelteURLSearchParams } from 'svelte/reactivity';

/** Query of a navigation that has not finished yet, so changes right after each other don't undo each other */
let pendingQuery: string | undefined;

/**
 * Changes parameters of the current URL, e.g. to keep filters in it. Other parameters are kept. Replaces the
 * history entry and keeps scroll position and focus.
 * @param path Resolved path of the current page
 */
export function replaceUrlParams(path: string, change: (params: URLSearchParams) => void) {
	const current = pendingQuery ?? page.url.searchParams.toString();
	const params = new SvelteURLSearchParams(current);
	change(params);
	const query = params.toString();
	if (query === current) return;

	pendingQuery = query;
	// The path is resolved by the caller, the rule does not recognize it with a query appended
	// eslint-disable-next-line svelte/no-navigation-without-resolve
	const navigation = goto(query ? `${path}?${query}` : path, { replace: true, reset: false });
	// Tests mock goto without returning a promise
	void Promise.resolve(navigation).finally(() => {
		if (pendingQuery === query) pendingQuery = undefined;
	});
}
