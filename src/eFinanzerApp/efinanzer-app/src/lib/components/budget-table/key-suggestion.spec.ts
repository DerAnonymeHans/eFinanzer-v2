import { expect, test } from 'vitest';
import { suggestKey } from './key-suggestion';

test.each([
	['Sommerfest', 'Somme'],
	['Büro', 'Buro'],
	['Ausflug', 'Ausfl'],
	['Druck2027', 'Druck'],
	['Erstsemester Woche', 'ErsWo'],
	['Ab Woche', 'AbWo'],
	['Fahrt nach Berlin', 'FanaB'],
	['Feier am Ende des', 'FeaEd'],
	['Tag der offenen Tür', 'TadoT'],
	['Tag der offenen Tür 2027', 'TdoT2'],
	['Eins zwei drei vier fünf sechs', 'Ezdvf'],
	['Straße', 'Stras'],
	['Fahrt & Essen', 'FahEs'],
	['  Druck-  kosten ', 'Druko'],
	['', ''],
	['!!!', '']
])('suggests a key for "%s"', (name, key) => {
	expect(suggestKey(name)).toBe(key);
});
