import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import test from "node:test";
import { fileURLToPath } from "node:url";
import {
  configureApprovedCatalog,
  isOperationalCatalog,
  PREVIEW_CAMPAIGNS,
  previewCart,
  previewFieldOptions,
  previewPatternDependency,
  previewTemplateSeed,
  createGiftDesignSampleAdapter,
  operationalGiftSelectionAdapter,
} from "../approved/catalog.ts";

const feRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../../..");

test("operational configuration never inherits preview samples", () => {
  // Simulate a preview route configuring this shared module with design samples first.
  configureApprovedCatalog({
    operational: false,
    organizations: [{ id: "org-sample", labels: { "lang-en": "Sample org" } }],
    campaigns: [{ id: "campaign-sample", labels: {} } as never],
    templateConfigs: { sample: { id: "sample", labels: {} } as never },
    patternDependency: () => ({ code: "dep.sample", labels: {} }),
    templateSeed: () => ({ id: "seeded" } as never),
    carts: [{ id: "cart-sample" } as never],
    cart: (cartId) => ({ id: cartId } as never),
    fieldOptions: { sellerPartyId: [{ id: "seller-sample", labels: {} }] },
    giftDesignSampleAdapter: () => ({ rows: [] }) as never,
  });
  assert.equal(isOperationalCatalog(), false);
  assert.equal(previewTemplateSeed("sample", "x")?.id, "seeded");
  assert.ok(previewPatternDependency("sample"));

  // The operational workspace then configures the very same module. Preview-only slots must be
  // cleared so a design sample can never leak into the server-authoritative runtime.
  configureApprovedCatalog({
    operational: true,
    sellers: [{ id: "seller-real", labels: { "lang-en": "Real seller" } }],
    fieldOptions: { sellerPartyId: [{ id: "seller-real", labels: { "lang-en": "Real seller" } }] },
    offerRows: () => [],
  });
  assert.equal(isOperationalCatalog(), true);
  assert.equal(previewTemplateSeed("sample", "x"), null, "template seed must not survive an operational run");
  assert.equal(previewPatternDependency("sample"), null, "pattern dependency must not survive an operational run");
  assert.equal(previewCart("cart-sample").id, "", "cart sample must not survive an operational run");
  assert.deepEqual(PREVIEW_CAMPAIGNS, [], "sample campaigns must not become the operational default resolution");
  assert.deepEqual(previewFieldOptions("sellerPartyId").map((entry) => entry.id), ["seller-real"]);
  assert.equal(operationalGiftSelectionAdapter(), null, "no sample gift adapter in the operational runtime");
  assert.throws(() => createGiftDesignSampleAdapter("fa-IR"), /gift-sample-unavailable/);
});

test("preview route composes the single approved screen, not a route-local duplicate", () => {
  const page = fs.readFileSync(
    path.join(feRoot, "app/admin/promotions/design-preview/page.tsx"), "utf8");
  assert.match(page, /features\/admin-promotions/);
  assert.match(page, /PromotionDesignPreviewScreen/);
  assert.doesNotMatch(page, /from ["']\.\/design-preview-screen\.tsx["']/,
    "preview route must not import a route-local screen copy");
  assert.match(page, /import ["']\.\/preview-fixtures\.ts["']/,
    "preview fixtures stay local to the preview route");

  assert.equal(
    fs.existsSync(path.join(feRoot, "app/admin/promotions/design-preview/design-preview-screen.tsx")),
    false, "the duplicate route-local screen must not exist");
});

test("superseded operational catalog runs do not mutate the provider", () => {
  const source = fs.readFileSync(
    path.join(feRoot, "features/admin-promotions/operational/operational-catalog.ts"), "utf8");
  // The cancellation guard must run right before the provider is mutated, not only around the rerender.
  const cancel = source.indexOf("if (runtime.isCancelled?.()) return;");
  const mutate = source.indexOf("configureApprovedCatalog({\n    operational: true");
  assert.ok(cancel > 0 && mutate > 0 && cancel < mutate,
    "isCancelled guard must precede the provider mutation");
});
