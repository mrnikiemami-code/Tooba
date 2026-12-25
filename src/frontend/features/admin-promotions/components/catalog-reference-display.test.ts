import assert from "node:assert/strict";
import { test } from "node:test";
import { catalogComponentName, catalogReferenceLabel, catalogReferenceNumber } from "./catalog-reference-display.ts";

const id = "10000000-0000-0000-0000-000000000001";
const missing = "Unavailable";
test("F09: resolved name is retained, missing and raw reference identity are not displayed", () => {
  assert.equal(catalogReferenceLabel("  Seller name  ", id, missing), "Seller name");
  for (const value of [undefined, null, "", " ", id, "ABCDEFAB-0000-0000-0000-000000000001"]) {
    assert.equal(catalogReferenceLabel(value, id, missing), missing);
  }
  assert.equal(catalogReferenceLabel("legacy-id", "LEGACY-ID", missing), missing);
});
test("F09: format owning numeric amount without rescaling or decimal truncation", () => {
  for (const culture of ["fa-IR", "en-US", "ru-RU"]) {
    for (const amount of [0, 1234.125, 0.000001, 1234.56789]) {
      assert.equal(catalogReferenceNumber(amount, culture, missing),
        new Intl.NumberFormat(culture, { maximumFractionDigits: 20 }).format(amount));
    }
    assert.equal(catalogReferenceNumber(null, culture, missing), missing);
    assert.equal(catalogReferenceNumber(Number.NaN, culture, missing), missing);
  }
});

test("F09: component name uses actual product and variant labels, never a technical ID", () => {
  assert.equal(catalogComponentName({ productTitle: "Product", variantLabel: "Blue" }, id, missing), "Product · Blue");
  assert.equal(catalogComponentName({ productTitle: id, variantLabel: "Blue" }, id, missing), missing);
  assert.equal(catalogComponentName({ productTitle: "Product", variantLabel: id }, id, missing), "Product");
  assert.equal(catalogComponentName(undefined, id, missing), missing);
});
