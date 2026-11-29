// A new record's code follows its name ("Súng trường Mosin" -> sung_truong_mosin) until the designer types a code
// of their own. Codes are what the game and telemetry look records up by, so they are fixed once saved (see
// recordFieldPolicy.ts); this only helps while the record is new.
const MaxLength = 64;

// Tao ma hop le tu ten hien thi.
/** Name -> code: no accents, lower case, words joined by "_", starts with a letter (bundle pattern ^[a-z][a-z0-9_]*$). */
export function codeFromName(name: string, fallbackStem = 'record'): string {
  const words = name.normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/[đĐ]/g, 'd').toLowerCase()
    .replace(/[^a-z0-9]+/g, '_').replace(/^_+|_+$/g, '');
  if (!words) return '';
  const code = /^[a-z]/.test(words) ? words : `${fallbackStem}_${words}`;
  return code.slice(0, MaxLength).replace(/_+$/, '');
}

// Them hau to de tranh trung ma.
/** The code itself, or code_2, code_3… when another record of the same kind already uses it. */
export function uniqueCode(code: string, taken: Iterable<string>): string {
  const used = new Set(taken);
  if (!used.has(code)) return code;
  for (let n = 2; ; n++) {
    const suffix = '_' + n, candidate = code.slice(0, MaxLength - suffix.length).replace(/_+$/, '') + suffix;
    if (!used.has(candidate)) return candidate;
  }
}

// Goi y ma ban ghi tu ten vua nhap.
/** The code a name would get among the other records' codes. */
export function suggestCode(name: string, taken: Iterable<string>, fallbackStem?: string): string {
  const code = codeFromName(name, fallbackStem);
  return code ? uniqueCode(code, taken) : '';
}

// Cap nhat ma goi y khi doi ten.
/**
 * The code to keep after the name changes: it follows the name while it is still the placeholder a new record
 * starts with (new_items_1…) or the code the previous name gave; a code the designer typed is left alone.
 */
export function codeAfterRename(code: string, previousName: string, nextName: string, taken: Iterable<string>, fallbackStem?: string): string {
  const others = [...taken];
  const followsName = !code || /^new_[a-z_]+_\d+$/.test(code) || code === suggestCode(previousName, others, fallbackStem);
  if (!followsName) return code;
  return suggestCode(nextName, others, fallbackStem) || code;
}
