import assert from "node:assert/strict";
import { test } from "node:test";
import { previewGiftQuantityIssues } from "./preview-gift-candidates.ts";
test("F04-07 quantity precision and step are authoritative, bundle units remain whole", () => {
  assert.deepEqual(previewGiftQuantityIssues({ kind: "offer", quantity: 0.25, quantityPrecision: 2, quantityStep: 0.25 }), []);
  assert.notEqual(previewGiftQuantityIssues({ kind: "offer", quantity: 0.1, quantityPrecision: 2, quantityStep: 0.25 }).length, 0);
  assert.notEqual(previewGiftQuantityIssues({ kind: "offer", quantity: 1, quantityMetadataPending: true }).length, 0);
  assert.notEqual(previewGiftQuantityIssues({ kind: "bundle", quantity: 0.25, quantityPrecision: 2 }).length, 0);
});
