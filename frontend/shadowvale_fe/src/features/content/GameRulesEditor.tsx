import { useRef } from 'react';
import { Button } from '@/components/ui/button';
import { NativeSelect, NativeSelectOption } from '@/components/ui/native-select';
import { NumericControl } from '../shared/NumericControl';
import { jsonObject } from './mapDifficulty';
import { survivalDefaults, survivalErrors, survivalSections, survivalSummary } from './survival';
import type { RuleSection } from './designerPresentation';
import type { ContentBundle, ContentRecord, JsonValue } from './types';

type NumberField = [key: string, label: string, min: number, max: number, step: number];
const adaptiveFields: NumberField[] = [
  ['lowAmmo', 'Low-ammo threshold', 0, 10000, 1],
  ['ammoBoost', 'Ammo drop multiplier', 0.01, 1000, 0.01],
  ['lowHealth', 'Low-health threshold', 0, 1, 0.01],
  ['medkitBoost', 'Medkit drop multiplier', 0.01, 1000, 0.01],
  ['medkitPity', 'Rolls before a guaranteed medkit', 1, 10000, 1],
];
const repairFields: NumberField[] = [
  ['fieldFraction', 'Field repair durability fraction', 0, 1, 0.01],
  ['fieldSeconds', 'Field repair time (seconds)', 0.01, 600, 0.01],
  ['salvageSeconds', 'Salvage time (seconds)', 0.01, 600, 0.01],
  ['benchQuarterParts', 'Parts per 25% durability restored', 1, 10000, 1],
  ['benchOilFrom', 'Gun oil threshold', 0, 1, 0.01],
  ['benchDiscountLevel', 'Engineering level for cost discount', 0, 10000, 1],
  ['salvageBonusLevel', 'Engineering level for salvage bonus', 0, 10000, 1],
];
const logisticsFields: NumberField[] = [
  ['turnInFloor', 'Minimum weapon trade-in multiplier', 0, 1, 0.01],
  ['turnInCeiling', 'Maximum weapon trade-in multiplier', 0, 1, 0.01],
];

// Doc danh sach tu gia tri JSON.
const list = (value: JsonValue | undefined) => Array.isArray(value) ? value : [];
// Tao danh sach lua chon vat pham.
const itemOptions = (items: ContentRecord[]) => items.map(item => ({ value: String(item.code), label: String(item.name || item.code) }));

