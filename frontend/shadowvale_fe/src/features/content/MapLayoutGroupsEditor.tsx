import { EyeOff } from 'lucide-react';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Checkbox } from '@/components/ui/checkbox';
import { mapImage } from '../analytics/mapImages';
import { sameGroups, type LayoutGroup, type LayoutPreset } from './mapDifficulty';

// Chon nhom canh vat can an tren anh map.
// Groups are drawn where Unity placed them on the same top-down picture as the heat map. A hidden group stops
// rendering in the game and, on Map 1, stops hiding the player from guards and the squad solver.
export function MapLayoutGroupsEditor({ mapCode, groups, presets, hidden, savedHidden, editable, error, onChange }: {
  mapCode: string; groups: LayoutGroup[]; presets: LayoutPreset[]; hidden: string[]; savedHidden?: string[];
  editable: boolean; error?: string; onChange: (hidden: string[]) => void;
}) {
  const image = mapImage(mapCode);
  const known = new Set(groups.map(group => group.id));
  const isHidden = (id: string) => hidden.includes(id);
  const changed = (id: string) => savedHidden !== undefined && savedHidden.includes(id) !== isHidden(id);
  // Bat tat mot nhom.
  const toggle = (id: string) => onChange(isHidden(id) ? hidden.filter(other => other !== id) : [...hidden, id]);
  const hiddenGroups = groups.filter(group => isHidden(group.id));
  const unknown = hidden.filter(id => !known.has(id));
  const sorted = [...groups].sort((a, b) => a.name.localeCompare(b.name));
  // Largest circles first, so a smaller group drawn inside or over a bigger one stays on top and clickable.
  const drawOrder = [...groups].sort((a, b) => b.radius - a.radius);

  return <div className="space-y-3">
    <div className="flex flex-wrap items-center gap-2" role="group" aria-label="Layout templates">
      <span className="text-xs text-muted-foreground">Start from:</span>
      {presets.map(preset => <Button key={preset.id} type="button" size="sm" disabled={!editable}
        variant={sameGroups(preset.hidden_groups, hidden) ? 'default' : 'outline'}
        aria-pressed={sameGroups(preset.hidden_groups, hidden)} title={preset.description}
        onClick={() => onChange([...preset.hidden_groups])}>{preset.name}</Button>)}
      <Button type="button" size="sm" variant="ghost" disabled={!editable || hidden.length === 0} onClick={() => onChange([])}>Show all</Button>
      <Button type="button" size="sm" variant="ghost" disabled={!editable || hiddenGroups.length === groups.length}
        onClick={() => onChange(groups.map(group => group.id))}>Hide all</Button>
    </div>
    <p role="status" className="text-sm">
      Hiding {hiddenGroups.length} of {groups.length} groups · {hiddenGroups.reduce((sum, group) => sum + group.objects, 0)} objects
      {hiddenGroups.some(group => group.blocks_sight) && <> · {hiddenGroups.filter(group => group.blocks_sight).length} no longer hide the player</>}
    </p>
    <div className="grid gap-3 lg:grid-cols-[minmax(0,3fr)_minmax(0,2fr)]">
      {image ? <div className="relative overflow-hidden rounded-md border bg-muted"
        style={{ aspectRatio: `${image.maxX - image.minX} / ${image.maxZ - image.minZ}` }}>
        <img src={image.url} alt={'Top-down view of ' + mapCode} className="absolute inset-0 size-full object-cover opacity-80" />
        {drawOrder.map(group => {
          const left = (group.x - image.minX) / (image.maxX - image.minX) * 100;
          const top = (image.maxZ - group.z) / (image.maxZ - image.minZ) * 100;
          const size = Math.max(2.5, group.radius * 2 / (image.maxX - image.minX) * 100);
          const off = isHidden(group.id);
          return <button key={group.id} type="button" disabled={!editable} aria-pressed={off}
            aria-label={`${group.name}: ${off ? 'hidden' : 'shown'}`} title={`${group.name} · ${group.objects} objects`}
            onClick={() => toggle(group.id)}
            className={'absolute -translate-x-1/2 -translate-y-1/2 rounded-full border-2 transition-colors focus-visible:z-10 disabled:cursor-default ' +
              (off ? 'border-dashed border-destructive bg-destructive/15' : 'border-emerald-300 bg-emerald-500/45') +
              (changed(group.id) ? ' ring-2 ring-amber-400' : '')}
            style={{ left: left + '%', top: top + '%', width: size + '%', aspectRatio: '1' }}>
            {group.blocks_sight && <EyeOff aria-hidden className="mx-auto size-3 text-white drop-shadow" />}
          </button>;
        })}
      </div> : <p className="text-sm text-muted-foreground">No map picture for {mapCode}; use the list.</p>}
      <ul className="max-h-96 space-y-1 overflow-y-auto pr-1" aria-label="Scenery groups">
        {sorted.map(group => <li key={group.id}>
          <label className="flex items-center gap-2 rounded-md px-2 py-1 text-sm hover:bg-muted/60">
            <Checkbox checked={isHidden(group.id)} disabled={!editable} onCheckedChange={() => toggle(group.id)}
              aria-label={`Hide ${group.name}`} />
            <span className={'flex-1 ' + (isHidden(group.id) ? 'text-muted-foreground line-through' : '')}>{group.name}</span>
            {changed(group.id) && <Badge variant="outline">Edited</Badge>}
            {group.blocks_sight && <Badge variant="secondary" title="Guards cannot see through these plants while they are shown.">Hides player</Badge>}
            <span className="text-xs tabular-nums text-muted-foreground">{group.objects}</span>
          </label>
        </li>)}
      </ul>
    </div>
    <p className="text-xs text-muted-foreground">Click a circle or tick a group to hide it in the game. Only low grass and ferns are listed, so this changes the scenery, not what guards can see.</p>
    {(error || unknown.length > 0) && <p role="alert" className="text-sm text-destructive">
      {error || `Unknown groups for this map: ${unknown.join(', ')}. Untick them or re-sync the Unity catalog.`}
    </p>}
  </div>;
}
