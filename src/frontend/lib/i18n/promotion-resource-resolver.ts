import { promotionLanguagePacks } from "./promotion-language-packs.ts";

function own<T>(record: Readonly<Record<string, T>> | undefined, key: string): T | undefined {
  return record && Object.prototype.hasOwnProperty.call(record, key) ? record[key] : undefined;
}

function cultureKeys(culture: string): readonly string[] {
  try {
    const locale = new Intl.Locale(culture);
    return [...new Set([locale.baseName, locale.language])];
  } catch {
    return [];
  }
}

const placeholders = (text: string) => [...text.matchAll(/\{[^{}]+\}/g)].map(match => match[0]).sort().join("|");

function translation(namespace: string, key: string, keys: readonly string[], original: string): string | undefined {
  for (const culture of keys) {
    const text = own(own(own(promotionLanguagePacks, culture), namespace), key);
    if (typeof text === "string" && text.trim() && placeholders(text) === placeholders(original))
      return text;
  }
  return undefined;
}

// Static translation data is shared across renders; preserve resource object identity for
// React memo/effect dependencies just like the shipped dictionaries.
const resolvedTranslations = new WeakMap<object, Map<string, object>>();

/** Resources are presentation only; this never selects or creates a registered language. */
export function resolvePromotionResources<T extends object>(
  culture: string, namespace: string, shipped: Readonly<Record<string, T>>, fallback: T,
): T {
  const keys = cultureKeys(culture);
  const selected = keys.map(key => own(shipped, key)).find(value => value !== undefined) ?? fallback;
  if (!keys.some(key => own(own(promotionLanguagePacks, key), namespace))) return selected;
  const replacements: [string, string][] = [];
  for (const [key, value] of Object.entries(selected)) {
    if (typeof value !== "string") continue;
    const replacement = translation(namespace, key, keys, value);
    if (replacement !== undefined && replacement !== value) replacements.push([key, replacement]);
  }
  if (!replacements.length) return selected;
  const signature = JSON.stringify([namespace, replacements]);
  let cache = resolvedTranslations.get(selected);
  if (!cache) {
    cache = new Map<string, object>();
    resolvedTranslations.set(selected, cache);
  }
  const cached = cache.get(signature);
  if (cached) return cached as T;
  const result = { ...selected };
  for (const [key, value] of replacements)
    Object.defineProperty(result, key, { value, enumerable: true, configurable: true, writable: true });
  cache.set(signature, result);
  return result;
}

/** For historical single-key catalogs, preserve the same lookup and placeholder policy. */
export function resolvePromotionText(
  culture: string, namespace: string, key: string, shipped: Readonly<Record<string, string>>, fallback: string,
): string {
  const keys = cultureKeys(culture);
  const selected = keys.map(code => own(shipped, code)).find(value => value !== undefined) ?? fallback;
  return translation(namespace, key, keys, selected) ?? selected;
}

/** The directory supplies stable currency codes and its two historical display names.
 * Other configured cultures use ICU names; currencies themselves are never inferred from culture. */
export function promotionCurrencyReferenceLabel(culture: string, row: { code: string; nativeName: string; englishName: string }): string {
  const keys = cultureKeys(culture);
  const shipped: Readonly<Record<string, string>> = { fa: row.nativeName, en: row.englishName };
  const existing = keys.map(key => own(shipped, key)).find(value => value !== undefined && value.trim());
  if (existing) return existing;
  try {
    return new Intl.DisplayNames(culture, { type: "currency", fallback: "none" }).of(row.code) ?? row.englishName ?? row.code;
  } catch {
    return row.englishName || row.code;
  }
}

/** Stable weekday wire values, localized labels and locale-appropriate start of week. */
export function promotionWeekdayReferences(culture: string): ReadonlyArray<{ id: string; label: string }> {
  const locale = new Intl.Locale(culture);
  const days = ["mon", "tue", "wed", "thu", "fri", "sat", "sun"];
  // Preserve the already accepted order of the two historical preview catalogs.
  const historicStart: Readonly<Record<string, number>> = { fa: 6, en: 1 };
  const week = locale as Intl.Locale & { getWeekInfo?: () => { firstDay: number }; weekInfo?: { firstDay: number } };
  const firstDay = own(historicStart, locale.language) ?? week.getWeekInfo?.().firstDay ?? week.weekInfo?.firstDay ?? 1;
  const offset = firstDay - 1;
  const formatter = new Intl.DateTimeFormat(locale.baseName, { weekday: "long", timeZone: "UTC" });
  return Array.from({ length: 7 }, (_, index) => {
    const day = (index + offset) % 7;
    return { id: days[day]!, label: formatter.format(Date.UTC(2024, 0, 1 + day)) };
  });
}