// Hien bieu mau quy tac gameplay.
export function GameRulesEditor({ section, layout, stockLayout, savedLayout, savedStockLayout, hasSharedRules, bundle, editable, onChange, onStockChange, onError }: {
  section: RuleSection; layout: JsonValue | undefined; stockLayout: JsonValue | undefined; savedLayout?: JsonValue; savedStockLayout?: JsonValue; hasSharedRules: boolean;
  bundle: ContentBundle; editable: boolean;
  onChange: (value: JsonValue) => void; onStockChange: (value: JsonValue) => void; onError: (message: string) => void;
}) {
  const fieldErrors = useRef<Record<string, string>>({});
  // Chuyen loi kiem tra ve bieu mau.
  const report = (key: string, message: string) => {
    fieldErrors.current[key] = message;
    onError(Object.entries(fieldErrors.current).filter(([, error]) => error).map(([field, error]) => field + ': ' + error).join(' '));
  };
  const current = jsonObject(layout), rules = jsonObject(current.game_rules);
  const stock = jsonObject(stockLayout), stockRules = jsonObject(stock.game_rules);
  // Cap nhat vat pham trong danh sach hang.
  const changeStock = (offers: JsonValue[]) => onStockChange({ ...stock, game_rules: { ...stockRules, trade_offers: offers } });
  const repair = jsonObject(rules.repair), adaptive = jsonObject(rules.adaptive);
  const logistics = jsonObject(rules.logistics), crafting = jsonObject(rules.field_crafting);
  const survival = jsonObject(rules.survival), savedSurvival = jsonObject(jsonObject(jsonObject(savedLayout).game_rules).survival);
  const savedRules = jsonObject(jsonObject(savedLayout).game_rules);
  const savedStockRules = jsonObject(jsonObject(savedStockLayout).game_rules);
  const savedLogistics = jsonObject(savedRules.logistics);
  // Tim dong goc de doi chieu thay doi.
  const savedRow = (rows: JsonValue | undefined, key: string, value: JsonValue | undefined) =>
    jsonObject(list(rows).find(row => jsonObject(row)[key] === value));
  const weapons = itemOptions(bundle.items.filter(item => item.item_type === 'weapon'));
  const ammo = itemOptions(bundle.items.filter(item => item.item_type === 'ammo'));
  const items = itemOptions(bundle.items);
  // Ghi thay doi vao dong dang sua.
  const change = (key: string, value: JsonValue) => onChange({ ...current, game_rules: { ...rules, [key]: value } });
  // Gui yeu cau cap nhat ban ghi.
  const update = (key: string, value: Record<string, JsonValue>, field: string, next: JsonValue) => {
    const updated = { ...value, [field]: next };
    if (next === null) delete updated[field];
    change(key, updated);
  };

  // Hien o nhap so cho quy tac.
  function number([key, label, min, max, step]: NumberField, value: JsonValue | undefined,
    save: (value: number | null) => void, prefix: string, saved: JsonValue | undefined, nullable = false) {
    return <NumericControl key={key + ':' + prefix} label={label} value={typeof value === 'number' ? value : null}
      savedValue={editable ? (typeof saved === 'number' ? saved : null) : undefined}
      min={min} max={max} step={step} nullable={nullable} disabled={!editable}
      onError={message => report(prefix + ' · ' + label, message)} onChange={save} />;
  }
  // Hien danh sach lua chon cho quy tac.
  function select(label: string, value: JsonValue | undefined, options: { value: string; label: string }[], save: (value: string) => void) {
    const selected = typeof value === 'string' ? value : '';
    return <label>{label}<NativeSelect className="mt-1 w-full" value={selected} disabled={!editable}
      onChange={event => save(event.target.value)}>
      {!selected && <NativeSelectOption value="" disabled>Select {label.toLowerCase()}</NativeSelectOption>}
      {selected && !options.some(option => option.value === selected) && <NativeSelectOption value={selected}>{selected}</NativeSelectOption>}
      {options.map(option => <NativeSelectOption key={option.value} value={option.value}>{option.label}</NativeSelectOption>)}
    </NativeSelect></label>;
  }
  // Thay du lieu cua muc dang chinh.
  function replace(rows: JsonValue[], index: number, patch: Record<string, JsonValue>) {
    return rows.map((row, i) => i === index ? { ...jsonObject(row), ...patch } : row);
  }
  const offers = list(stockRules.trade_offers);
  const weights = list(rules.tier_odds);
  const turnIn = list(logistics.materialTrade);
  const availableRecipe = bundle.crafting_recipes.find(recipe => !Object.hasOwn(crafting, String(recipe.code)));
  const questOptions = bundle.quests.filter(quest => quest.code === 'map02_chapter').flatMap(quest => list(quest.objectives).map(objective => {
    const row = jsonObject(objective);
    return { value: String(row.id ?? ''), label: String(row.title ?? row.id ?? '') };
  })).filter((option, index, options) => !!option.value && options.findIndex(other => other.value === option.value) === index);
  const rewards = list(logistics.mapTwoRewards);
  const nextWeapon = weapons.find(option => !offers.some(row => jsonObject(row).gun === option.value));
  const nextMaterial = items.find(option => !turnIn.some(row => jsonObject(row).id === option.value));
  const nextObjective = questOptions.find(option => !rewards.some(row => jsonObject(row).id === option.value));

  return <div className="space-y-4 text-sm">
    {section === 'trade' && <>
      <section className="space-y-3 rounded-lg border p-4">
        <h3 className="font-semibold">Camp stock</h3>
        <p className="text-muted-foreground">Choose weapons and bundled ammo. Prices use each item’s base value.</p>
        {offers.map((entry, index) => {
          const row = jsonObject(entry), prefix = 'Camp stock ' + (index + 1);
          // Ghi gia tri vua chinh vao ban nhap.
          const edit = (patch: Record<string, JsonValue>) => changeStock(replace(offers, index, patch));
          return <div key={index} className="grid items-start gap-3 rounded-md border p-3 md:grid-cols-[1fr_1fr_1fr_auto]">
            {select('Weapon', row.gun, weapons, gun => edit({ gun }))}
            {select('Bundled ammo', row.ammo, ammo, value => edit({ ammo: value }))}
            {number(['rounds', 'Rounds', 1, 9999, 1], row.rounds, value => edit({ rounds: value }), prefix, savedRow(savedStockRules.trade_offers, 'gun', row.gun).rounds)}
            {editable && <Button type="button" variant="outline" onClick={() => {
              report(prefix + ' · Rounds', '');
              changeStock(offers.filter((_, i) => i !== index));
            }}>Remove</Button>}
          </div>;
        })}
        {editable && nextWeapon && ammo[0] && <Button type="button" variant="outline"
          onClick={() => changeStock([...offers, { gun: nextWeapon.value, ammo: ammo[0].value, rounds: 1 }])}>Add offer</Button>}
      </section>
    </>}
    {section === 'loot' && <section className="space-y-4 rounded-lg border p-4">
          <p className="text-muted-foreground">Tier weights determine which loot tier is rolled. Set item weights in Loot entries.</p>
          <h4 className="font-medium">Loot tier weights</h4>
          {weights.length === 4
            ? <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">{weights.map((value, index) =>
              number([String(index), 'Tier ' + (index + 1), 0, 100000, 0.01], value,
                next => change('tier_odds', weights.map((old, i) => i === index ? next : old)), 'Loot', list(savedRules.tier_odds)[index]))}</div>
            : editable && <Button type="button" variant="outline" onClick={() => change('tier_odds', [52, 38, 8, 2])}>Set tier weights</Button>}
          <h4 className="font-medium">Adaptive drops</h4>
          <div className="grid gap-3 sm:grid-cols-2">{adaptiveFields.map(field =>
            number(field, adaptive[field[0]], value => update('adaptive', adaptive, field[0], value), 'Adaptive loot', jsonObject(savedRules.adaptive)[field[0]], true))}</div>
    </section>}
    {section === 'trade' && hasSharedRules && <section className="space-y-4 rounded-lg border p-4">
        <h3 className="font-semibold">Trade materials for points</h3>
        {turnIn.map((entry, index) => {
          const row = jsonObject(entry), prefix = 'Material trade ' + (index + 1);
          // Ghi gia tri vua chinh vao ban nhap.
          const edit = (patch: Record<string, JsonValue>) => update('logistics', logistics, 'materialTrade', replace(turnIn, index, patch));
          return <div key={index} className="grid items-start gap-3 rounded-md border p-3 md:grid-cols-[1fr_1fr_auto]">
            {select('Material', row.id, items, id => edit({ id }))}
            {number(['points', 'Points', 0, 1000000, 1], row.points, value => edit({ points: value }), prefix, savedRow(savedLogistics.materialTrade, 'id', row.id).points)}
            {editable && <Button type="button" variant="outline" onClick={() => {
              report(prefix + ' · Points', '');
              update('logistics', logistics, 'materialTrade', turnIn.filter((_, i) => i !== index));
            }}>Remove</Button>}
          </div>;
        })}
        {editable && nextMaterial && <Button type="button" variant="outline"
          onClick={() => update('logistics', logistics, 'materialTrade', [...turnIn, { id: nextMaterial.value, points: 1 }])}>Add material</Button>}
        <div className="grid gap-3 sm:grid-cols-2">{logisticsFields.map(field =>
          number(field, logistics[field[0]], value => update('logistics', logistics, field[0], value), 'Trade-in', savedLogistics[field[0]], true))}</div>
    </section>}
    {section === 'missions' && <section className="space-y-4 rounded-lg border p-4">
        <h3 className="font-semibold">Map 1 campaign points</h3>
        {list(logistics.operationCredit).length === 4 && <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
          {list(logistics.operationCredit).map((value, index) =>
            number([String(index), 'Campaign points ' + (index + 1), 0, 1000000, 1], value,
              next => update('logistics', logistics, 'operationCredit', list(logistics.operationCredit).map((old, i) => i === index ? next : old)), 'Campaign points', list(savedLogistics.operationCredit)[index]))}
        </div>}
        {(rewards.length > 0 || questOptions.length > 0) && <>
          <h4 className="font-medium">Map 2 mission points</h4>
          {rewards.map((entry, index) => {
            const row = jsonObject(entry), prefix = 'Mission points ' + (index + 1);
            // Ghi gia tri vua chinh vao ban nhap.
            const edit = (patch: Record<string, JsonValue>) => update('logistics', logistics, 'mapTwoRewards', replace(rewards, index, patch));
            return <div key={index} className="grid items-start gap-3 rounded-md border p-3 md:grid-cols-[1fr_1fr_auto]">
              {select('Objective', row.id, questOptions, id => edit({ id }))}
              {number(['points', 'Points', 0, 1000000, 1], row.points, value => edit({ points: value }), prefix, savedRow(savedLogistics.mapTwoRewards, 'id', row.id).points)}
              {editable && <Button type="button" variant="outline" onClick={() => {
                report(prefix + ' · Points', '');
                update('logistics', logistics, 'mapTwoRewards', rewards.filter((_, i) => i !== index));
              }}>Remove</Button>}
            </div>;
          })}
          {editable && nextObjective && <Button type="button" variant="outline"
            onClick={() => update('logistics', logistics, 'mapTwoRewards', [...rewards, { id: nextObjective.value, points: 1 }])}>Add mission points</Button>}
        </>}
    </section>}
    {section === 'survival' && <section className="space-y-4 rounded-lg border p-4" data-testid="survival-rules">
      <h3 className="font-semibold">Đói và khát</h3>
      <p className="text-muted-foreground">Dùng chung cho Map 1 và Map 2. Thời gian nhập theo phút: số phút một thanh đầy tụt về 0. Để trống một ô thì game dùng mặc định ghi cạnh tên.</p>
      <div className="rounded-md border bg-muted/20 p-3" aria-live="polite">
        <h4 className="font-medium">Suy ra với HP 100</h4>
        <ul className="mt-2 list-disc space-y-1 pl-5" data-testid="survival-summary">{survivalSummary(rules.survival).map(line => <li key={line}>{line}</li>)}</ul>
      </div>
      {survivalErrors(rules.survival).map(error => <p key={error} role="alert" className="text-destructive">{error}</p>)}
      {survivalSections.map(group => <fieldset key={group.title} className="space-y-3 rounded-md border p-3">
        <legend className="px-1 font-medium">{group.title}</legend>
        {group.help && <p className="text-muted-foreground">{group.help}</p>}
        <div className="grid gap-3 sm:grid-cols-2">{group.fields.map(field =>
          <NumericControl key={field.key} label={`${field.label} · mặc định ${survivalDefaults[field.key]}`} unit={field.unit}
            value={typeof survival[field.key] === 'number' ? survival[field.key] as number : null}
            savedValue={editable ? (typeof savedSurvival[field.key] === 'number' ? savedSurvival[field.key] as number : null) : undefined}
            min={field.min} max={field.max} step={field.step} sliderMin={field.min} sliderMax={field.sliderMax} nullable disabled={!editable}
            onError={message => report('Sinh tồn · ' + field.label, message)} onChange={value => update('survival', survival, field.key, value)} />)}
        </div>
      </fieldset>)}
      {editable && <Button type="button" variant="outline" onClick={() => {
        survivalSections.flatMap(group => group.fields).forEach(field => report('Sinh tồn · ' + field.label, ''));
        change('survival', { ...survivalDefaults });
      }}>Điền mặc định của game</Button>}
    </section>}
    {section === 'crafting' &&
      <section className="space-y-4 rounded-lg border p-4">
          <h3 className="font-semibold">Repair and salvage</h3>
          <div className="grid gap-3 sm:grid-cols-2">{repairFields.map(field =>
            number(field, repair[field[0]], value => update('repair', repair, field[0], value), 'Repair', jsonObject(savedRules.repair)[field[0]], true))}</div>
          <h4 className="font-medium">Field crafting</h4>
          {Object.entries(crafting).map(([code, settings]) => {
            const row = jsonObject(settings);
            // Ghi gia tri vua chinh vao ban nhap.
            const edit = (patch: Record<string, JsonValue>) => update('field_crafting', crafting, code, { ...row, ...patch });
            return <fieldset key={code} className="grid items-start gap-3 rounded-md border p-3 md:grid-cols-[1fr_1fr_auto]">
              <legend>{String(bundle.crafting_recipes.find(recipe => recipe.code === code)?.name || code)}</legend>
              {number(['seconds', 'Time (seconds)', 0, 600, 0.01], row.seconds, value => edit({ seconds: value }), code, jsonObject(jsonObject(savedRules.field_crafting)[code]).seconds)}
              {number(['max_batch', 'Items per batch', 1, 1000, 1], row.max_batch, value => edit({ max_batch: value }), code, jsonObject(jsonObject(savedRules.field_crafting)[code]).max_batch)}
              {editable && <Button type="button" variant="outline" onClick={() => {
                report(code + ' · Time (seconds)', '');
                report(code + ' · Items per batch', '');
                update('field_crafting', crafting, code, null);
              }}>Remove</Button>}
            </fieldset>;
          })}
          {editable && availableRecipe && select('Add field recipe', '', bundle.crafting_recipes
            .filter(recipe => !Object.hasOwn(crafting, String(recipe.code))).map(recipe => ({ value: String(recipe.code), label: String(recipe.name || recipe.code) })),
          code => update('field_crafting', crafting, code, { seconds: 5, max_batch: 1 }))}
      </section>}
  </div>;
}
