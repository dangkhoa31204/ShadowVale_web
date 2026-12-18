import { jsonObject } from './mapDifficulty';
import type { ContentRecord, JsonValue } from './types';

export type ConsumableKind = 'throwable' | 'medicine' | 'food' | 'drink' | 'unsupported';
export type ConsumableFieldState = { mode: 'edit' | 'locked' | 'hidden'; label?: string; help?: string; sliderMin?: number; sliderMax?: number };

/** How Unity uses each item (Map01Inventory.UseItem, ForestInventory.Foods). The game picks these by code, so any other item cannot be used. */
const kinds: Record<string, ConsumableKind> = {
  medkit_small: 'medicine',
  stone: 'throwable', smoke_bomb: 'throwable', grenade_f1: 'throwable',
  ration_dry: 'food', wild_greens: 'food',
  water_flask_fresh: 'drink', water_flask_salt: 'drink',
};

// Nhan dien cach game dung vat pham theo ma.
export function consumableKind(code: JsonValue | undefined): ConsumableKind {
  return Object.hasOwn(kinds, String(code)) ? kinds[String(code)] : 'unsupported';
}

const notes: Record<ConsumableKind, { title: string; text: string }> = {
  throwable: { title: 'Vật phẩm ném', text: 'Không có thông số nào để chỉnh ở đây: tầm ném, bán kính, khói và sát thương nằm trong Unity. Tên, giá và khối lượng chỉnh ở tab Items.' },
  medicine: { title: 'Vật phẩm hồi máu', text: 'Máu được cộng ngay khi nhân vật bắt đầu băng bó.' },
  food: { title: 'Đồ ăn', text: 'Ăn xong ngay, không cần thời gian dùng và không hồi máu.' },
  drink: { title: 'Đồ uống', text: 'Uống xong ngay, không cần thời gian dùng và không hồi máu.' },
  unsupported: { title: 'Game chưa dùng được vật phẩm này', text: 'Người chơi nhặt được nhưng chưa dùng được. Cần thêm cách dùng trong Unity trước khi các số dưới đây có tác dụng.' },
};

// Mo ta loai vat pham cho Designer, kem canh bao khi game se khong cho an uong.
export function consumableNote(record: ContentRecord) {
  const kind = consumableKind(record.item_code);
  const useless = (kind === 'food' || kind === 'drink') && !(Number(record.restore_hunger) > 0) && !(Number(record.restore_thirst) > 0);
  return { kind, ...notes[kind], warning: useless ? 'Cần ít nhất một chỉ số hồi lớn hơn 0, nếu không game sẽ không cho dùng.' : '' };
}

const used: Record<ConsumableKind, Record<string, Omit<ConsumableFieldState, 'mode'>>> = {
  throwable: {},
  medicine: {
    heal_hp: { label: 'Lượng máu hồi', help: 'Cộng vào máu hiện tại, không vượt quá máu tối đa.', sliderMax: 100 },
    use_time_s: { label: 'Thời gian băng bó', help: 'Để 0: theo độ dài hoạt ảnh trong game (khoảng 3,4 s).', sliderMax: 10 },
  },
  food: {
    restore_hunger: { label: 'Độ no hồi lại', help: 'Số điểm cộng vào thanh no.', sliderMin: 0 },
    restore_thirst: { label: 'Ảnh hưởng thanh nước', help: 'Số dương: đỡ khát. Số âm: ăn vào khát thêm.' },
  },
  drink: { restore_thirst: { label: 'Lượng nước hồi lại', help: 'Số điểm cộng vào thanh nước.', sliderMin: 0 } },
  unsupported: { heal_hp: {}, restore_hunger: {}, restore_thirst: {}, use_time_s: {} },
};
const valueFields = ['heal_hp', 'restore_hunger', 'restore_thirst', 'use_time_s'];
const survivalFields = ['restore_hunger', 'restore_thirst'];

/**
 * Whether the form shows a value field for this item. A field the item does not use is hidden while it is 0.
 * When it holds a number it stays visible: editable if the game reads it (hunger and thirst of food and water), else locked.
 */
export function consumableField(key: string, record: ContentRecord, saved?: ContentRecord): ConsumableFieldState {
  if (!valueFields.includes(key)) return { mode: 'edit' };
  const kind = consumableKind(record.item_code);
  if (Object.hasOwn(used[kind], key)) return { mode: 'edit', ...used[kind][key] };
  if (!Number(record[key] ?? 0) && !Number(saved?.[key] ?? 0)) return { mode: 'hidden' };
  if (survivalFields.includes(key) && (kind === 'food' || kind === 'drink')) return { mode: 'edit' };
  return { mode: 'locked', help: 'Game không dùng giá trị này cho vật phẩm đang chọn.' };
}

const saltKeys = ['thirst_drain_multiplier', 'effect_seconds'];
export const effectKeys = ['returns_item', ...saltKeys];

/** Extra effects to show: what suits the item, plus any group that already holds a value. */
export function consumableEffectKeys(record: ContentRecord, saved?: ContentRecord): string[] {
  const kind = consumableKind(record.item_code), all = [jsonObject(record.extra_effects), jsonObject(saved?.extra_effects)];
  // Kiem tra nhom khoa da co gia tri.
  const filled = (keys: string[]) => all.some(effects => keys.some(key => effects[key] !== undefined && effects[key] !== null && effects[key] !== ''));
  const returns = kind === 'drink' || kind === 'unsupported' || filled(['returns_item']);
  const salt = record.item_code === 'water_flask_salt' || kind === 'unsupported' || filled(saltKeys);
  return [...(returns ? ['returns_item'] : []), ...(salt ? saltKeys : [])];
}
