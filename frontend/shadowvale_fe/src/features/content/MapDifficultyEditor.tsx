import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Button } from '@/components/ui/button';
import { NumericControl } from '../shared/NumericControl';
import { gameCatalogApi } from './gameCatalogApi';
import { MapLayoutGroupsEditor } from './MapLayoutGroupsEditor';
import {
  defaultDifficultyProfile, difficultyFields, difficultyLevels, readDifficulty, withDifficulty, type DifficultyProfile,
} from './mapDifficulty';
import type { JsonValue } from './types';

// Chinh thong so va bo tri cua map.
// The Designer tunes one profile per map; it is stored for every difficulty level so any game build reads it.
export function MapDifficultyEditor({ mapCode, layout, savedLayout, editable, onChange, onError, errors }: {
  mapCode: string; layout: JsonValue | undefined; savedLayout?: JsonValue; editable: boolean;
  onChange: (value: JsonValue) => void; onError: (key: string, message: string) => void;
  errors: Record<string, string>;
}) {
  const { data, isPending, error } = useQuery({
    queryKey: ['game-catalog'],
    // Tai du lieu tham chieu tu Unity.
    queryFn: ({ signal }) => gameCatalogApi.get(signal),
    staleTime: 60_000,
  });
  const groups = data?.layoutGroups?.[mapCode];
  const presets = data?.layoutPresets?.[mapCode] ?? [];
  const difficulty = readDifficulty(layout, presets);
  const profile = difficulty.levels[difficulty.active_level];
  const saved = savedLayout === undefined ? null : readDifficulty(savedLayout, presets);
  const savedProfile = saved?.levels[saved.active_level];
  const [resetCount, setResetCount] = useState(0);
  const numericFields = ['guard_damage_percent', 'guard_vision_percent'] as const;
  // Ghi mot thong so cho moi muc do kho.
  const edit = (patch: Partial<DifficultyProfile>) => {
    const next = { ...profile, ...patch };
    onChange(withDifficulty(layout, { ...difficulty, levels: { easy: next, normal: next, hard: next } }));
  };
  // Loi tu server co the gan voi bat ky muc nao.
  const serverError = (field: string) => difficultyLevels.map(level => errors[level + '.' + field]).find(Boolean);

  return <section className="space-y-5 rounded-lg border bg-muted/20 p-4 sm:p-5" aria-labelledby="map-difficulty-title">
    <h3 id="map-difficulty-title" className="font-semibold">Guards &amp; layout</h3>
    {!groups?.length ? <p role="status" className="text-sm text-muted-foreground">
      {error ? 'Could not load layout groups from Unity Catalog.' : isPending ? 'Loading layout groups…' : 'Unity Catalog has no layout groups for this map.'}
    </p> : <>
      <div className="grid gap-3 md:grid-cols-2">
        {numericFields.map(field => <NumericControl key={field + ':' + resetCount}
          label={difficultyFields[field]} value={profile[field]} savedValue={editable ? savedProfile?.[field] ?? null : undefined} unit="%" disabled={!editable}
          min={50} max={150} sliderMin={50} sliderMax={150} step={1}
          serverError={serverError(field)}
          onError={message => onError(difficultyFields[field], message)}
          onChange={value => { if (value !== null) edit({ [field]: value }); }} />)}
      </div>
      <div>
        <p className="mb-2 text-xs text-muted-foreground">Scenery hidden on this map</p>
        <MapLayoutGroupsEditor mapCode={mapCode} groups={groups} presets={presets} hidden={profile.hidden_groups}
          savedHidden={editable ? savedProfile?.hidden_groups : undefined} editable={editable}
          error={serverError('hidden_groups') || serverError('layout_preset_id')}
          onChange={hidden => edit({ hidden_groups: hidden })} />
      </div>
      {editable && <Button type="button" size="sm" variant="outline" onClick={() => {
        for (const field of numericFields) onError(difficultyFields[field], '');
        setResetCount(value => value + 1);
        edit(defaultDifficultyProfile);
      }}>Reset defaults</Button>}
    </>}
  </section>;
}
