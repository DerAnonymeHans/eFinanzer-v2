/** Country code, check digits and 11 to 30 alphanumeric characters of the account */
const IBAN_PATTERN = /^[A-Z]{2}[0-9]{2}[A-Z0-9]{11,30}$/;

/** IBAN without spaces, in upper case, as stored by the API */
export function normalizeIban(iban: string): string {
	return iban.replace(/\s/g, '').toUpperCase();
}

/** IBAN in groups of four, e.g. "DE89 3704 0044 0532 0130 00" */
export function formatIban(iban: string): string {
	return normalizeIban(iban).replace(/(.{4})(?=.)/g, '$1 ');
}

/** ISO 13616 check, the same as the API does: the rearranged IBAN as a number must leave a remainder of 1 by 97 */
export function isValidIban(iban: string): boolean {
	const normalized = normalizeIban(iban);
	if (!IBAN_PATTERN.test(normalized)) return false;

	const rearranged = normalized.slice(4) + normalized.slice(0, 4);
	const digits = [...rearranged].map((char) => (/[A-Z]/.test(char) ? String(char.charCodeAt(0) - 55) : char)).join('');
	return BigInt(digits) % 97n === 1n;
}
