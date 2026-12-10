import rawLayouts from './map-layout.json';
import type { JsonValue } from './types';

export const difficultyLevels = ['easy', 'normal', 'hard'] as const;
export type DifficultyLevel = typeof difficultyLevels[number];

export const difficultyLabels: Record<DifficultyLevel, string> = {
  easy: 'Easy', normal: 'Normal', hard: 'Hard',
};

export const difficultyFields = {
  guard_damage_percent: 'Guard damage',
  guard_vision_percent: 'Detection range',
} as const;

export const hiddenGroupsLabel = 'Hidden scenery';

// A cluster of scenery Unity lets the Designer hide (MapLayoutGroup). x/z are world coordinates, as on the heat map.
export interface LayoutGroup {
  id: string;
  name: string;
  x: number;
  z: number;
  radius: number;
  objects: number;
  blocks_sight: boolean;
}

// A ready-made set of hidden groups (the former layout presets).
export interface LayoutPreset {
  id: string;
  name: string;
  description: string;
  hidden_groups: string[];
}

export interface MapLayout { groups: LayoutGroup[]; presets: LayoutPreset[] }

export interface DifficultyProfile {
  guard_damage_percent: number;
  guard_vision_percent: number;
  hidden_groups: string[];
}
export interface MapDifficulty {
  active_level: DifficultyLevel;
  levels: Record<DifficultyLevel, DifficultyProfile>;
}

export const defaultDifficultyProfile: DifficultyProfile = {
  guard_damage_percent: 100, guard_vision_percent: 100, hidden_groups: [],
};

export const bundledMapLayouts: Record<string, MapLayout> = rawLayouts;

// Doc gia tri JSON duoi dang object.
export function jsonObject(value: unknown): Record<string, JsonValue> {
  return value && typeof value === 'object' && !Array.isArray(value) ? value as Record<string, JsonValue> : {};
}

// Doc do kho va ap dung gia tri mac dinh.
// hidden_groups wins; a level saved before it existed is read through its legacy layout_preset_id template.
export function readDifficulty(layout: unknown, presets: LayoutPreset[] = []): MapDifficulty {
  const data = jsonObject(jsonObject(jsonObject(layout).game_rules).difficulty);
  const profiles = jsonObject(data.levels);
  // Doc cau hinh cua mot muc do kho.
  function profile(level: DifficultyLevel): DifficultyProfile {
    const value = jsonObject(profiles[level]);
    const legacy = typeof value.layout_preset_id === 'string'
      ? presets.find(preset => preset.id === value.layout_preset_id)?.hidden_groups ?? [] : [];
    return {
      guard_damage_percent: typeof value.guard_damage_percent === 'number' ? value.guard_damage_percent : 100,
      guard_vision_percent: typeof value.guard_vision_percent === 'number' ? value.guard_vision_percent : 100,
      hidden_groups: Array.isArray(value.hidden_groups)
        ? [...new Set(value.hidden_groups.filter((id): id is string => typeof id === 'string'))]
        : [...legacy],
    };
  }
  return {
    active_level: data.active_level === 'easy' || data.active_level === 'hard' ? data.active_level : 'normal',
    levels: { easy: profile('easy'), normal: profile('normal'), hard: profile('hard') },
  };
}

// Ghi do kho vao layout cua map. Drops the legacy layout_preset_id: hidden_groups replaces it.
export function withDifficulty(layout: unknown, difficulty: MapDifficulty): JsonValue {
  const current = jsonObject(layout);
  // Ghi mot muc do kho.
  const level = (profile: DifficultyProfile) => ({
    guard_damage_percent: profile.guard_damage_percent,
    guard_vision_percent: profile.guard_vision_percent,
    hidden_groups: [...new Set(profile.hidden_groups)],
  });
  return {
    ...current,
    game_rules: {
      ...jsonObject(current.game_rules),
      difficulty: {
        active_level: difficulty.active_level,
        levels: {
          easy: level(difficulty.levels.easy),
          normal: level(difficulty.levels.normal),
          hard: level(difficulty.levels.hard),
        },
      },
    },
  };
}

// So nhom an cung tap hop.
export function sameGroups(a: string[], b: string[]) {
  return a.length === b.length && a.every(id => b.includes(id));
}
