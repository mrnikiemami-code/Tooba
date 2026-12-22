import { resolvePromotionResources } from "./promotion-resource-resolver.ts";
/**
 * TOOBA-S11-A FINAL UI PREVIEW — central resources for the economic preview labels
 * (benefits, targets, pricing bases, gifts, funding, limits, composition).
 * Resolved from the active Language Registry culture with en fallback; every registered
 * language can use the preview without component changes. No feature-local dictionary.
 */

import { fa } from "./promotion-preview-messages-fa.ts";
import { en } from "./promotion-preview-messages-en.ts";
import { ru } from "./promotion-preview-messages-ru.ts";
import type { PromotionPreviewMessages } from "./promotion-preview-messages-contract.ts";
export type { PromotionPreviewMessages } from "./promotion-preview-messages-contract.ts";

const resources: Readonly<Record<string, PromotionPreviewMessages>> = { fa, en, ru };

export function promotionPreviewMessagesFor(culture: string): PromotionPreviewMessages {
  return resolvePromotionResources(culture, "preview", resources, en);
}

export function promotionPreviewText(template: string, values: Record<string, string | number>): string {
  return Object.entries(values).reduce((text, [key, value]) => text.replaceAll(`{${key}}`, String(value)), template);
}
