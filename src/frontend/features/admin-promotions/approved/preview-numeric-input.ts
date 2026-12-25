import { moneyLocaleDigits, toAsciiNumberDigits } from "../../../lib/i18n/money-input.ts";

/** These compact fields display ungrouped numbers. Never reinterpret a group separator
 * as a decimal in cultures that do not use it as their decimal separator. */
function normalizedDecimal(raw: string, culture: string): string {
  const decimal = moneyLocaleDigits(culture).decimal;
  const text = toAsciiNumberDigits(raw).trim();
  return decimal === "." ? text : text.split(decimal).join(".");
}

export function parsePreviewGiftQuantity(raw: string, culture: string): number | null {
  const text = normalizedDecimal(raw, culture);
  if (!/^\d+(?:\.\d+)?$/.test(text)) return null;
  const value = Number(text);
  return Number.isFinite(value) ? value : null;
}

/** Empty input is distinct from invalid input so clearing does not turn into zero. */
export function parsePreviewTierInteger(raw: string): number | null | undefined {
  const text = toAsciiNumberDigits(raw).trim();
  if (text === "") return null;
  if (!/^\d+$/.test(text)) return undefined;
  const value = Number(text);
  return Number.isSafeInteger(value) ? value : undefined;
}

export function parsePreviewTierPercentageBps(raw: string, culture: string): number | null | undefined {
  const text = normalizedDecimal(raw, culture);
  if (text === "") return null;
  // Permit a trailing decimal while the user is editing; preserve the existing two-place rule.
  if (!/^\d+(?:\.\d{0,2})?$/.test(text)) return undefined;
  const value = Number(text);
  if (!Number.isFinite(value)) return undefined;
  const bps = Math.round(value * 100);
  return Number.isSafeInteger(bps) ? bps : undefined;
}
