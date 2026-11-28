import test from 'node:test';
import assert from 'node:assert/strict';
import { codeAfterRename, codeFromName, suggestCode, uniqueCode } from '../src/features/content/codeSuggestion.ts';

test('a name becomes a code the bundle accepts', () => {
  assert.equal(codeFromName('Súng trường Mosin'), 'sung_truong_mosin');
  assert.equal(codeFromName('Đạn 7.62mm (hộp)'), 'dan_7_62mm_hop');
  assert.equal(codeFromName('  AK-47  '), 'ak_47');
  assert.equal(codeFromName('54 pistol', 'item'), 'item_54_pistol');
  assert.equal(codeFromName('!!!'), '');
  assert.equal(codeFromName('a'.repeat(80)).length, 64);
  for (const name of ['Súng trường Mosin', '54 pistol', 'Lính gác — đêm']) assert.match(codeFromName(name, 'item'), /^[a-z][a-z0-9_]*$/);
});

test('a code another record uses gets a number', () => {
  assert.equal(uniqueCode('rifle', []), 'rifle');
  assert.equal(uniqueCode('rifle', ['rifle']), 'rifle_2');
  assert.equal(uniqueCode('rifle', ['rifle', 'rifle_2']), 'rifle_3');
  assert.equal(uniqueCode('x'.repeat(64), ['x'.repeat(64)]).length, 64);
  assert.equal(suggestCode('Rifle', ['rifle']), 'rifle_2');
});

test('the code follows the name until the designer types one', () => {
  // Placeholder of a new record
  assert.equal(codeAfterRename('new_items_1', 'New items', 'Súng trường', []), 'sung_truong');
  // Code the previous name gave
  assert.equal(codeAfterRename('sung_truong', 'Súng trường', 'Súng trường Mosin', []), 'sung_truong_mosin');
  assert.equal(codeAfterRename('rifle_2', 'Rifle', 'Rifle M1', ['rifle']), 'rifle_m1');
  // Typed by the designer (e.g. to match the game): kept
  assert.equal(codeAfterRename('rifle_mosin', 'Súng trường', 'Súng trường Mosin', []), 'rifle_mosin');
  // A name with no letters keeps the current code
  assert.equal(codeAfterRename('new_items_1', 'New items', '???', []), 'new_items_1');
});
