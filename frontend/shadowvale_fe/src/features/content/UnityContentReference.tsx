import { jsonObject } from './mapDifficulty';
import type { GameCatalog } from './gameCatalogApi';
import type { ContentBundle, ContentRecord } from './types';

const packs: Record<string, string> = {
  m1_patrol: 'Patrol soldier', m1_camp_guard: 'Camp guard', m1_operation_guard: 'Objective guard', m1_commander: 'Commander’s pouch',
};
const unused = ['scout', 'heavy'];

// Hien thong so dich tham chieu tu Unity.
export function EnemyDetails({ row, bundle }: { row: ContentRecord; bundle: ContentBundle }) {
  const code = String(row.code), stats = jsonObject(row.fsm_params);
  // Tra ten vat pham theo ma.
  const itemName = (id: unknown) => String(bundle.items.find(item => item.code === id)?.name ?? id ?? '');
  if (Object.hasOwn(packs, code)) {
    // Hien khoang gia tri cua thong so.
    const range = (min: unknown, max: unknown) => typeof min === 'number' && typeof max === 'number' ? `${Math.round(min * 100)}–${Math.round(max * 100)}%` : '—';
    return <section className="my-4 space-y-1 rounded-lg border p-4 text-sm" aria-label="Unity source">
      <h3 className="font-semibold">Map 1 · {packs[code]}</h3>
      <p>Select a loot table for the soldier’s pouch. Each soldier drops the weapon equipped in Unity.</p>
      <p className="text-muted-foreground">Weapon drop durability from Unity: {range(stats.drop_min, stats.drop_max)}{stats.sidearm ? ` · ${itemName(stats.sidearm)}: ${range(stats.sidearm_min, stats.sidearm_max)}` : ''}</p>
    </section>;
  }
  const text = code === 'boss_commander' ? 'Map 1 commander. Health, speed, vision range, and field of view use the published version. Loot comes from the commander’s pouch.'
    : code === 'grunt' ? 'Base soldier profile for Map 1. The combat stats below are for reference. Use Maps to adjust damage and detection range by difficulty.'
    : unused.includes(code) ? 'Default profile. Unity currently assigns it to neither Map 1 nor Map 2 soldier groups.'
    : 'Profile for this content version. Assign enemy groups in Unity to use them in game.';
  return <p className="my-4 rounded-lg border p-4 text-sm text-muted-foreground">{text}</p>;
}

// Hien nhom dich tham chieu cua Map 2.
export function MapTwoEnemyReference() {
  return <details className="mb-4 rounded-lg border p-3 text-sm">
    <summary className="cursor-pointer font-semibold">Map 2 enemy groups in Unity</summary>
    <dl className="mt-3 space-y-2 text-muted-foreground">
      <div><dt className="font-medium text-foreground">Day 2</dt><dd>Patrols and ambushes use the map difficulty for damage and detection range.</dd></div>
      <div><dt className="font-medium text-foreground">Night 2</dt><dd>Unity scripts control the searchlight patrol.</dd></div>
      <div><dt className="font-medium text-foreground">Night 3</dt><dd>The opening attack and defensive infantry waves use the map difficulty. Unity controls the tank and scripted groups.</dd></div>
    </dl>
  </details>;
}

// Hien vu khi do kich ban Unity dieu khien.
export function ScriptedWeapons({ catalog }: { catalog?: GameCatalog }) {
  const weapons = catalog?.weapons.filter(weapon => weapon.playable && weapon.scripted) ?? [];
  if (!weapons.length) return null;
  return <section className="mt-5 space-y-2" aria-label="Unity-scripted weapons">
    <h3 className="text-sm font-semibold">Unity-scripted weapons</h3>
    {weapons.map(weapon => <div className="rounded-lg border p-3 text-sm" key={weapon.id}><strong>{weapon.name}</strong><p className="text-muted-foreground">{weapon.id === 'knife' ? 'Melee attacks and knife damage are handled by Unity.' : 'Unity controls these stats.'}</p></div>)}
  </section>;
}
