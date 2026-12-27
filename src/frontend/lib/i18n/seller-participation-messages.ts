import { resolvePromotionResources } from "./promotion-resource-resolver.ts";
import type { RegistryLocaleDefinition } from "./registry-locale-model.ts";

import type { SellerParticipationMessages } from "./seller-participation-messages-contract.ts";
import { sellerParticipationResources, sellerParticipationFallback } from "./seller-participation-resources.ts";

export type { SellerParticipationMessages } from "./seller-participation-messages-contract.ts";

/** The registry's culture selects copy; unsupported resource languages use the standard fallback. */
export function sellerParticipationMessagesFor(culture: string): SellerParticipationMessages {
  return resolvePromotionResources(culture, "participation", sellerParticipationResources, sellerParticipationFallback);
}

export function sellerParticipationStatusLabel(status: string, culture: string): string {
  const m = sellerParticipationMessagesFor(culture);
  switch (status) {
    case "pending": return m.statusPending;
    case "accepted": return m.filterAccepted;
    case "declined": return m.filterDeclined;
    case "expired": return m.filterExpired;
    case "superseded": return m.filterSuperseded;
    case "excluded": return m.statusExcluded;
    default: return "—";
  }
}

export function sellerParticipationRoleLabel(role: string, culture: string): string {
  const m = sellerParticipationMessagesFor(culture);
  switch (role) {
    case "selling": return m.roleSelling;
    case "gift-supplier": return m.roleGiftSupplier;
    default: return "—";
  }
}

/** Absolute deadlines display the registry calendar AND local time/offset, not only a calendar day. */
export function formatSellerParticipationDate(
  value: string | null | undefined,
  locale: Pick<RegistryLocaleDefinition, "culture" | "calendar">,
  includeTime = false,
): string {
  if (!value) return "—";
  const date = new Date(value);
  if (!Number.isFinite(date.getTime())) return "—";
  return new Intl.DateTimeFormat(locale.culture, {
    calendar: locale.calendar === "jalali" ? "persian" : "gregory",
    year: "numeric", month: "2-digit", day: "2-digit",
    ...(includeTime ? { hour: "2-digit", minute: "2-digit", timeZoneName: "short" } as const : {}),
  }).format(date);
}

/** Exact minor-unit display using the frozen scale; never infer scale from browser currency tables. */
export function formatSellerParticipationMinor(value: number | null | undefined, currency: string,
  culture: string, scale: number | null = null): string {
  if (value == null) return "—";
  const m = sellerParticipationMessagesFor(culture);
  if (!Number.isSafeInteger(value) || value < 0) return m.termsConditionMissing;
  if (scale === null || !Number.isSafeInteger(scale) || scale < 0 || scale > 4)
    return `${value.toLocaleString(culture)} ${currency} (${m.termsMinorUnits})`;
  if (scale === 0) return `${value.toLocaleString(culture)} ${currency}`;
  const digits = String(value).padStart(scale + 1, "0");
  const whole = Number(digits.slice(0, -scale));
  const digitFormat = new Intl.NumberFormat(culture, { useGrouping: false, maximumFractionDigits: 0 });
  const decimal = new Intl.NumberFormat(culture, { minimumFractionDigits: 1 })
    .formatToParts(1.1).find(part => part.type === "decimal")?.value ?? ".";
  const fraction = [...digits.slice(-scale)].map(digit => digitFormat.format(Number(digit))).join("");
  return `${whole.toLocaleString(culture)}${decimal}${fraction} ${currency}`;
}
