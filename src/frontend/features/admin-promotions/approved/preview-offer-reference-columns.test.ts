import assert from "node:assert/strict";
import { test } from "node:test";
import { offerReferenceColumns } from "./preview-offer-reference-columns.ts";
import type { OwnerRef } from "./preview-owner-conditions.ts";

test("offer reference columns show product, variant and seller independently, never composite identity", () => {
  const row: OwnerRef = { id: "test-id", label: "product · variant · seller · internal-code", source: "reference",
    offer: { productTitle: "product", variantLabel: "variant", sellerLabel: "seller", sellerSku: "internal-code" } };
  const columns = offerReferenceColumns("en-US", "Price", "—");
  assert.deepEqual(columns.map(col => col.accessor(row)), ["product", "variant", "seller", "—"]);
  assert.deepEqual(columns.map(col => col.accessor({ ...row, offer: undefined })), ["—", "—", "—", "—"]);
});
