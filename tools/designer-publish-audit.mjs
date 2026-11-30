// Kiem thu HTTP that; tai khoan chi doc tu bien moi truong, khong ghi vao bao cao.
import fs from 'node:fs/promises';
import path from 'node:path';
import assert from 'node:assert/strict';
import crypto from 'node:crypto';

const arg = name => process.argv.includes(name) ? process.argv[process.argv.indexOf(name) + 1] : undefined;
const base = (process.env.SVL_AUDIT_API || 'https://shadowvale-web.onrender.com').replace(/\/$/, '');
const output = path.resolve(arg('--output') || 'output/designer-audit-2026-11-30');
const id = arg('--version');
if (!process.argv.includes('--version') || !/^[a-f0-9-]{36}$/i.test(id)) throw Error('--version <draft GUID> is required');
await fs.mkdir(output, { recursive: true });
if (process.argv.includes('--capture')) {
  const stage = arg('--capture');
  assert.match(stage, /^[a-z][a-z-]*$/);
  if (!process.env.SVL_GAME_KEY) throw Error('SVL_GAME_KEY is required for published content capture');
  const headers = { 'X-Game-Key': process.env.SVL_GAME_KEY };
  const manifestResponse = await fetch(base + '/api/game/content/manifest', { headers, signal: AbortSignal.timeout(90000) });
  assert.equal(manifestResponse.status, 200);
  const manifest = await manifestResponse.json();
  const bundleResponse = await fetch(base + '/api/game/content/bundle', { headers, signal: AbortSignal.timeout(90000) });
  assert.equal(bundleResponse.status, 200);
  const bytes = Buffer.from(await bundleResponse.arrayBuffer());
  const checksum = crypto.createHash('sha256').update(bytes).digest('hex');
  assert.equal(checksum, manifest.checksum.toLowerCase());
  assert.equal(bundleResponse.headers.get('etag')?.replaceAll('"', '').toLowerCase(), checksum);
  await fs.writeFile(path.join(output, stage + '-manifest.json'), JSON.stringify(manifest, null, 2));
  await fs.writeFile(path.join(output, stage + '-bundle.json'), bytes);
  console.log(JSON.stringify({ stage, versionNo: manifest.versionNo, versionId: manifest.versionId, checksum, bytes: bytes.length }));
  process.exit(0);
}
const tokens = {};
async function request(role, route, method = 'GET', body, expected = 200) {
  const response = await fetch(base + route, {
    method, signal: AbortSignal.timeout(90000),
    headers: { ...(tokens[role] ? { Authorization: `Bearer ${tokens[role]}` } : {}), 'Content-Type': 'application/json' },
    ...(body === undefined ? {} : { body: JSON.stringify(body) }),
  });
  const raw = await response.text();
  let data; try { data = JSON.parse(raw); } catch { data = raw; }
  if (response.status !== expected) throw Error(`${method} ${route}: ${response.status}, expected ${expected}: ${raw.slice(0, 1800)}`);
  return data;
}
for (const role of ['designer', 'admin']) {
  const usernameOrEmail = process.env[`SVL_AUDIT_${role.toUpperCase()}_USER`];
  const password = process.env[`SVL_AUDIT_${role.toUpperCase()}_PASSWORD`];
  if (!usernameOrEmail || !password) throw Error(`Configure SVL_AUDIT_${role.toUpperCase()}_USER and _PASSWORD`);
  const session = await request(null, '/api/auth/login', 'POST', { usernameOrEmail, password });
  assert.equal(session.user.role.toLowerCase(), role);
  tokens[role] = session.accessToken;
}
const root = `/api/content-versions/${id}`;
if (process.argv.includes('--verify-readonly')) {
  const detail = await request('designer', root);
  const version = detail.version || detail;
  assert(['Published', 'Archived', 'Approved', 'InReview'].includes(version.status));
  const body = { label: version.label, changelog: version.changelog, schemaVersion: version.schemaVersion, revision: version.revision };
  const checks = [];
  for (const [name, role, route, method, payload, status] of [
    ['anonymous blocked', null, root, 'GET', undefined, 401],
    ['designer cannot publish', 'designer', root + '/publish', 'POST', { revision: version.revision }, 403],
    ['admin cannot author', 'admin', root, 'PUT', body, 403],
    ['reviewed snapshot is immutable', 'designer', root, 'PUT', body, 409],
    ['designer cannot read admin history', 'designer', '/api/content-publications', 'GET', undefined, 403],
  ]) {
    const result = await request(role, route, method, payload, status);
    checks.push({ name, status, code: result.code || result.title, result: 'PASS' });
  }
  const after = await request('designer', root);
  assert.equal((after.version || after).revision, version.revision);
  await fs.writeFile(path.join(output, 'readonly-checks.json'), JSON.stringify({ version, checks }, null, 2));
  console.log(JSON.stringify(checks));
  process.exit(0);
}
const resources = { items: 'Item', skills: 'Skill', 'loot-tables': 'LootTable', 'enemy-types': 'EnemyType', maps: 'Map', recipes: 'CraftingRecipe', quests: 'Quest' };
const spec = JSON.parse(await fs.readFile(new URL('../backend/shadowvale_be/docs/openapi.json', import.meta.url), 'utf8')).components.schemas;
function project(value, schemaName) {
  const result = {};
  for (const [key, schema] of Object.entries(spec[schemaName].properties)) {
    if (!(key in value)) continue;
    const ref = schema.$ref || schema.oneOf?.find(x => x.$ref)?.$ref;
    if (value[key] != null && ref && ref.split('/').at(-1) !== 'JsonElement') result[key] = project(value[key], ref.split('/').at(-1));
    else if (Array.isArray(value[key]) && schema.items?.$ref) result[key] = value[key].map(row => project(row, schema.items.$ref.split('/').at(-1)));
    else result[key] = value[key];
  }
  return result;
}
// Thu tu cua bang con khong nam trong hop dong; giu nguyen thu tu cac mang gameplay.
function normalized(value, key = '') {
  if (Array.isArray(value)) {
    const rows = value.map(row => normalized(row));
    return ['entries', 'ingredients', 'rewards', 'enemyPlacements', 'lootTables'].includes(key)
      ? rows.sort((a, b) => JSON.stringify(a).localeCompare(JSON.stringify(b))) : rows;
  }
  if (value && typeof value === 'object') return Object.fromEntries(Object.keys(value).sort().map(key => [key, normalized(value[key], key)]));
  return value;
}
async function snapshot() {
  const version = await request('designer', root);
  const entities = {};
  for (const route of Object.keys(resources)) {
    const list = await request('designer', `${root}/${route}?pageSize=100`);
    const rows = Array.isArray(list) ? list : list.items;
    assert(!list.totalPages || list.totalPages <= 1, 'Extend audit pagination before using more than 100 parent rows');
    entities[route] = [];
    for (const row of rows) entities[route].push(await request('designer', `${root}/${route}/${row.id}`));
  }
  return { version: version.version || version, entities };
}
if (process.argv.includes('--crud')) {
  const source = await snapshot();
  let draft;
  try {
    const previous = JSON.parse(await fs.readFile(path.join(output, 'crud-draft.json'), 'utf8'));
    const detail = await request('designer', `/api/content-versions/${previous.id}`);
    if ((detail.version || detail).status === 'Draft') draft = detail.version || detail;
  } catch (error) { if (error.code !== 'ENOENT') throw error; }
  draft ??= await request('designer', '/api/content-versions', 'POST', {
    label: 'QA Designer CRUD 2026-11-30', changelog: 'Disposable CRUD verification; never publish.',
    parentVersionId: id, schemaVersion: '1.0',
  }, 201);
  await fs.writeFile(path.join(output, 'crud-draft.json'), JSON.stringify(draft, null, 2));
  const created = [], checks = [];
  for (const [route, name] of Object.entries(resources)) {
    const row = route === 'items' ? source.entities.items.find(row => row.type === 'Material') : source.entities[route][0];
    const body = { ...project(row, 'Create' + name + 'Request'), code: 'qa_' + route.replaceAll('-', '_') };
    if (route === 'maps') { body.isSafeCamp = false; body.layout = {}; }
    if ('name' in body) body.name = 'QA ' + row.name;
    if ('title' in body) body.title = 'QA ' + row.title;
    const url = `/api/content-versions/${draft.id}/${route}`;
    const current = await request('designer', url + '?pageSize=100');
    const existing = (Array.isArray(current) ? current : current.items).find(row => row.code === body.code);
    const record = existing ? await request('designer', url + '/' + existing.id) : await request('designer', url, 'POST', body, 201);
    created.push({ route, id: record.id, code: body.code });
    const saved = project(record, 'Save' + name + 'Request');
    const field = route === 'quests' ? 'title' : 'name';
    saved[field] += ' updated';
    await request('designer', url + '/' + record.id, 'PUT', saved);
    const reloaded = await request('designer', url + '/' + record.id);
    assert.deepEqual(normalized(project(reloaded, 'Save' + name + 'Request')), normalized(saved));
    checks.push({ route, create: 'PASS', update: 'PASS', reload: 'PASS' });
    console.log(route + ': create/update/reload PASS');
  }
  for (const record of [...created].reverse()) {
    const url = `/api/content-versions/${draft.id}/${record.route}`;
    await request('designer', url + '/' + record.id, 'DELETE', undefined, 204);
    const list = await request('designer', url + '?pageSize=100');
    assert(!(Array.isArray(list) ? list : list.items).some(row => row.id === record.id));
    checks.find(check => check.route === record.route).delete = 'PASS';
  }
  const detail = await request('designer', `/api/content-versions/${draft.id}`);
  await request('designer', `/api/content-versions/${draft.id}`, 'DELETE', { revision: (detail.version || detail).revision }, 204);
  await fs.writeFile(path.join(output, 'crud-results.json'), JSON.stringify({ draftId: draft.id, published: false, archived: true, checks }, null, 2));
  console.log(JSON.stringify({ draftId: draft.id, archived: true, checks }));
  process.exit(0);
}
const beforePath = path.join(output, 'draft-before.json');
const before = await snapshot();
await fs.writeFile(path.join(output, 'draft-current.json'), JSON.stringify(before, null, 2));
console.log(JSON.stringify({ version: before.version, counts: Object.fromEntries(Object.entries(before.entities).map(([k, v]) => [k, v.length])) }));
if (!process.argv.includes('--write')) process.exit(0);
assert.equal(before.version.status, 'Draft');
assert.match(before.version.label, /^QA Designer full parameters /, 'Only dedicated QA drafts may be modified');
try { await fs.access(beforePath); } catch { await fs.writeFile(beforePath, JSON.stringify(before, null, 2)); }
const changes = [];
const plans = [];
function edit(route, code, change) {
  const row = before.entities[route].find(row => row.code === code);
  assert(row, `${route}/${code} missing`);
  const original = project(row, 'Save' + resources[route] + 'Request');
  const modified = structuredClone(original);
  change(modified);
  plans.push({ route, id: row.id, code, original, modified });
}
// Giu nguyen khoa, hinh hoc va ma kich ban khi thu cac thong so gameplay.
edit('items', 'rifle_standard', row => {
  row.name += ' QA'; row.description = 'QA published parameter propagation'; row.rarity = 'Rare'; row.weight = 3.1; row.baseValue = 275;
  Object.assign(row.weapon, { damage: 37, fireRate: 9, effectiveRange: 110, magazineSize: 28, reloadTimeSeconds: 2.6, maxDurability: 110, durabilityPerUse: .4, noiseRadius: 14, isSuppressed: true });
  Object.assign(row.stats, { found_min: .61, found_max: .96, salvage_good: .71 });
  if (row.stats.salvage?.length) { row.stats.salvage[0].min += 1; row.stats.salvage[0].max += 1; }
});
edit('items', 'ammo_rifle', row => { row.maxStack += 1; row.weight = +(row.weight + .01).toFixed(2); row.baseValue += 1; });
for (const code of ['pistol_k54', 'rifle_mosin', 'rifle_m16']) edit('items', code, row => {
  for (const field of ['damage', 'effectiveRange', 'magazineSize', 'maxDurability', 'noiseRadius']) row.weapon[field] += 1;
  for (const field of ['fireRate', 'reloadTimeSeconds', 'durabilityPerUse']) row.weapon[field] = +(row.weapon[field] + .1).toFixed(2);
  row.weapon.isSuppressed = !row.weapon.isSuppressed;
});
for (const row of before.entities.items.filter(row => row.consumable)) edit('items', row.code, item => {
  if (row.code === 'medkit_small') item.consumable.healHp = 46;
  item.consumable.useTimeSeconds = row.code === 'medkit_small' ? 3.2 : .1;
});
for (const row of before.entities.skills) edit('skills', row.code, skill => {
  skill.name += ' QA';
  skill.xpCurve = skill.xpCurve.map((v, i) => i ? v + i : v);
  for (const key of Object.keys(skill.effects)) if (Array.isArray(skill.effects[key])) skill.effects[key] = skill.effects[key].map((v, i) => typeof v === 'number' && i > 0 ? +Math.min(key === 'field_repair_caps' || key === 'repair_bonus_fractions' ? 1 : Number.MAX_VALUE, v + .001).toFixed(7) : v);
});
edit('loot-tables', 'lt_m1_patrol', row => {
  row.name += ' QA'; row.rollsMin = 2; row.rollsMax = 3;
  row.entries.forEach(entry => { entry.weight = +(entry.weight + .01).toFixed(2); entry.minQuantity += 1; entry.maxQuantity += 1; });
});
for (const code of ['grunt', 'boss_commander']) edit('enemy-types', code, row => {
  row.name += ' QA'; row.maxHp += 1; row.moveSpeed = +(row.moveSpeed + .1).toFixed(2); row.visionRange += 1; row.visionAngleDegrees += 1; row.hearingRange += 1;
});
edit('recipes', 'craft_medkit_small', row => {
  row.name += ' QA'; row.outputQuantity += 1; row.craftTimeSeconds = +(row.craftTimeSeconds + .1).toFixed(2);
  row.ingredients.forEach(ingredient => ingredient.quantity += 1);
});
edit('quests', 'map01_main', row => {
  row.title += ' QA'; row.description = (row.description || '') + ' QA parameter check';
  if (row.objectives?.length) { row.objectives[0].title = (row.objectives[0].title || row.objectives[0].id) + ' QA'; row.objectives[0].count += 1; }
  row.rewards = [{ itemCode: 'cloth', quantity: 2 }];
});
for (const code of ['map01', 'map02']) edit('maps', code, row => {
  row.name += ' QA';
  const rules = row.layout.game_rules;
  if (rules.trade_offers?.length) rules.trade_offers[0].rounds += 1;
  if (rules.tier_odds) { rules.tier_odds[0] = +((rules.tier_odds[0] || 0) + .01).toFixed(2); rules.tier_odds[1] = +((rules.tier_odds[1] || 0) - .01).toFixed(2); }
  for (const section of ['adaptive', 'repair', 'logistics']) {
    for (const [key, value] of Object.entries(rules[section] || {})) if (typeof value === 'number') {
      rules[section][key] = Number.isInteger(value) && value >= 1 ? value + 1 : +(value * .99).toFixed(4);
    }
  }
  for (const craft of Object.values(rules.field_crafting || {})) { craft.seconds = +(craft.seconds + .1).toFixed(2); craft.max_batch += 1; }
  for (const credit of rules.logistics?.materialTrade || []) credit.points += 1;
  for (const credit of rules.logistics?.mapTwoRewards || []) credit.points += 1;
  if (rules.logistics?.operationCredit) rules.logistics.operationCredit = rules.logistics.operationCredit.map(value => value + 1);
  if (!rules.difficulty) rules.difficulty = { active_level: 'normal', levels: Object.fromEntries(['easy','normal','hard'].map(level => [level, { guard_damage_percent: 100, guard_vision_percent: 100, layout_preset_id: 'original' }])) };
  if (rules.difficulty) {
    rules.difficulty.active_level = code === 'map01' ? 'hard' : 'easy';
    for (const profile of Object.values(rules.difficulty.levels || {})) for (const [key, value] of Object.entries(profile)) if (typeof value === 'number') profile[key] = value + 1;
  }
});
function differences(a, b, prefix = '') {
  return Object.entries(b).flatMap(([key, value]) => {
    const field = prefix ? `${prefix}.${key}` : key;
    if (value != null && typeof value === 'object') return differences(a?.[key], value, field);
    return JSON.stringify(a?.[key]) === JSON.stringify(value) ? [] : [{ field, before: a?.[key], after: value }];
  });
}
await fs.writeFile(path.join(output, 'mutation-plan.json'), JSON.stringify(plans, null, 2));
for (const plan of plans) {
  await request('designer', `${root}/${plan.route}/${plan.id}`, 'PUT', plan.modified);
  const reloaded = await request('designer', `${root}/${plan.route}/${plan.id}`);
  const actual = project(reloaded, 'Save' + resources[plan.route] + 'Request');
  assert.deepEqual(normalized(actual), normalized(plan.modified), `Round-trip mismatch: ${plan.route}/${plan.code}`);
  changes.push(...differences(plan.original, plan.modified).map(change => ({ resource: plan.route, code: plan.code, ...change, result: 'PASS' })));
  await fs.writeFile(path.join(output, 'round-trip-results.json'), JSON.stringify(changes, null, 2));
  console.log(`${plan.route}/${plan.code}: saved and round-trip verified`);
}
const details = await request('designer', root);
const current = details.version || details;
const validation = await request('designer', root + '/validate', 'POST', { revision: current.revision });
await fs.writeFile(path.join(output, 'validation.json'), JSON.stringify(validation, null, 2));
console.log(JSON.stringify({ fieldsChanged: changes.length, validation }));
assert.equal(validation.isValid, true, 'QA draft validation failed; do not publish');
// Buoc duyet va publish tiep tuc tren giao dien sau khi xem ket qua.
console.log('Draft is ready for UI review. No approval or publication was performed by this script.');
