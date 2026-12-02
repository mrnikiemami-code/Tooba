import type { SupportedLocaleDefinition } from "../../../lib/i18n/supported-locales.ts";

/** Only project the shared registry; never synthesize a language or a translation identity. */
export type PaymentMethodLanguage = SupportedLocaleDefinition & { languageId: string };

export function activePaymentMethodLanguages(rows: readonly SupportedLocaleDefinition[]): PaymentMethodLanguage[] {
  return rows.filter((row): row is PaymentMethodLanguage =>
    row.active && typeof row.languageId === "string" && row.languageId.trim().length > 0
  ).sort((a, b) => a.sortOrder - b.sortOrder);
}
