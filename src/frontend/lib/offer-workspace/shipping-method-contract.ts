import type { OfferShippingMethodOption, OfferShippingMethodOptionsPage } from "./types.ts";
function record(value: unknown): Record<string, unknown> | null { return value && typeof value === "object" ? value as Record<string, unknown> : null; }
function prop(item: Record<string, unknown>, camel: string, pascal: string): unknown { return item[camel] ?? item[pascal]; }

export function mapShippingMethodsPage(value: unknown): OfferShippingMethodOptionsPage | null {
  const item = record(value);
  if (!item || Array.isArray(value)) return null;
  const responsibility = prop(item, "responsibility", "Responsibility") ?? null;
  const typeId = prop(item, "shippingTypeId", "ShippingTypeId") ?? null;
  const mode = prop(item, "mode", "Mode");
  const rawTypeLabel = prop(item, "shippingTypeLabel", "ShippingTypeLabel");
  const shippingTypeLabel = typeof rawTypeLabel === "string" ? rawTypeLabel : undefined;
  const rawMethods = prop(item, "methods", "Methods");
  const rawSelected = prop(item, "selectedMethodIds", "SelectedMethodIds");
  if ((responsibility !== null && responsibility !== "Seller" && responsibility !== "Platform")
      || (typeId !== null && typeof typeId !== "string")
      || (mode !== "Automatic" && mode !== "Specific")
      || !Array.isArray(rawMethods) || !Array.isArray(rawSelected)
      || !rawSelected.every((id): id is string => typeof id === "string" && id.length > 0)
      || new Set(rawSelected).size !== rawSelected.length) return null;
  function parseRows(values: unknown[]): OfferShippingMethodOption[] | null {
    const methods: OfferShippingMethodOption[] = [];
    for (const raw of values) {
    const row = record(raw);
    if (!row || Array.isArray(raw)) return null;
    const methodId = prop(row, "methodId", "MethodId");
    const serviceCode = prop(row, "serviceCode", "ServiceCode");
    const optionCode = prop(row, "optionCode", "OptionCode") ?? null;
    const label = prop(row, "label", "Label");
    if (typeof methodId !== "string" || !methodId || typeof serviceCode !== "string" || !serviceCode
        || typeof label !== "string" || !label || (optionCode !== null && typeof optionCode !== "string")) return null;
    methods.push({ methodId, serviceCode, optionCode, label });
  }
    return new Set(methods.map(row => row.methodId)).size === methods.length ? methods : null;
  }
  const methods = parseRows(rawMethods);
  const rawIncluded = prop(item, "selectedMethods", "SelectedMethods");
  const selectedMethods = rawIncluded == null ? undefined : Array.isArray(rawIncluded) ? parseRows(rawIncluded) : null;
  const page = prop(item, "page", "Page"), pageSize = prop(item, "pageSize", "PageSize"), totalCount = prop(item, "totalCount", "TotalCount");
  if (!methods || selectedMethods === null) return null;
  if (page === undefined && pageSize === undefined && totalCount === undefined)
    return { responsibility, shippingTypeId: typeId, mode, selectedMethodIds: rawSelected, methods, selectedMethods, shippingTypeLabel };
  if (typeof page !== "number" || !Number.isSafeInteger(page) || page < 1
      || typeof pageSize !== "number" || !Number.isSafeInteger(pageSize) || pageSize < 1 || pageSize > 100
      || typeof totalCount !== "number" || !Number.isSafeInteger(totalCount) || totalCount < 0
      || methods.length > pageSize || methods.length > totalCount || !selectedMethods) return null;
  return { responsibility, shippingTypeId: typeId, mode, selectedMethodIds: rawSelected, methods, selectedMethods, shippingTypeLabel, page, pageSize, totalCount };
}

