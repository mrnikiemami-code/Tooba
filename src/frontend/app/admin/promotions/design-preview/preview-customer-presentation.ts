"use client";

import { legacyResourceLocaleForCulture } from "../../../../lib/i18n/locale.ts";
import { useMemo } from "react";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context";
import { renderingFallback, type RegistryLocaleDefinition } from "../../../../lib/i18n/registry-locale-model.ts";
import { promotionCustomerMessagesFor } from "../../../../lib/i18n/promotion-customer-messages.ts";
import type { PreviewLocale } from "./preview-model.ts";

/** The preview may render without a provider in mount tests; no active registry entry is fabricated. */
export function useCustomerTargetPresentation(locale: PreviewLocale) {
  const registry = useRegistryLocale();
  const metadata = useMemo(() => registry.panel ? registry.locale : renderingFallback(legacyResourceLocaleForCulture(locale)), [registry.panel, registry.locale, locale]);
  return useMemo(() => ({
    metadata,
    culture: metadata.culture,
    direction: metadata.direction,
    calendar: metadata.calendar,
    resourceLocale: metadata.language === "fa" ? "fa" as const : "en" as const,
    copy: promotionCustomerMessagesFor(metadata.culture),
  }), [metadata]);
}

/** Only preview sample labels use these fixture keys; the registry remains the language authority. */
export function customerFixtureLabel(entry: { id: string; labels: Readonly<Record<string, string>> }, metadata: RegistryLocaleDefinition) {
  return entry.labels[metadata.languageId ?? ""] ?? entry.labels["lang-" + metadata.language] ?? entry.labels["lang-en"] ?? entry.id;
}
