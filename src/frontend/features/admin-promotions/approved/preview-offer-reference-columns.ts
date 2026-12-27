import type { GridColumnDef } from "../../../design-system/data-grid/types";
import { promotionPreviewOwnerText } from "../../../lib/i18n/promotion-preview-owner-messages.ts";
import type { OwnerRef } from "./preview-owner-conditions.ts";

/** Offer identity stays opaque; the reference service supplies every display column independently. */
export function offerReferenceColumns(culture: string, priceHeader: string, dash: string): GridColumnDef<OwnerRef>[] {
  const fmt = new Intl.NumberFormat(culture);
  const base = { sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false };
  return [
    { ...base, id: "product", header: promotionPreviewOwnerText(culture, "product"), accessor: row => row.offer?.productTitle || dash, width: 235, minWidth: 150 },
    { ...base, id: "variant", header: promotionPreviewOwnerText(culture, "variant"), accessor: row => row.offer?.variantLabel || dash, width: 165, minWidth: 110 },
    { ...base, id: "seller", header: promotionPreviewOwnerText(culture, "seller"), accessor: row => row.offer?.sellerLabel || dash, width: 180, minWidth: 110 },
    { ...base, id: "price", header: priceHeader, accessor: row => row.price && row.price.amount !== null ? fmt.format(row.price.amount) : dash, width: 170, minWidth: 120 },
  ];
}
