/**
 * Registry-aware money input model (UAT-03 U03).
 *
 * Presentation is derived from a canonical ASCII token on every render; grouping separators and native
 * digits per the central language/culture registry never enter the stored numeric value. Precision comes
 * from the trusted currency decimal places; no rounding or implicit conversion is performed — an amount
 * finer than the currency precision stays visibly invalid and is never emitted.
 */

const PERSIAN_DIGIT = /[۰-۹]/g;
const ARABIC_DIGIT = /[٠-٩]/g;

export function toAsciiNumberDigits(text: string): string {
  return text
    .replace(PERSIAN_DIGIT, (d) => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d)))
    .replace(ARABIC_DIGIT, (d) => String("٠١٢٣٤٥٦٧٨٩".indexOf(d)));
}

export type MoneyLocaleDigits = { chars: readonly string[]; group: string; decimal: string };

const localeCache = new Map<string, MoneyLocaleDigits>();

/** Native digit glyphs, grouping and decimal separators read from the culture's own number formatting. */
export function moneyLocaleDigits(culture: string): MoneyLocaleDigits {
  const cached = localeCache.get(culture);
  if (cached) return cached;
  let safeCulture = culture;
  try { new Intl.NumberFormat(culture); } catch { safeCulture = "en-US"; }
  const sequential = new Intl.NumberFormat(safeCulture, { useGrouping: false }).format(1234567890);
  const chars = [...sequential];
  const grouped = new Intl.NumberFormat(safeCulture, { useGrouping: true, maximumFractionDigits: 0 }).formatToParts(1234567);
  const group = grouped.find((part) => part.type === "group")?.value ?? ",";
  const fractionParts = new Intl.NumberFormat(safeCulture, { minimumFractionDigits: 1, maximumFractionDigits: 1 }).formatToParts(1.5);
  const decimal = fractionParts.find((part) => part.type === "decimal")?.value ?? ".";
  const result: MoneyLocaleDigits = { chars, group, decimal };
  localeCache.set(culture, result);
  return result;
}

export function localizeDigits(digits: string, culture: string): string {
  const { chars } = moneyLocaleDigits(culture);
  let out = "";
  for (const character of digits) {
    const code = character.charCodeAt(0);
    if (code >= 48 && code <= 57) out += chars[(code - 48 + 9) % 10] ?? character;
    else out += character;
  }
  return out;
}

/** Group a non-negative whole digit run using the culture's grouping separator and native digits. */
export function formatMoneyWhole(whole: string, culture: string): string {
  if (whole === "") return "";
  let grouped: string;
  try {
    grouped = new Intl.NumberFormat(culture, { useGrouping: true, maximumFractionDigits: 0 }).format(BigInt(whole));
  } catch {
    grouped = whole.replace(/\B(?=(\d{3})+(?!\d))/g, moneyLocaleDigits(culture).group);
  }
  return grouped;
}

/** Display form of a canonical ASCII token (grouped, native digits, decimal separator) while editing and on blur. */
export function formatMoneyInput(canonical: string, culture: string): string {
  if (canonical === "") return "";
  if (!/^[0-9]+(?:\.[0-9]+)?$/.test(canonical)) return canonical;
  const dot = canonical.indexOf(".");
  const whole = dot < 0 ? canonical : canonical.slice(0, dot);
  const fraction = dot < 0 ? "" : canonical.slice(dot + 1);
  const { decimal } = moneyLocaleDigits(culture);
  const wholeText = formatMoneyWhole(whole === "" ? "0" : whole, culture);
  return fraction === "" ? wholeText : `${wholeText}${decimal}${localizeDigits(fraction, culture)}`;
}

export type MoneyInputParse = { valid: boolean; canonical: string };

const MAX_PLAIN = 400;

/**
 * Parse arbitrary typed/pasted text into a canonical token.
 *
 * Accepted: native/Persian/Arabic digits, well-formed grouping separators, the locale decimal separator
 * (plus a plain `.`), leading/trailing boundary spaces. Rejected without healing: letters, exponents,
 * signs, malformed grouping (`12,34`), more than one decimal separator, or finer precision than the
 * trusted currency allows.
 */
