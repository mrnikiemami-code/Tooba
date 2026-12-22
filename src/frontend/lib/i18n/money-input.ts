/**
 * Registry-aware money input model (UAT-03 U03).
 *
 * Presentation is derived from a canonical ASCII token on every render; grouping separators and native
 * digits per the central language/culture registry never enter the stored numeric value. Precision comes
 * from the trusted currency decimal places; no rounding or implicit conversion is performed — an amount
 * finer than the currency precision stays visibly invalid and is never emitted.
 */

const decimalDigit = new RegExp("\\p{Decimal_Number}", "u");
const decimalDigits = new RegExp("\\p{Decimal_Number}", "gu");

/** Every Unicode decimal digit set is a consecutive zero-to-nine block. Adjacent
 * blocks (e.g. mathematical digits) are handled modulo ten, not a language list. */
export function toAsciiNumberDigits(text: string): string {
  return text.replace(decimalDigits, digit => {
    const code = digit.codePointAt(0)!;
    let start = code;
    while (start > 0 && decimalDigit.test(String.fromCodePoint(start - 1))) start--;
    return String((code - start) % 10);
  });
}

export type MoneyLocaleDigits = { chars: readonly string[]; group: string; decimal: string; groupWidths: readonly number[] };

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
  const groupWidths = new Intl.NumberFormat(safeCulture, { useGrouping: true, maximumFractionDigits: 0 })
    .formatToParts(BigInt("123456789012345678901234567890"))
    .filter(part => part.type === "integer").map(part => [...part.value].length).reverse();
  const result: MoneyLocaleDigits = { chars, group, decimal, groupWidths };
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
  const { decimal, group, groupWidths } = moneyLocaleDigits(culture);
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
    // Validate the selected culture's actual grouping widths (e.g. 12,34,567
    // rather than assuming that every culture groups in threes).
    const groups: string[] = [];
    let buffer = "";
    for (const character of wholeText) {
      if (/^[0-9]$/.test(character)) buffer += character;
      else if (groupingChars.has(character)) {
        if (!buffer) return invalid;
        groups.push(buffer);
        buffer = "";
      } else return invalid;
    }
    if (!buffer || !groups.length) return invalid;
    groups.push(buffer);

    // Inspect groups from the right; the first (leftmost) may be shorter.
    for (let index = 0; index < groups.length; index++) {
      const size = groupWidths[Math.min(index, groupWidths.length - 2)] ?? 3;
      const actual = groups[groups.length - 1 - index]!.length;
      if (index === groups.length - 1 ? actual > size : actual !== size) return invalid;
    }
    wholeDigits = groups.join("");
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
  return [...text.slice(0, Math.max(0, caret))].filter(character => decimalDigit.test(character)).length;
}

/** Offset in display text right after `digits` digit characters (never inside a group separator). */
export function moneyCaretForDigitCount(display: string, digits: number): number {
  if (digits <= 0) return 0;
  let seen = 0;
  let offset = 0;
  for (const character of display) {
    offset += character.length;
    if (decimalDigit.test(character) && ++seen === digits) return offset;
  }
  return display.length;
}
