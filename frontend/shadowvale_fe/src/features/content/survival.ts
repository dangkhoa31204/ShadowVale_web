import { jsonObject } from './mapDifficulty';
import type { ConsumableExtraEffects, ContentRecord, JsonValue, SurvivalRules } from './types';

/** Game defaults (Unity SurvivalSettings): a field left blank in maps[].layout.game_rules.survival uses these. */
export const survivalDefaults: Required<SurvivalRules> = {
  hunger_max: 100, thirst_max: 100,
  hunger_idle_minutes: 25, thirst_idle_minutes: 15, hunger_sprint_minutes: 5, thirst_sprint_minutes: 3,
  hunger_damage_per_second: 2, thirst_damage_per_second: 4,
  warning_threshold: 20, blur_period_min: 3, blur_period_max: 5,
  salt_effect_seconds: 120, salt_thirst_multiplier: 2,
};

type SurvivalKey = keyof SurvivalRules;
export type SurvivalField = { key: SurvivalKey; label: string; unit: string; min: number; max: number; step: number; sliderMax: number };
// Bounds follow game-rules.schema.json (exclusive minimums use the smallest step instead).
export const survivalSections: { title: string; help?: string; fields: SurvivalField[] }[] = [
  { title: 'Thanh đầy', fields: [
    { key: 'hunger_max', label: 'Thanh no tối đa', unit: 'điểm', min: 1, max: 100000, step: 1, sliderMax: 200 },
    { key: 'thirst_max', label: 'Thanh nước tối đa', unit: 'điểm', min: 1, max: 100000, step: 1, sliderMax: 200 },
  ] },
  { title: 'Thời gian cạn thanh', help: 'Số phút một thanh đầy tụt về 0. Chạy liên tục phải cạn nhanh hơn đứng yên hoặc đi bộ.', fields: [
    { key: 'hunger_idle_minutes', label: 'No · đứng yên', unit: 'phút', min: 0.01, max: 1440, step: 0.01, sliderMax: 60 },
    { key: 'hunger_sprint_minutes', label: 'No · chạy liên tục', unit: 'phút', min: 0.01, max: 1440, step: 0.01, sliderMax: 60 },
    { key: 'thirst_idle_minutes', label: 'Nước · đứng yên', unit: 'phút', min: 0.01, max: 1440, step: 0.01, sliderMax: 60 },
    { key: 'thirst_sprint_minutes', label: 'Nước · chạy liên tục', unit: 'phút', min: 0.01, max: 1440, step: 0.01, sliderMax: 60 },
  ] },
  { title: 'Khi thanh về 0', help: 'Máu mất mỗi giây khi thanh đó cạn; cạn cả hai thì cộng dồn. Màn hình mờ rồi rõ theo một chu kỳ chọn ngẫu nhiên trong khoảng min–max.', fields: [
    { key: 'hunger_damage_per_second', label: 'Mất máu khi đói', unit: 'HP/s', min: 0, max: 100000, step: 0.01, sliderMax: 20 },
    { key: 'thirst_damage_per_second', label: 'Mất máu khi khát', unit: 'HP/s', min: 0, max: 100000, step: 0.01, sliderMax: 20 },
    { key: 'warning_threshold', label: 'Ngưỡng cảnh báo', unit: 'điểm', min: 0, max: 100000, step: 1, sliderMax: 100 },
    { key: 'blur_period_min', label: 'Chu kỳ mờ ngắn nhất', unit: 's', min: 0.01, max: 600, step: 0.01, sliderMax: 15 },
    { key: 'blur_period_max', label: 'Chu kỳ mờ dài nhất', unit: 's', min: 0.01, max: 600, step: 0.01, sliderMax: 15 },
  ] },
  { title: 'Nước mặn', help: 'Mặc định cho nước sông mặn. Từng vật phẩm có thể đặt riêng trong Consumables › Tác dụng thêm.', fields: [
    { key: 'salt_effect_seconds', label: 'Thời gian khát nhanh', unit: 's', min: 0, max: 86400, step: 1, sliderMax: 600 },
    { key: 'salt_thirst_multiplier', label: 'Hệ số khát', unit: '×', min: 0.01, max: 100, step: 0.01, sliderMax: 5 },
  ] },
];

// Doc khoi survival, truong thieu lay mac dinh cua game.
export function survivalValues(raw: JsonValue | undefined): Required<SurvivalRules> {
  const rules = jsonObject(raw);
  return Object.fromEntries(Object.entries(survivalDefaults).map(([key, fallback]) =>
    [key, typeof rules[key] === 'number' ? rules[key] : fallback])) as Required<SurvivalRules>;
}

