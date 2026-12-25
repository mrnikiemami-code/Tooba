/** Exact decimal price terms on the condition wire. Never convert to JavaScript Number. */
export const SALE_PRICE_OPERATORS = ["eq", "ne", "gt", "gte", "lt", "lte", "between"] as const;
export type SalePriceOperator = typeof SALE_PRICE_OPERATORS[number];
export type CampaignSalePriceTerm = {
  operator: SalePriceOperator;
  threshold: string;
  upperThreshold: string | null;
  currency: string;
};

export function normalizeSalePriceAmount(value: unknown): string | null {
  if (typeof value !== "string" || !/^\d{1,15}(?:\.\d{1,4})?$/.test(value)) return null;
  const [rawWhole = "", rawFraction = ""] = value.split(".");
  const whole = rawWhole.replace(/^0+(?=\d)/, "");
  const fraction = rawFraction.replace(/0+$/, "");
  return fraction ? whole + "." + fraction : whole;
}

function orderKey(value: string): string {
  const [whole = "", fraction = ""] = value.split(".");
  return whole.padStart(15, "0") + fraction.padEnd(4, "0");
}

export function parseCampaignSalePrice(raw: unknown): CampaignSalePriceTerm | null {
  if (!raw || typeof raw !== "object" || Array.isArray(raw)) return null;
  const r = raw as Record<string, unknown>;
  if (typeof r.operator !== "string" || !(SALE_PRICE_OPERATORS as readonly string[]).includes(r.operator)
    || typeof r.currency !== "string" || !/^[A-Z]{3}$/.test(r.currency)) return null;
  const threshold = normalizeSalePriceAmount(r.threshold);
  const upperThreshold = r.upperThreshold == null ? null : normalizeSalePriceAmount(r.upperThreshold);
  if (threshold === null || (r.upperThreshold != null && upperThreshold === null)) return null;
  if (r.operator === "between" ? upperThreshold === null || orderKey(upperThreshold) < orderKey(threshold)
    : r.upperThreshold != null) return null;
  return { operator: r.operator as SalePriceOperator, threshold, upperThreshold, currency: r.currency };
}
