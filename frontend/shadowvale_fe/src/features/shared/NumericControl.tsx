import { useId, useState, type ReactNode } from 'react';
import { NumericComparison } from './NumericComparison';
import { parseNumericInput, sliderBounds, sliderValue, type NumericRules } from './numericRules';

interface NumericControlProps extends NumericRules {
  label: string;
  value: number | null;
  savedValue?: number | null;
  unit?: string;
  disabled?: boolean;
  serverError?: string;
  /** Extra guidance or an action under the control. */
  note?: ReactNode;
  onChange: (value: number | null) => void;
  onError: (message: string) => void;
}

// Dong bo o so, thanh truot va loi nhap.
export function NumericControl({ label, value, savedValue, unit, disabled, serverError, note, onChange, onError, ...rules }: NumericControlProps) {
  const id = useId();
  const [edit, setEdit] = useState({ value, text: value === null ? '' : String(value), error: '' });
  if (edit.value !== value) setEdit({ value, text: value === null ? '' : String(value), error: '' });
  const range = sliderBounds(value, rules);
  // Kiem tra va cap nhat gia tri vua nhap.
  function input(text: string) {
    const parsed = parseNumericInput(text, rules);
    const error = parsed.valid ? '' : parsed.error;
    setEdit({ value: parsed.valid ? parsed.value : value, text, error });
    onError(error);
    if (parsed.valid) onChange(parsed.value);
  }
  const error = edit.error || serverError;
  return <div className={'sv-numeric-control' + (error ? ' has-error' : '')}>
    <div className="sv-numeric-heading"><label htmlFor={id}>{label}</label>{unit && <span>{unit}</span>}</div>
    <div className="sv-numeric-inputs">
      <input className="sv-range" type="range" aria-label={label + ' ' + 'slider'} min={range.min} max={range.max} step={range.step} value={value ?? range.min} disabled={disabled}
        aria-valuetext={value === null ? 'Not set' : `${value}${unit ? ' ' + unit : ''}`} onChange={e => input(String(sliderValue(e.target.value, range.step)))} />
      <input id={id} className="sv-numeric-value" type="text" inputMode={range.step < 1 ? 'decimal' : 'numeric'} value={edit.text} disabled={disabled}
        aria-invalid={!!error} aria-describedby={id + '-help'} placeholder={rules.nullable ? "Not set" : 'Value'} onChange={e => input(e.target.value)} />
    </div>
    {savedValue !== undefined && <NumericComparison before={savedValue} after={value} unit={unit} beforeLabel="Saved value" afterLabel="Editing" announce />}
    <div id={id + '-help'} className="sv-numeric-help">{error ? <span role="alert">{error}</span> : <><span>{range.min}</span><span>{value === null ? 'Optional · not set' : range.max}</span></>}</div>
    {note && <div className="mt-2 text-xs text-muted-foreground">{note}</div>}
  </div>;
}
