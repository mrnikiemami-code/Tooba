/** Compatibility exports for existing grid consumers; resources are owned by central i18n. */
import { buildAgGridLocaleText } from "../../lib/i18n/grid-messages.ts";
export { buildAgGridLocaleText, resolveGridLocale, faGridLocale, enGridLocale, gridResourcesFor } from "../../lib/i18n/grid-messages.ts";
export type { LocaleKey } from "../../lib/i18n/grid-messages.ts";

export function faAgFilterOperatorLabels(): Record<string, string> {
  return buildAgGridLocaleText("fa");
}
