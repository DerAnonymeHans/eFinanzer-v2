/** Shown in front of the keys of pots, not part of the key itself */
export const POT_KEY_PREFIX = 'T-';

/** The key of a pot with its prefix, e.g. "T-GETR". The prefix is only shown, it is not part of the key */
export function formatPotKey(key: string): string {
	return `${POT_KEY_PREFIX}${key}`;
}

/** The key of a pot with its name, e.g. "T-GETR (Getränke)". Only the key if the name is unknown */
export function formatPot(pot: { key: string; name?: string | null }): string {
	return pot.name ? `${formatPotKey(pot.key)} (${pot.name})` : formatPotKey(pot.key);
}
