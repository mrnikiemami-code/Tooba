"use client";

import { useMemo } from "react";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context";
import { renderingFallback } from "../../../../lib/i18n/registry-locale-model.ts";
import { promotionCustomerMessagesFor } from "../../../../lib/i18n/promotion-customer-messages.ts";
import type { PreviewLocale } from "./preview-model.ts";

/** The preview may render without a provider in mount tests; no active registry entry is fabricated. */
export function useCustomerTargetPresentation(locale: PreviewLocale) {
  const registry = useRegistryLocale();
  const metadata = useMemo(() => registry.panel ? registry.locale : renderingFallback(locale), [registry.panel, registry.locale, locale]);
  return useMemo(() => ({
    metadata,
    culture: metadata.culture,
    direction: metadata.direction,
    calendar: metadata.calendar,
    resourceLocale: metadata.language === "fa" ? "fa" as const : "en" as const,
    copy: promotionCustomerMessagesFor(metadata.culture),
  }), [metadata]);
}
