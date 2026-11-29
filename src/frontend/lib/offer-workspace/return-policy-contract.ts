import type { OfferReturnPolicyReference } from "./types.ts";

export function parseOfferReturnPolicy(value: unknown): OfferReturnPolicyReference | null {
  if (!value || typeof value !== "object" || Array.isArray(value)) return null;
  const row = value as Record<string, unknown>;
  const read = (key: string) => row[key] ?? row[key[0]!.toUpperCase() + key.slice(1)];
  const days = read("defaultReturnWindowDays"), min = read("minReturnWindowDays"), max = read("maxReturnWindowDays");
  const override = read("sellerCanOverrideReturnPolicy"), nonReturnable = read("allowNonReturnableOffers");
  if (typeof days !== "number" || !Number.isSafeInteger(days) || days < 0
      || typeof min !== "number" || !Number.isSafeInteger(min) || min < 0
      || typeof max !== "number" || !Number.isSafeInteger(max) || max < min
      || typeof override !== "boolean" || typeof nonReturnable !== "boolean") return null;
  return { defaultReturnWindowDays: days, minReturnWindowDays: min, maxReturnWindowDays: max,
    sellerCanOverrideReturnPolicy: override, allowNonReturnableOffers: nonReturnable };
}

export function allowsOfferReturnChoice(policy: OfferReturnPolicyReference | null, choice: string, days: number | null): boolean {
  if (choice === "Default") return true;
  if (!policy?.sellerCanOverrideReturnPolicy) return false;
  if (choice === "NonReturnable") return policy.allowNonReturnableOffers;
  return choice === "Custom" && days !== null && Number.isSafeInteger(days)
    && days >= Math.max(1, policy.minReturnWindowDays) && days <= policy.maxReturnWindowDays;
}
