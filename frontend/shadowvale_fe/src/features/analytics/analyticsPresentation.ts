// Dinh dang so cho bang va bieu do.
export const num = (value: number | string | null | undefined) => value == null ? '—' : Number(value).toLocaleString('en-GB', { maximumFractionDigits: 2 });
// Dinh dang ty le phan tram.
export const pct = (value: number | string | null | undefined) => value == null ? '—' : (Number(value) * 100).toFixed(1) + '%';
export const mapNames: Record<string, string> = { map00_tutorial: 'Tutorial', map01: 'Map 1', map02: 'Map 2' };
export const familyNames: Record<string, string> = { classical: 'Classical', quantum_inspired: 'Quantum-inspired', quantum_hardware: 'Quantum hardware' };
// CSV exports of GET /api/analytics/export/{dataset} (Admin and Analyst only); events need a window of at most 92 days.
export const exportDatasets = [
  ['sessions', 'Sessions'], ['coordination-results', 'Re-plans (coordination results)'], ['encounters', 'Encounters'], ['events', 'Events'],
] as const;
export type ExportDataset = typeof exportDatasets[number][0];
export const maxEventExportDays = 92;
// Kiem tra khoang ngay hop le cho export su kien.
export const eventsExportAllowed = (fromIso: string, toIso: string) => {
  const from = Date.parse(fromIso), to = Date.parse(toIso);
  return Number.isFinite(from) && Number.isFinite(to) && to >= from && to - from <= maxEventExportDays * 86400000;
};
// Lay ten file tu Content-Disposition, neu khong co thi dung ten du phong.
export const csvFileName = (contentDisposition: string | null | undefined, fallback: string) => {
  const header = contentDisposition ?? '';
  const encoded = /filename\*\s*=\s*UTF-8''([^;]+)/i.exec(header)?.[1];
  if (encoded) { try { return decodeURIComponent(encoded.trim()); } catch { /* malformed: try the plain name */ } }
  return /filename\s*=\s*"?([^";]+)"?/i.exec(header)?.[1]?.trim() || fallback;
};
