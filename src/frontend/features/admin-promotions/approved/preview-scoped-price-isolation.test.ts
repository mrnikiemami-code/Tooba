import assert from "node:assert/strict";
import { test } from "node:test";
import { previewEmptyItemScope, type PreviewItemScope } from "./preview-model-item-scope.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import { PREVIEW_SET_PRICE_BUNDLES } from "./preview-model-set-price.ts";
import { scopedBundleRows, scopedBundleMatrixMatches, scopedBundlesSupported, scopedPriceAvailable, scopedPriceMinor, scopedPriceInputMajor, scopedPriceMajorToken, scopedPriceDraftMatches, type ScopedPriceRow } from "./preview-scoped-price-model.ts";
import { previewCurrencyReadiness } from "./preview-operational-guards.ts";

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

test("F06: exact currency scale conversion never interprets major units as minor or rounds", () => {
  assert.equal(scopedPriceMinor("12.34", 2), 1234);
  assert.equal(scopedPriceMinor("120000", 0), 120000);
  assert.equal(scopedPriceMinor("1.2300", 2), 123);
  assert.equal(scopedPriceMinor("1.234", 2), null);
  assert.equal(scopedPriceMinor("12", undefined), null);
  assert.equal(scopedPriceMinor("90071992547409.92", 2), null);
  assert.equal(scopedPriceMajorToken(1234, 2), "12.34");
  assert.equal(scopedPriceInputMajor(1234, 2), 12.34);
  assert.equal(scopedPriceInputMajor(9007199254740991, 2), null);
});

test("F06: restored matrix uses fresh display facts without rewriting authored prices", () => {
  const reward = {
    kind: "line-target-price", id: "benefit", priceMinor: 0, target: { kind: "offer", ids: ["one"] },
    design: { scopedPriceMode: "items", scopedPriceBinding: "a".repeat(64),
      offerPrices: [{ offerId: "one", targetId: "row", priceMinor: 1234, currency: "USD" }] },
  } as unknown as PreviewReward;
  const row: ScopedPriceRow = { kind: "offer", id: "one", label: "Product", detail: "", currentMinor: 2300, currency: "USD", sellerId: "seller" };
  assert.equal(scopedPriceDraftMatches(reward, [row], "fresh"), true);
  assert.equal(scopedPriceDraftMatches(reward, [{ ...row, currentMinor: 1200 }], "fresh"), false);
  assert.equal(scopedPriceDraftMatches(reward, [{ ...row, id: "other" }], "fresh"), false);
});

test("F06 C: exact real bundle revisions require proof, never sample prices, and preserve row identity", () => {
  const bundleId = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";
  const scope: PreviewItemScope = { ...previewEmptyItemScope(), mode: "direct",
    bundleRevisions: [{ bundleId, bundleRevision: 1 }, { bundleId, bundleRevision: 2 }] };
  assert.equal(scopedBundlesSupported(scope, false), true);
  assert.equal(scopedBundlesSupported(scope, true), false);
  assert.deepEqual(scopedBundleRows(scope, "USD", null, false), []);
  assert.equal(scopedPriceAvailable(scope, undefined, false), false);
  const rows: ScopedPriceRow[] = [1, 2].map(version => ({
    kind: "bundle", id: bundleId, version, label: "Bundle", detail: "", currentMinor: 1000,
    currency: "USD", sellerId: "seller",
  }));
  const reward = { kind: "line-target-price", id: "benefit", priceMinor: 0, target: { kind: "offer", ids: [] },
    design: { scopedPriceMode: "items", scopedPriceBinding: "a".repeat(64), offerPrices: [],
      bundlePrices: [{ bundleId, version: 1, priceMinor: 200, currency: "USD" }, { bundleId, version: 2, priceMinor: 300, currency: "USD" }] } } as unknown as PreviewReward;
  assert.equal(scopedPriceDraftMatches(reward, rows, "new"), true);
  assert.equal(scopedPriceDraftMatches(reward, [rows[0]!, { ...rows[1]!, version: 3 }], "new"), false);
});


test("R04: currency readiness accepts valid zero precision and fails closed on missing or unresolved reference", () => {
  const currencies = [
    { code: "IRR", englishName: "Iranian Rial", nativeName: "ریال", decimalPlaces: 0 },
    { code: "USD", englishName: "US Dollar", nativeName: "US Dollar", decimalPlaces: 2 },
    { code: "BAD", englishName: "Bad", nativeName: "Bad" },
  ] as never;
  assert.deepEqual(previewCurrencyReadiness("IRR", currencies, "ready"), {
    ready: true, currency: "IRR", reference: currencies[0], decimals: 0, reason: null,
  });
  assert.equal(previewCurrencyReadiness("irr", currencies, "ready").ready, false);
  assert.equal(previewCurrencyReadiness("irr", currencies, "ready").reason, "selectAValidCurrency");
  const loading = previewCurrencyReadiness("IRR", currencies, "loading");
  assert.equal(loading.ready, false);
  assert.equal(loading.reason, "currencyReferenceLoading");
  const unavailable = previewCurrencyReadiness("IRR", currencies, "unavailable");
  assert.equal(unavailable.ready, false);
  assert.equal(unavailable.reason, "currencyReferenceUnavailable");
  assert.equal(previewCurrencyReadiness("", currencies, "ready").reason, "selectAValidCurrency");
  assert.equal(previewCurrencyReadiness("EUR", currencies, "ready").reason, "selectAValidCurrency");
  assert.equal(previewCurrencyReadiness("BAD", currencies, "ready").reason, "currencyPrecisionUnavailable");
  assert.equal(previewCurrencyReadiness("BAD", [{ ...currencies[2], decimalPlaces: Number.NaN }], "ready").reason, "currencyPrecisionUnavailable");
});

test("R04-02: final operational save accepts only a matching exact Items matrix", () => {
  const bundleId = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";
  const scope: PreviewItemScope = { ...previewEmptyItemScope(), mode: "direct",
    bundleRevisions: [2, 1].map(bundleRevision => ({ bundleId, bundleRevision })) };
  const matrix = (versions: number[]) => ({ kind: "line-target-price", design: { scopedPriceMode: "items",
    bundlePrices: versions.map(version => ({ bundleId, version, priceMinor: 400, currency: "USD" })) } }) as unknown as PreviewReward;
  assert.equal(scopedBundleMatrixMatches(scope, matrix([1, 2])), true);
  assert.equal(scopedBundleMatrixMatches(scope, matrix([2, 1])), true);
  assert.equal(scopedBundleMatrixMatches(scope, matrix([1, 3])), false);
  assert.equal(scopedBundleMatrixMatches(scope, matrix([1, 1])), false);
  assert.equal(scopedBundleMatrixMatches(scope, matrix([1])), false);
  assert.equal(scopedBundleMatrixMatches(scope, matrix([])), false);
});
