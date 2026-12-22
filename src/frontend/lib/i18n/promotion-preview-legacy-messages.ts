import { resolvePromotionResources } from "./promotion-resource-resolver.ts";
/** Legacy presentation resources use the active registry culture, not a separate locale registry. */
import { previewMessagesFa } from "./promotion-preview-legacy-fa.ts";
import { previewMessagesEn } from "./promotion-preview-legacy-en.ts";
import { previewMessagesRu } from "./promotion-preview-legacy-ru.ts";
export type PreviewLegacyMessages = { [K in keyof typeof previewMessagesFa]: string };
export { previewMessagesFa, previewMessagesEn, previewMessagesRu };
const byLanguage: Readonly<Record<string, PreviewLegacyMessages>> = { fa: previewMessagesFa, en: previewMessagesEn, ru: previewMessagesRu };
export function promotionPreviewLegacyMessagesFor(culture: string): PreviewLegacyMessages {
  return resolvePromotionResources(culture, "legacy", byLanguage, previewMessagesEn);
}
