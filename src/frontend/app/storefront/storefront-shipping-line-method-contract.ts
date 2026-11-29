import { StorefrontCartApiError } from "./storefront-cart-api.ts";
import type { StorefrontShippingMethod, StorefrontShippingProjection } from "./storefront-shipping-api.ts";
const asRecord = (value: unknown): Record<string, unknown> | null => value && typeof value === "object" && !Array.isArray(value) ? value as Record<string, unknown> : null;
const prop = (row: Record<string, unknown>, camel: string, pascal: string) => row[camel] ?? row[pascal];
const asString = (value: unknown) => typeof value === "string" ? value : "";

export function parseGroupLineMethods(value: unknown, mapMethod: (value: unknown) => StorefrontShippingMethod | null): NonNullable<StorefrontShippingProjection["groupLineMethods"]> {
  if (!Array.isArray(value)) throw new StorefrontCartApiError(500, "storefront.shipping.invalid_line_methods");
  const seen = new Set<string>();
  return value.map(raw => {
    const row = asRecord(raw);
    const cartLineId = row ? asString(prop(row, "cartLineId", "CartLineId")) : "";
    const rawMethods = row ? prop(row, "methods", "Methods") : null;
    if (!cartLineId || seen.has(cartLineId) || !Array.isArray(rawMethods)) throw new StorefrontCartApiError(500, "storefront.shipping.invalid_line_methods");
    seen.add(cartLineId);
    const methods = rawMethods.map(mapMethod);
    if (methods.some(method => method === null) || new Set(methods.map(method => method?.methodCode)).size !== methods.length)
      throw new StorefrontCartApiError(500, "storefront.shipping.invalid_line_methods");
    return { cartLineId, methods: methods.filter((method): method is StorefrontShippingMethod => method !== null) };
  });
}

