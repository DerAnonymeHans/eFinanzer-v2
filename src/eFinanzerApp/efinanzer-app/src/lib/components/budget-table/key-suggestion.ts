/** Shown in front of the keys of groups and pots, not part of the key itself */
export const GROUP_KEY_PREFIX = 'G-';
export { POT_KEY_PREFIX } from '../../texts/budget-pots.js';

/**
 * How many characters of each word make up a suggested key, by the number of words. Names with more words use the
 * first character of each of their first five words.
 */
const CHARS_PER_WORD: Record<number, number[]> = {
	1: [5],
	2: [3, 2],
	3: [2, 2, 1],
	4: [2, 1, 1, 1],
	5: [1, 1, 1, 1, 1]
};

/**
 * Key suggested for a group or pot from its name, at most 5 characters in their original casing, e.g.
 * "Sommerfest" → "Somme", "Erstsemester Woche" → "ErsWo", "Fahrt nach Berlin" → "FanaB",
 * "Tag der offenen Tür" → "TadoT". See CHARS_PER_WORD for the rules.
 *
 * Characters that are not letters, digits or whitespace are removed first. Keys may only contain a-z, A-Z and 0-9,
 * so umlauts lose their dots and "ß" becomes "ss".
 */
export function suggestKey(name: string): string {
	const words = name
		.replace(/ß/g, 'ss')
		// Splits letters from their accents, which are removed with the other characters
		.normalize('NFD')
		.replace(/[^\p{L}\p{N}\s]/gu, '')
		.replace(/[^a-zA-Z0-9\s]/g, '')
		.split(/\s+/)
		.filter(Boolean);

	const charCounts = CHARS_PER_WORD[Math.min(words.length, 5)] ?? [];
	return charCounts.map((count, index) => words[index].slice(0, count)).join('');
}
