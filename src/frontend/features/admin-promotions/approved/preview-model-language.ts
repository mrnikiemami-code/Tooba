import type { RegistryLocaleDefinition } from "../../../lib/i18n/registry-locale-model.ts";
import { parseRegistryLanguages } from "../../../lib/i18n/registry-locale-model.ts";

import type { PreviewLocalizedText } from "./preview-model-base.ts";

/* ————————————————————— زبان: رجیستری DB، نه فهرست موازی ————————————————————— */

/**
 * ردیف‌های fixture با همان شکل رجیستری زبان پایگاه‌داده (نه یک registry موازی).
 * `languageId` هویت DB است و از `language` (ISO مشتق‌شده از culture) جداست؛ جهت/تقویم از ردیف می‌آید.
 * پارس با همان تابع مشترک `parseRegistryLanguages` انجام می‌شود؛ هیچ fetch ای در پیش‌نمایش نیست.
 */
const PREVIEW_LANGUAGE_ROWS: readonly Record<string, unknown>[] = [
  {
    languageId: "lang-fa",
    code: "fa-IR",
    urlPrefix: "fa",
    culture: "fa-IR",
    direction: "rtl",
    calendarDisplay: "jalali",
    isDefault: true,
    isActive: true,
    nativeName: "فارسی",
  },
  {
    languageId: "lang-en",
    code: "en-US",
    urlPrefix: "en",
    culture: "en-US",
    direction: "ltr",
    calendarDisplay: "gregorian",
    isActive: true,
    nativeName: "English",
  },
];

export const PREVIEW_LANGUAGES: readonly RegistryLocaleDefinition[] = parseRegistryLanguages(PREVIEW_LANGUAGE_ROWS);

export function previewDefaultLanguage(): RegistryLocaleDefinition {
  return PREVIEW_LANGUAGES.find((row) => row.isDefault) ?? PREVIEW_LANGUAGES[0]!;
}

export function previewLanguageById(languageId: string): RegistryLocaleDefinition {
  return PREVIEW_LANGUAGES.find((row) => row.languageId === languageId) ?? previewDefaultLanguage();
}

/* ————————————————————— زبان رابط (برچسب پیش‌نمایش) ————————————————————— */

/**
 * زبان رابط فقط انتخاب برچسب است؛ رجیستری زبان همان ردیف‌های DB است که با
 * `parseRegistryLanguages` پارس شده‌اند. هیچ فهرست زبان موازی ساخته نمی‌شود.
 */
export const PREVIEW_INTERFACE_LOCALES = ["fa", "en"] as const;
/** BCP-47 culture from the active registry; short codes remain fixture/test-compatible. */
export type PreviewLocale = string;
export function previewCulture(locale: PreviewLocale): string {
  if (locale === "fa") return "fa-IR";
  if (locale === "en") return "en-US";
  return new Intl.Locale(locale).baseName;
}
export function previewLanguage(locale: PreviewLocale): string {
  return new Intl.Locale(previewCulture(locale)).language;
}

export function previewLocaleLanguageId(locale: PreviewLocale): string {
  return "lang-" + previewLanguage(locale);
}

/** جهت از ردیف رجیستری می‌آید، نه از کد زبان. */
export function previewDirection(locale: PreviewLocale): "rtl" | "ltr" {
  return previewLanguageById(previewLocaleLanguageId(locale)).direction === "ltr" ? "ltr" : "rtl";
}

/** متن localized با fallback صریح به زبان پیش‌فرض رجیستری؛ هرگز متن جعلی ساخته نمی‌شود. */
export function previewTextFor(text: PreviewLocalizedText, languageId: string): string {
  const direct = text[languageId];
  if (direct !== undefined && direct.trim().length > 0) return direct;
  const fallbackId = previewDefaultLanguage().languageId;
  const fallback = fallbackId ? text[fallbackId] : undefined;
  if (fallback !== undefined && fallback.trim().length > 0) return fallback;
  return "";
}

/** Live registry IDs are DB GUIDs; persisted contract names only admit a 32-char locale key. */
const contractLocaleKey = /^[A-Za-z0-9_-]{1,32}$/;
const contractKeyOf = (value: string | undefined) => (value && contractLocaleKey.test(value) ? value : undefined);
/** Campaign content editing key: registry ID when it is a valid locale key, else the registry code/culture. */
export const previewRegistryLanguageKey = (row: Pick<RegistryLocaleDefinition, "languageId" | "code" | "culture">) =>
  contractKeyOf(row.languageId) ?? contractKeyOf(row.code) ?? contractKeyOf(row.culture) ?? row.culture;
const legacyCampaignNameKey = (row: Pick<RegistryLocaleDefinition, "urlPrefix">) => row.urlPrefix === "fa" ? "lang-fa" : row.urlPrefix === "en" ? "lang-en" : undefined;
export function previewRegistryNameValue(names: PreviewLocalizedText, row: RegistryLocaleDefinition): string {
  const alias = legacyCampaignNameKey(row);
  return names[previewRegistryLanguageKey(row)] ?? (alias ? names[alias] : undefined) ?? "";
}
export function previewRegistryNamePatch(names: PreviewLocalizedText, row: RegistryLocaleDefinition, value: string): PreviewLocalizedText {
  const alias = legacyCampaignNameKey(row);
  return { ...names, ...(alias ? { [alias]: value } : {}), [previewRegistryLanguageKey(row)]: value };
}
/** Display fallback is separate from editing: never populate a different language's input from it. */
export function previewRegistryCampaignName(names: PreviewLocalizedText, selected: RegistryLocaleDefinition, languages: readonly RegistryLocaleDefinition[]): string {
  const active = languages.filter(row => row.active);
  const candidates = [selected, ...active.filter(row => row.isDefault), ...active];
  for (const row of candidates) {
    const name = previewRegistryNameValue(names, row);
    if (name.trim()) return name;
  }
  return active.length === 0 ? Object.values(names).find(name => name.trim()) ?? "" : "";
}
