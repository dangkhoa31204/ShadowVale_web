import type { CollectionKey, ContentBundle, ContentRecord, JsonValue } from './types';
import { jsonObject } from './mapDifficulty';

export const relatedSections = {
  crafting_recipes: { collection: 'crafting_recipe_ingredients', parentKey: 'recipe_code', title: 'Ingredients', fields: ['quantity'] },
  loot_tables: { collection: 'loot_table_entries', parentKey: 'loot_table_code', title: 'Possible drops', fields: ['tier', 'weight', 'min_qty', 'max_qty'] },
  quests: { collection: 'quest_rewards', parentKey: 'quest_code', title: 'Content version rewards', fields: ['quantity'] },
} as const satisfies Partial<Record<CollectionKey, { collection: CollectionKey; parentKey: string; title: string; fields: readonly string[] }>>;

export type RelatedSection = typeof relatedSections[keyof typeof relatedSections];

// Luu khoang cach giua hai don dao vao item.
export function setKnifeAttackInterval(bundle: ContentBundle, seconds: number): ContentBundle {
  return {
    ...bundle,
    items: bundle.items.map(item => item.code === 'knife' ? { ...item, stats: { ...jsonObject(item.stats), melee_cooldown_s: seconds } } : item),
    weapons: bundle.weapons.map(weapon => weapon.item_code === 'knife' ? { ...weapon, fire_rate: Number((1 / seconds).toFixed(2)) } : weapon),
  };
}

// Tim bang con cua nhom noi dung.
export function relatedSection(collection: CollectionKey): RelatedSection | undefined {
  return relatedSections[collection as keyof typeof relatedSections];
}

// Thay cac dong con cua mot ban ghi.
export function replaceRelatedRows(bundle: ContentBundle, section: RelatedSection, code: JsonValue, rows: ContentRecord[]): ContentBundle {
  return { ...bundle, [section.collection]: [...bundle[section.collection].filter(row => row[section.parentKey] !== code), ...rows] };
}

// Tinh xac suat roi theo trong so.
export function lootChances(entries: ContentRecord[], layout: JsonValue | undefined, defaultOdds?: number[]): (number | null)[] {
  const rules = jsonObject(jsonObject(layout).game_rules);
  const odds = rules.tier_odds ?? defaultOdds;
  if (!Array.isArray(odds) || odds.length !== 4 || !odds.every((value): value is number => typeof value === 'number' && value >= 0)) return entries.map(() => null);
  const tiers = [...new Set(entries.map(row => Number(row.tier)).filter(tier => tier >= 1 && tier <= 4))].sort((a, b) => a - b);
  const total = odds.reduce((sum, value) => sum + value, 0);
  if (!Number.isFinite(total) || total <= 0) return entries.map(() => null);
  const chances = new Map<number, number>();
  odds.forEach((weight, index) => {
    const tier = tiers.filter(value => value <= index + 1).at(-1) ?? tiers[0];
    if (tier !== undefined) chances.set(tier, (chances.get(tier) ?? 0) + weight / total);
  });
  return entries.map((row, index) => {
    if (row.tier === 5) return null;
    const pool = entries.filter(entry => entry.tier === row.tier);
    const weight = pool.reduce((sum, entry) => sum + Number(entry.weight), 0);
    return (chances.get(Number(row.tier)) ?? 0) * (weight > 0 ? Number(row.weight) / weight : entries.indexOf(pool[0]) === index ? 1 : 0);
  });
}
const labels: Record<string, string> = {
  quantity: 'Quantity', tier: 'Loot tier', weight: 'Weight', min_qty: 'Min quantity', max_qty: 'Max quantity',
  output_item_code: 'Output item', output_quantity: 'Output quantity', craft_time_s: 'Crafting time',
  rolls_min: 'Min rolls', rolls_max: 'Max rolls',
  max_hp: 'Max health', move_speed: 'Movement speed', vision_range: 'Vision range', vision_angle_deg: 'Field of view', hearing_range: 'Hearing range', loot_table_code: 'Loot table',
  title: 'Quest name', description: 'Quest description',
};

// Lay nhan cho chi tiet lien quan.
export function detailLabel(field: { key: string; label: string }) {
  return labels[field.key] ?? field.label;
}


// Lay thong so dich chi doc tu Unity.
export function enemyReadOnly(code: string, field: string) {
  if (['m1_patrol', 'm1_camp_guard', 'm1_operation_guard', 'm1_commander'].includes(code)) return !['name', 'loot_table_code'].includes(field);
  if (code === 'boss_commander') return !['name', 'max_hp', 'move_speed', 'vision_range', 'vision_angle_deg'].includes(field);
  return code === 'grunt' || ['scout', 'heavy'].includes(code);
}