export function parseMoneyInput(text: string, culture: string, decimalPlaces: number, options: { trustedGrouping?: boolean } = {}): MoneyInputParse {
  const invalid: MoneyInputParse = { valid: false, canonical: "" };
  if (typeof text !== "string") return invalid;
  const trimmed = toAsciiNumberDigits(text).replace(/^[\s   ]+|[\s   ]+$/g, "");
  if (trimmed === "") return { valid: true, canonical: "" };
  if (trimmed.length > MAX_PLAIN) return invalid;
  const { decimal, group } = moneyLocaleDigits(culture);
  const decimalChars = new Set<string>([decimal, "."]);
  // In cultures whose decimal separator is a comma, a comma is decimal, not grouping.
  const groupingChars = new Set<string>([" ", " ", " ", " ", "'", "٬", "٬", group]);
  if (decimal !== ",") groupingChars.add(",");
  if (decimal === ",") decimalChars.add(",");
  let working = trimmed;
  if (options.trustedGrouping) {
    // Separators in the field's own grouped display belong to presentation only; typed edits drop them.
    let stripped = "";
    for (const character of trimmed) if (!groupingChars.has(character)) stripped += character;
    working = stripped;
    if (working === "") return { valid: true, canonical: "" };
  }
  let decimalIndex = -1;
  for (let index = 0; index < working.length; index += 1) {
    const character = working[index]!;
    if (decimalChars.has(character)) {
      if (decimalIndex >= 0) return invalid;
      decimalIndex = index;
    }
  }
  const wholeText = decimalIndex >= 0 ? working.slice(0, decimalIndex) : working;
  const fractionText = decimalIndex >= 0 ? working.slice(decimalIndex + 1) : null;
  if (fractionText !== null) {
    if (fractionText === "") return invalid;
    if (!/^[0-9]+$/.test(fractionText)) return invalid;
  }
  let wholeDigits = "";
  if (wholeText === "") {
    // `.5` is accepted as `0.5`; a lone decimal separator is invalid.
    if (decimalIndex < 0) return invalid;
    wholeDigits = "0";
  } else if (/^[0-9]+$/.test(wholeText)) {
    wholeDigits = wholeText;
  } else {
    // Grouped whole: 1-3 initial digits, then groups of exactly 3 separated by a grouping character.
    let buffer = "";
    let groupDigitsCount = 0;
    let seenGroup = false;
    let currentGroupLength = 0;
    for (const character of wholeText) {
      if (/^[0-9]$/.test(character)) {
        buffer += character;
        currentGroupLength += 1;
        if (seenGroup && currentGroupLength > 3) return invalid;
        groupDigitsCount += 1;
      } else if (groupingChars.has(character)) {
        if (seenGroup && currentGroupLength !== 3) return invalid;
        if (!seenGroup && (buffer.length < 1 || buffer.length > 3)) return invalid;
        seenGroup = true;
        currentGroupLength = 0;
      } else {
        return invalid;
      }
    }
    if (!seenGroup || currentGroupLength !== 3 || groupDigitsCount === 0) return invalid;
    wholeDigits = buffer;
  }
  let fractionDigits = fractionText === null ? "" : fractionText;
  const precision = Number.isInteger(decimalPlaces) && decimalPlaces >= 0 && decimalPlaces <= 8 ? decimalPlaces : 0;
  if (fractionDigits.length > precision) {
    // Trailing zeros beyond the currency precision are harmless display; significant digits are refused.
    if (/^0+$/.test(fractionDigits.slice(precision))) fractionDigits = fractionDigits.slice(0, precision);
    else return invalid;
  }
  const wholeStripped = wholeDigits.replace(/^0+(?=\d)/, "");
  const fractionStripped = fractionDigits.replace(/0+$/, "");
  const canonical = fractionStripped === "" ? wholeStripped : `${wholeStripped}.${fractionStripped}`;
  // Overflow guard: safe integer in minor units of the trusted currency precision.
  const numeric = Number(canonical);
  if (!Number.isFinite(numeric)) return invalid;
  const scaled = Math.round(numeric * 10 ** precision);
  if (!Number.isSafeInteger(scaled)) return invalid;
  if (Math.abs(scaled / 10 ** precision - numeric) > 1e-9) return invalid;
  return { valid: true, canonical };
}

/** Number of digit characters (in any supported script) before the caret. */
export function moneyCaretDigitCount(text: string, caret: number): number {
  const normalized = toAsciiNumberDigits(text);
  let count = 0;
  for (let index = 0; index < Math.min(caret, normalized.length); index += 1) {
    if (normalized[index]! >= "0" && normalized[index]! <= "9") count += 1;
  }
  return count;
}

/** Offset in display text right after `digits` digit characters (never inside a group separator). */
export function moneyCaretForDigitCount(display: string, digits: number): number {
  if (digits <= 0) return 0;
  const normalized = toAsciiNumberDigits(display);
  let seen = 0;
  for (let index = 0; index < normalized.length; index += 1) {
    const character = normalized[index]!;
    if (character >= "0" && character <= "9") {
      seen += 1;
      if (seen === digits) return index + 1;
    }
  }
  return display.length;
}
