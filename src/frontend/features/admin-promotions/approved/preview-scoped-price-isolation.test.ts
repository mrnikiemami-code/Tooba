import assert from "node:assert/strict";
import { test } from "node:test";
import { previewEmptyItemScope, type PreviewItemScope } from "./preview-model-item-scope.ts";
import { PREVIEW_SET_PRICE_BUNDLES } from "./preview-model-set-price.ts";
import { scopedBundleRows, scopedBundlesSupported, scopedPriceAvailable } from "./preview-scoped-price-model.ts";

const sample = PREVIEW_SET_PRICE_BUNDLES[0]!;
const bundleScope: PreviewItemScope = { ...previewEmptyItemScope(), mode: "direct", bundleIds: [sample.id] };

test("F08: operational bundle-only scope is rejected before fixture pricing; explicit preview still works", () => {
  assert.equal(scopedBundlesSupported(bundleScope, false), false);
  assert.equal(scopedPriceAvailable(bundleScope, undefined, false), false);
  assert.throws(() => scopedBundleRows(bundleScope, sample.currency, sample.sellerPartyId, false), /operational-bundle-unavailable/);
  assert.equal(scopedPriceAvailable(bundleScope, undefined, true), true);
  const rows = scopedBundleRows(bundleScope, sample.currency, sample.sellerPartyId, true);
  assert.equal(rows.length, 1);
  assert.equal(rows[0]?.id, sample.id);
  assert.equal(rows[0]?.version, sample.version);
});

test("F08: mixed selections reject rather than dropping bundle identities", () => {
  const scope: PreviewItemScope = { ...bundleScope, direct: { ...bundleScope.direct, offerSet: { selectionSetId: "real-set", setRevision: 3, memberCount: 2 } } };
  assert.equal(scopedBundlesSupported(scope, false), false);
  assert.throws(() => scopedBundleRows(scope, sample.currency, null, false), /operational-bundle-unavailable/);
  assert.deepEqual(scope.bundleIds, [sample.id]);
  assert.equal(scope.direct.offerSet?.memberCount, 2);
});

test("F08: an ordinary operational selection requests no bundle fixtures", () => {
  const scope: PreviewItemScope = { ...previewEmptyItemScope(), mode: "direct", direct: { ...bundleScope.direct, offerSet: { selectionSetId: "real-set", setRevision: 1, memberCount: 1 } } };
  assert.equal(scopedBundlesSupported(scope, false), true);
  assert.deepEqual(scopedBundleRows(scope, sample.currency, null, false), []);
});