// Kiem tra cac rang buoc giua nhieu truong cua khoi survival.
export function survivalErrors(raw: JsonValue | undefined): string[] {
  const v = survivalValues(raw), errors: string[] = [];
  if (v.hunger_sprint_minutes >= v.hunger_idle_minutes) errors.push('Sinh tồn: số phút no khi chạy phải nhỏ hơn khi đứng yên.');
  if (v.thirst_sprint_minutes >= v.thirst_idle_minutes) errors.push('Sinh tồn: số phút nước khi chạy phải nhỏ hơn khi đứng yên.');
  if (v.hunger_damage_per_second < 0 || v.thirst_damage_per_second < 0) errors.push('Sinh tồn: mất máu mỗi giây phải từ 0 trở lên.');
  if (v.blur_period_min > v.blur_period_max) errors.push('Sinh tồn: chu kỳ mờ ngắn nhất không được lớn hơn dài nhất.');
  if (v.warning_threshold > Math.min(v.hunger_max, v.thirst_max)) errors.push('Sinh tồn: ngưỡng cảnh báo không được vượt thanh đầy.');
  return errors;
}

// Doi so giay thanh dang m:ss.
export function clock(seconds: number) {
  const total = Math.max(0, Math.round(seconds));
  return `${Math.floor(total / 60)}:${String(total % 60).padStart(2, '0')}`;
}

// Tom tat mot che do di chuyen: thanh nao can truoc, bao lau sau thi chet.
function modeSummary(label: string, hungerMinutes: number, thirstMinutes: number, v: Required<SurvivalRules>, hp: number) {
  const bars = [
    { empty: 'hết nước', at: thirstMinutes * 60, damage: v.thirst_damage_per_second },
    { empty: 'đói lả', at: hungerMinutes * 60, damage: v.hunger_damage_per_second },
  ].sort((a, b) => a.at - b.at);
  const [first, second] = bars;
  let death: number | null = null;
  if (first.damage > 0 && first.at + hp / first.damage <= second.at) death = first.at + hp / first.damage;
  else {
    const left = hp - (second.at - first.at) * first.damage, rate = first.damage + second.damage;
    if (rate > 0) death = second.at + left / rate;
  }
  const together = first.at === second.at ? `${first.empty} và ${second.empty}` : first.empty;
  const dies = death === null ? 'không mất máu' : `chết sau ${clock(death - first.at)}`;
  const later = first.at !== second.at && (death === null || second.at < death) ? ` (${second.empty} sau ${clock(second.at)})` : '';
  return `${label}: ${together} sau ${clock(first.at)}, ${dies}${later}`;
}

/** Plain sentences a designer can check, e.g. "Chạy liên tục: hết nước sau 3:00, chết sau 0:25". */
export function survivalSummary(raw: JsonValue | undefined, hp = 100): string[] {
  const v = survivalValues(raw);
  const salt = Number((v.salt_thirst_multiplier).toPrecision(6));
  return [
    modeSummary('Chạy liên tục', v.hunger_sprint_minutes, v.thirst_sprint_minutes, v, hp),
    modeSummary('Đứng yên', v.hunger_idle_minutes, v.thirst_idle_minutes, v, hp),
    `Cảnh báo khi một thanh còn ≤ ${v.warning_threshold} điểm; khi cạn, màn hình mờ theo nhịp ${v.blur_period_min}–${v.blur_period_max} s.`,
    `Uống nước mặn: nước tụt nhanh ×${salt} trong ${clock(v.salt_effect_seconds)}.`,
  ];
}

// Kiem tra tac dung them cua vat pham tieu hao.
export function extraEffectsErrors(raw: JsonValue | undefined, itemCode: JsonValue | undefined, items: ContentRecord[]): string[] {
  const effects = jsonObject(raw) as ConsumableExtraEffects, errors: string[] = [];
  if (typeof effects.returns_item === 'string' && effects.returns_item &&
    (effects.returns_item === itemCode || !items.some(item => item.code === effects.returns_item)))
    errors.push(`Vật phẩm trả lại "${effects.returns_item}" không có trong bản nháp hoặc trùng chính vật phẩm này.`);
  const multiplier = effects.thirst_drain_multiplier, seconds = effects.effect_seconds;
  if (typeof multiplier === 'number' && multiplier <= 0) errors.push('Hệ số khát phải lớn hơn 0.');
  if (typeof multiplier === 'number' && multiplier !== 1 && !(typeof seconds === 'number' && seconds > 0))
    errors.push('Có hệ số khát thì cần thời gian hiệu lực lớn hơn 0 giây.');
  return errors;
}

// Mo ta tac dung them bang mot cau.
export function extraEffectsSummary(raw: JsonValue | undefined, items: ContentRecord[]): string {
  const effects = jsonObject(raw) as ConsumableExtraEffects, parts: string[] = [];
  if (typeof effects.returns_item === 'string' && effects.returns_item) {
    const item = items.find(row => row.code === effects.returns_item);
    parts.push(`dùng xong trả lại ${String(item?.name || effects.returns_item)}`);
  }
  if (typeof effects.thirst_drain_multiplier === 'number' && typeof effects.effect_seconds === 'number' && effects.effect_seconds > 0)
    parts.push(`nước tụt nhanh ×${effects.thirst_drain_multiplier} trong ${clock(effects.effect_seconds)}`);
  return parts.length ? parts.join('; ').replace(/^./, char => char.toUpperCase()) + '.' : 'Không có tác dụng thêm.';
}
