import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import { baselineProbabilities, mapLayouts } from '../sync-unity-catalog.mjs';
import { resolveWeaponRuntime } from '../unity-weapon-runtime.mjs';

test('runtime rifle defaults override stale generated data and retain other weapon fields', () => {
  const content = { weapons: [{ id:'rifle_standard',damage:24,range:40,fire_rate:6.5,ammo_type:'ammo_rifle' },{ id:'rifle_m16',damage:22,range:80,fire_rate:10 }] };
  const ak = 'm_EditorClassIdentifier: ShadowVale.Gameplay::ShadowVale.Gameplay.Combat.Weapon\n  damage: 30\n  range: 120\n  cooldown: 0.1\n';
  const player = 'm_EditorClassIdentifier: ShadowVale.Gameplay::ShadowVale.Gameplay.Combat.PlayerCombat\n  tuning:\n    magazineCapacity: 30\n    reloadSeconds: 2.4\n';
  const m16 = 'public const float Damage = 22f, Range = 80f, RoundsPerMinute = 600f;';
  const resolved = resolveWeaponRuntime(content,ak,player,m16);
  assert.deepEqual(resolved.content.weapons[0],{id:'rifle_standard',damage:30,range:120,fire_rate:10,ammo_type:'ammo_rifle',magazine_size:30,reload_seconds:2.4});
  assert.equal(content.weapons[0].damage,24);
  assert.throws(()=>resolveWeaponRuntime(content,ak.replace('cooldown: 0.1','cooldown: 0'),player,m16),/cooldown/);
  assert.throws(()=>resolveWeaponRuntime(content,ak,player,m16.replace('600f','unknown')),/RoundsPerMinute/);
});

test('tier mass falls down to nearest available tier, then goes up if none is lower', () => {
  const entries = [{ tier: 2, weight: 1 }, { tier: 4, weight: 1 }];
  assert.deepEqual(baselineProbabilities(entries, [52, 38, 8, 2]), [0.98, 0.02]);
});
test('weight is normalized within its tier, never across all tiers', () => {
  const entries = [{ tier: 1, weight: 1 }, { tier: 1, weight: 3 }, { tier: 3, weight: 2 }];
  assert.deepEqual(baselineProbabilities(entries, [52, 38, 8, 2]), [0.225, 0.675, 0.1]);
});
test('guaranteed drops do not take random probability mass', () => {
  assert.deepEqual(baselineProbabilities([{ tier: 5, weight: 9 }], [52, 38, 8, 2]), [null]);
  assert.deepEqual(baselineProbabilities([{ tier: 1, weight: 1 }, { tier: 5, weight: 1 }], [52, 38, 8, 2]), [1, null]);
});
test('zero-weight pool uses the first entry like Unity; invalid odds fail', () => {
  assert.deepEqual(baselineProbabilities([{ tier: 2, weight: 0 }, { tier: 2, weight: 0 }], [52, 38, 8, 2]), [1, 0]);
  assert.throws(() => baselineProbabilities([], [0, 0, 0, 0]), /Invalid tier odds/);
});
test('map layout groups and templates are checked against each other', () => {
  const maps = [{ code: 'map01', scene: 'Map 1' }];
  const group = { id: 'm1_fern_a', name: 'Fern A', x: 1, z: 2, radius: 3, objects: 4, blocks_sight: true };
  const registry = groups => ({ maps: [{ map_code: 'map01', scene: 'Map 1', groups,
    templates: [{ id: 'original', name: 'Original', hidden_groups: [] }, { id: 'south', name: 'South', hidden_groups: ['m1_fern_a', 'm1_fern_a'] }] }] });
  const result = mapLayouts(registry([group]), maps);
  assert.deepEqual(result.layoutGroups.map01, [group]);
  assert.deepEqual(result.layoutPresets.map01[1], { id: 'south', name: 'South', description: '', hidden_groups: ['m1_fern_a'] });
  assert.throws(() => mapLayouts(registry([]), maps), /unknown groups: m1_fern_a/);
  assert.throws(() => mapLayouts(registry([group, group]), maps), /duplicate layout group/);
  assert.throws(() => mapLayouts(registry([{ ...group, id: 'Bad-Id' }]), maps), /Invalid or duplicate/);
  assert.throws(() => mapLayouts({ maps: [{ map_code: 'map01', scene: 'Map 2' }] }, maps), /Invalid layout registry map/);
});
const catalog = JSON.parse(fs.readFileSync(new URL('../../backend/shadowvale_be/ShadowVale.BLL/Catalog/unity-catalog.json', import.meta.url)));
test('snapshot resolves trades, loot, recipe inputs and objective prerequisites', () => {
  const codes = new Set(catalog.items.map(i => i.code));
  for (const o of catalog.trade.offers) { assert.ok(codes.has(o.gun)); assert.ok(codes.has(o.ammo)); assert.ok(o.price > 0); }
  for (const t of catalog.lootTables) {
    for (const e of t.entries) assert.ok(codes.has(e.item), `${t.code}: ${e.item}`);
    if (t.entries.some(e => e.tier < 5)) assert.ok(Math.abs(t.entries.reduce((s, e) => s + (e.baselineChance ?? 0), 0) - 1) < 1e-12);
  }
  for (const r of catalog.recipes) {
    assert.ok(codes.has(r.output_item_id));
    for (const i of r.inputs) assert.ok(codes.has(i.item_id), `${r.id}: ${i.item_id}`);
  }
  for (const q of catalog.quests) {
    const ids = new Set(q.objectives.map(o => o.id));
    assert.equal(ids.size, q.objectives.length);
    for (const o of q.objectives) for (const id of o.requires) assert.ok(ids.has(id), id);
  }
});
test('snapshot layout groups are unique and templates only name existing groups', () => {
  for (const code of ['map01', 'map02']) {
    const ids = catalog.layoutGroups[code].map(g => g.id);
    assert.ok(ids.length > 0, code);
    assert.equal(new Set(ids).size, ids.length);
    for (const template of catalog.layoutPresets[code]) for (const id of template.hidden_groups) assert.ok(ids.includes(id), `${code}/${template.id}: ${id}`);
    assert.ok(catalog.layoutPresets[code].some(t => t.id === 'original' && t.hidden_groups.length === 0));
  }
});
test('knife defaults come from the prefab and field crafting preserves bench availability', () => {
  const knife = catalog.weapons.find(w => w.id === 'knife');
  assert.deepEqual([knife.class, knife.damage, knife.range, knife.cooldown_seconds], ['melee', 45, 2, .75]);
  const recipe = catalog.recipes.find(r => r.id === 'assemble_ammo_ak');
  assert.ok(recipe.benchAvailable && recipe.fieldAvailable);
  assert.equal(recipe.field_seconds, 8);
});
test('database assessment covers exactly the mapped application tables', () => {
  const context = fs.readFileSync(new URL('../../backend/shadowvale_be/ShadowVale.DAL/Data/ShadowValeDbContext.cs', import.meta.url), 'utf8');
  const tables = [...context.matchAll(/DbSet<\w+> (\w+) =>/g)].map(m => m[1].replace(/([a-z])([A-Z])/g, '$1_$2').toLowerCase());
  assert.deepEqual(catalog.databaseAudit.map(t => t.table).sort(), [...new Set(tables)].sort());
});
