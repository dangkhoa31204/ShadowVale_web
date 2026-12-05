import { test } from 'node:test';
import assert from 'node:assert/strict';
import { playStyleDistribution, questFunnel } from '../src/features/analytics/analyticsMetrics.ts';
import type { TelemetryEvent } from '../src/features/analytics/analyticsService.ts';

let nextId = 0;
const event = (session_id: string, event_type: string, payload: TelemetryEvent['payload']): TelemetryEvent =>
  ({ id: nextId++, session_id, client_event_id: String(nextId), event_type, map_code: 'map01', pos_x: null, pos_y: null, occurred_at: '', payload });

test('quest funnel counts distinct sessions per step in the defined objective order', () => {
  const q = { quest_code: 'recon' };
  const events = [
    event('s1', 'quest_started', q), event('s2', 'quest_started', q), event('s3', 'quest_started', q),
    event('s1', 'objective_completed', { ...q, objective_id: 'reach' }), event('s1', 'objective_completed', { ...q, objective_id: 'reach' }),
    event('s2', 'objective_completed', { ...q, objective_id: 'reach' }),
    event('s1', 'objective_completed', { ...q, objective_id: 'escape' }), event('s1', 'quest_completed', q),
    event('s1', 'objective_completed', { ...q, objective_id: 'bonus' }),
    event('s4', 'quest_started', { quest_code: 'other' }),
  ];
  assert.deepEqual(questFunnel(events, 'recon', ['reach', 'escape']).map(step => [step.label, step.count]),
    [['Started', 3], ['reach', 2], ['escape', 1], ['bonus', 1], ['Completed', 1]]);
});

test('stealth vs combat groups sessions by their share of takedown kills', () => {
  const kills = [
    event('stealth', 'enemy_killed', { method: 'takedown' }), event('stealth', 'enemy_killed', { method: 'takedown' }),
    event('mostlyStealth', 'enemy_killed', { method: 'takedown' }), event('mostlyStealth', 'enemy_killed', { method: 'weapon' }),
    event('mostlyCombat', 'enemy_killed', { method: 'takedown' }), event('mostlyCombat', 'enemy_killed', { method: 'weapon' }), event('mostlyCombat', 'enemy_killed', { method: 'weapon' }),
    event('combat', 'enemy_killed', { method: 'weapon' }),
  ];
  const result = playStyleDistribution(kills);
  assert.equal(result.sessions, 4);
  assert.deepEqual(result.groups.map(g => g.count), [1, 1, 1, 1]);
  assert.deepEqual(playStyleDistribution([]), { sessions: 0, groups: result.groups.map(g => ({ ...g, count: 0 })) });
});

test('CSV export takes the file name from Content-Disposition and falls back when it is hidden', async () => {
  const { csvFileName } = await import('../src/features/analytics/analyticsPresentation.ts');
  assert.equal(csvFileName("attachment; filename*=UTF-8''sessions-human-20261204-101500.csv", 'x.csv'), 'sessions-human-20261204-101500.csv');
  assert.equal(csvFileName('attachment; filename="encounters.csv"', 'x.csv'), 'encounters.csv');
  assert.equal(csvFileName(undefined, 'coordination-results-human.csv'), 'coordination-results-human.csv');
  assert.equal(csvFileName("attachment; filename*=UTF-8''%E0%A4%A", 'fallback.csv'), 'fallback.csv');
});

test('events export is limited to a window of at most 92 days', async () => {
  const { eventsExportAllowed } = await import('../src/features/analytics/analyticsPresentation.ts');
  assert.equal(eventsExportAllowed('2026-12-01T00:00:00.000Z', '2026-12-04T23:59:59.999Z'), true);
  assert.equal(eventsExportAllowed('2026-01-01T00:00:00.000Z', '2026-12-04T00:00:00.000Z'), false);
  assert.equal(eventsExportAllowed('2026-12-04T00:00:00.000Z', '2026-12-01T00:00:00.000Z'), false);
  assert.equal(eventsExportAllowed('', ''), false);
});
