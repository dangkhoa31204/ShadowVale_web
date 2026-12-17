import { jsonObject } from './mapDifficulty';
import { extraEffectsErrors, survivalErrors } from './survival';
import type { ContentBundle, ContentRecord, JsonValue } from './types';

export const skillEffects = {
  shooting: { recoil_multipliers: 'Recoil multiplier', reload_multipliers: 'Reload time multiplier' },
  stealth: { takedown_multipliers: 'Takedown range multiplier' },
  engineering: { repair_bonus_fractions: 'Bonus durability fraction', field_repair_caps: 'Field repair cap' },
} satisfies Record<string, Record<string, string>>;

// Lay cac cot thong so cua bang ky nang.
export function skillColumns(type: JsonValue) {
  return (skillEffects as Record<string, Record<string, string>>)[String(type)] ?? {};
}

export const itemStatKeys = ['found_min', 'found_max', 'salvage_good', 'salvage_good_item', 'salvage'];
// Doc danh sach gia tri cua cau hinh.
export const values = (value: JsonValue | undefined) => Array.isArray(value) ? value : [];

// Cap nhat mot gia tri trong bang.
export function patchValue(object: ContentRecord, key: string, value: JsonValue) {
  const next = { ...object };
  if (value === null) delete next[key];
  else next[key] = value;
  return next;
}

// Ghi cac muc ky nang vao bundle.
export function updateSkillLevels(record: ContentRecord, columns: Record<string, JsonValue[]>, syncLevelCount = false): ContentRecord {
  const { xp_curve, ...modifiers } = columns;
  return { ...record, xp_curve, effects: { ...jsonObject(record.effects), ...modifiers }, ...(syncLevelCount ? { max_level: xp_curve.length } : {}) };
}

// Kiem tra cac gia tri cua bang ky nang.
export function skillTableErrors(record: ContentRecord) {
  const columns = skillColumns(record.skill_type);
  if (!Object.keys(columns).length) return [];
  const curve = values(record.xp_curve), effects = jsonObject(record.effects);
  const errors: string[] = [];
  if (curve.length < 2 || curve.length > 5 || curve[0] !== 0 || curve.some((xp, i) => typeof xp !== 'number' || !Number.isInteger(xp) || xp < 0 || xp > 2147483647 || (i > 0 && xp <= Number(curve[i - 1]))))
    errors.push('XP thresholds require 2–5 levels, start at 0, and increase at each level.');
  for (const [key, label] of Object.entries(columns)) {
    const series = values(effects[key]);
    if (!series.length && (key === 'reload_multipliers' || key === 'field_repair_caps')) continue;
    const fraction = key === 'repair_bonus_fractions' || key === 'field_repair_caps';
    const decreases = record.skill_type === 'shooting';
    const first = key === 'repair_bonus_fractions' ? 0 : key === 'field_repair_caps' ? undefined : 1;
    if (series.length !== curve.length || (first !== undefined && series[0] !== first) || series.some((value, i) =>
      typeof value !== 'number' || !Number.isFinite(value) || (key === 'repair_bonus_fractions' ? value < 0 : value <= 0) ||
      (fraction && value > 1) || (i > 0 && (decreases ? value > Number(series[i - 1]) : value < Number(series[i - 1]))))) {
      errors.push(`${label} needs a value for every level and must be ${decreases ? 'non-increasing' : 'non-decreasing'}${first === undefined ? '' : ` and start at ${first}`}.`);
    }
  }
  return errors;
}

// Kiem tra thong so vat pham theo loai.
export function itemStatsErrors(stats: ContentRecord) {
  const errors: string[] = [];
  if (typeof stats.found_min === 'number' && typeof stats.found_max === 'number' && stats.found_min > stats.found_max)
    errors.push('Min pickup durability must be less than or equal to max pickup durability.');
  for (const row of values(stats.salvage)) {
    const { item, min, max } = jsonObject(row);
    if (typeof min === 'number' && typeof max === 'number' && min > max)
      errors.push(`Salvage ${String(item ?? '')}: min quantity must be less than or equal to max quantity.`);
  }
  return errors;
}

// Gom loi cua cac bieu mau noi dung.
export function structuredContentErrors(current: ContentBundle, saved: ContentBundle) {
  // Tim cac gia tri ky nang da thay doi.
  const changes = (key: 'items' | 'skills', fields: string[], validate: (row: ContentRecord) => string[]) => current[key].flatMap(row => {
    const previous = saved[key].find(candidate => candidate.code === row.code);
    return fields.some(field => JSON.stringify(row[field]) !== JSON.stringify(previous?.[field]))
      ? validate(row).map(message => `${row.name || row.code}: ${message}`) : [];
  });
  const survival = (bundle: ContentBundle) => jsonObject(jsonObject((bundle.maps ?? []).find(map => map.code === 'map01')?.layout).game_rules).survival;
  const effects = (current.consumables ?? []).flatMap(row => {
    const previous = (saved.consumables ?? []).find(candidate => candidate.item_code === row.item_code);
    return JSON.stringify(row.extra_effects) === JSON.stringify(previous?.extra_effects) ? []
      : extraEffectsErrors(row.extra_effects, row.item_code, current.items ?? []).map(message => `${String(row.item_code)}: ${message}`);
  });
  return [...changes('items', ['stats'], row => itemStatsErrors(jsonObject(row.stats))),
    ...changes('skills', ['skill_type', 'xp_curve', 'effects'], skillTableErrors), ...effects,
    ...(JSON.stringify(survival(current)) === JSON.stringify(survival(saved)) ? [] : survivalErrors(survival(current)))];
}
