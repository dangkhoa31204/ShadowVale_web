import { formatNumericChange } from './numericRules';

const number = new Intl.NumberFormat('vi-VN', { maximumSignificantDigits: 15 });

// Hien cu, moi va muc tang giam.
export function NumericComparison({ before, after, afterLabel, beforeLabel = 'Hiện tại', unit = '', announce = false, compact = false }: {
  before: number | null;
  after: number | null;
  afterLabel: string;
  beforeLabel?: string;
  unit?: string;
  announce?: boolean;
  compact?: boolean;
}) {
  const change = formatNumericChange(before, after);
  const tone = change.direction === 'increase' ? 'text-success'
    : change.direction === 'decrease' ? 'text-destructive' : 'text-muted-foreground';
  const suffix = unit ? (unit === '%' ? '%' : ' ' + unit) : '';
  // Dinh dang gia tri so kem don vi.
  const value = (n: number | null) => n === null ? '—' : number.format(n) + suffix;
  return <div className={`grid grid-cols-2 gap-3 rounded-md border bg-muted/20 px-2.5 text-xs tabular-nums ${compact ? 'py-1.5' : 'py-2'}`}
    data-change={change.direction} aria-live={announce ? 'polite' : undefined}>
    <div className="min-w-0">
      <div className={compact ? 'sr-only' : 'text-muted-foreground'}>{beforeLabel}</div>
      <strong className="font-medium">{value(before)}</strong>
    </div>
    <div className="min-w-0">
      <div className={compact ? 'sr-only' : 'text-muted-foreground'}>{afterLabel}</div>
      <strong className={'font-semibold ' + (change.delta ? tone : 'text-foreground')}>{value(after)}</strong>
      {change.delta !== null && <span className={'ml-1.5 whitespace-nowrap ' + tone}>{change.delta === 0
        ? 'Không đổi'
        : (change.delta > 0 ? '+' : '') + number.format(change.delta) + (unit === '%' ? ' điểm %' : suffix)}</span>}
    </div>
  </div>;
}
