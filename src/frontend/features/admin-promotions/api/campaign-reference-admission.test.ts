import assert from "node:assert/strict";
import { test } from "node:test";
import {
  admittedOfferSelection, componentReferenceKey, enrichBundleComponentNames, exactBundleReferenceConstraint, readExactOfferReferences, referenceOfferEligible,
} from "./campaign-reference-admission.ts";
import type { PromotionReferenceRequest, PromotionReferenceRow } from "./condition-reference-api.ts";

const makeId = (n: number) => "10000000-0000-0000-0000-" + String(n).padStart(12, "0");
const member = makeId(1), other = makeId(2), seller = makeId(30), foreign = makeId(31), bundleId = makeId(40);
const raw = (id: string, sellerId = seller, currency = "IRR", status = "active") => ({
  offerId: id, productTitle: "Product", variantLabel: "Standard", sellerDisplayName: "Supplier",
  sellerPartyId: sellerId, currency, amount: 1250, giftCapable: true, saleCapable: false, status,
});
const row = (id: string, sellerId = seller, currency = "IRR"): PromotionReferenceRow => ({
  id, label: "Product", source: "reference", price: { amount: 1250, currency, sellerId },
  offer: { status: "active", giftCapable: true },
});
const json = (items: unknown[], totalCount = items.length) => new Response(JSON.stringify({ items, totalCount }));
const restriction = { purpose: "gift" as const, includeIds: [member], sellerId: seller, currency: "IRR" };

test("F04: explicit empty restriction performs zero requests; missing operational transport refuses nonempty", async () => {
  let calls = 0;
  const request: PromotionReferenceRequest = async () => { calls++; return json([]); };
  const originalFetch = globalThis.fetch;
  let ambient = 0;
  globalThis.fetch = (async () => { ambient += 1; throw new Error("ambient fetch forbidden"); }) as typeof fetch;
  try {
    assert.deepEqual(await readExactOfferReferences([], "gift", request), []);
    await assert.rejects(readExactOfferReferences([member], "gift", null), /reference-unavailable/);
    assert.equal(calls, 0);
    assert.equal(ambient, 0);
  } finally {
    globalThis.fetch = originalFetch;
  }
  assert.equal(referenceOfferEligible(row(member), { purpose: "gift", includeIds: [] }), false);
  assert.equal(referenceOfferEligible(row(member), { purpose: "gift" }), true);
});

test("F04: exact member reads remain bounded to 20 identities and de-duplicate case-insensitively", async () => {
  const ids = ["10000000-0000-0000-0000-00000000000a", ...Array.from({ length: 20 }, (_, i) => makeId(i + 1))].sort();
  const calls: string[][] = [];
  const request: PromotionReferenceRequest = async path => {
    const url = new URL(path, "https://local.invalid");
    assert.equal(url.pathname, "/v1/admin/offers/references");
    const batch = url.searchParams.getAll("includeId");
    calls.push(batch);
    return json(batch.map(id => raw(id)));
  };
  const result = await readExactOfferReferences([...ids, "10000000-0000-0000-0000-00000000000A"], "gift", request);
  assert.deepEqual(calls.map(batch => batch.length), [20, 1]);
  assert.deepEqual(result.map(r => r.id), ids);
});

test("F04: unrelated/duplicate or truncated exact responses reject rather than broaden selection", async () => {
  for (const request of [
    async () => json([raw(other)]),
    async () => json([raw(member), raw(member)]),
    async () => json([raw(member)], 2),
    async () => new Response("{}", { status: 403 }),
  ]) await assert.rejects(readExactOfferReferences([member], "gift", request), /reference-unavailable/);
  // Missing/unavailable member is not fabricated from the requested ID.
  assert.deepEqual(await readExactOfferReferences([member], "gift", async () => json([])), []);
});

test("F04: reference admission uses current rows, exact seller/currency/member, active gift capability", () => {
  const chosen = row(member);
  assert.deepEqual(admittedOfferSelection([chosen], [chosen], restriction), [chosen]);
  assert.equal(admittedOfferSelection([chosen], null, restriction), null);
  assert.equal(admittedOfferSelection([chosen], [row(other)], restriction), null);
  for (const invalid of [
    row(member, foreign), row(member, seller, "USD"),
    { ...chosen, offer: { status: "inactive", giftCapable: true } },
    { ...chosen, offer: { status: "active", giftCapable: false, saleCapable: true } },
    { ...chosen, price: { amount: 0, currency: "IRR", sellerId: seller } },
  ]) assert.equal(admittedOfferSelection([chosen], [invalid], restriction), null);
  const fresh = { ...chosen, label: "Fresh label" };
  assert.deepEqual(admittedOfferSelection([chosen], [fresh], restriction), [fresh]);
});

test("F04: exact bundle revision/supplier/currency/composition is required; other suppliers never admitted", () => {
  const components = [
    { offerId: member, quantity: 1, sellerPartyId: seller },
    { offerId: other, quantity: 2, sellerPartyId: foreign },
  ];
  const catalog: PromotionReferenceRow = { id: bundleId, label: "Bundle", source: "reference", bundle: {
    bundleRevision: 2, sellerPartyId: seller, currency: "IRR", compositionMode: "fixed_all_of", isPublishable: true, components,
  } };
  const expected = { bundleId, revision: 2, sellerId: seller, currency: "IRR", components: [...components].reverse() };
  assert.equal(exactBundleReferenceConstraint(catalog, expected), null);
  const validComponents = components.map(component => ({ ...component, sellerPartyId: seller }));
  const valid = { ...catalog, bundle: { ...catalog.bundle!, components: validComponents } };
  assert.deepEqual(exactBundleReferenceConstraint(valid, { ...expected, components: validComponents }), { sellerId: seller, includeIds: [member, other] });
  for (const invalid of [
    { ...valid, bundle: { ...valid.bundle, compositionMode: "choose_n" } },
    { ...valid, bundle: { ...valid.bundle, isPublishable: false } },
    { ...valid, bundle: { ...valid.bundle, components: [validComponents[0]!, validComponents[0]!] } },
    { ...valid, bundle: { ...valid.bundle, components: [{ ...validComponents[0]!, quantity: 0 }] } },
  ]) assert.equal(exactBundleReferenceConstraint(invalid, { ...expected, components: undefined }), null);
  for (const mismatch of [
    { ...expected, components: validComponents, bundleId: makeId(99) },
    { ...expected, components: validComponents, revision: 1 },
    { ...expected, components: validComponents, currency: "USD" },
    { ...expected, components: validComponents, sellerId: foreign },
    { ...expected, components: [{ ...validComponents[0]!, quantity: 3 }, validComponents[1]!] },
  ]) assert.equal(exactBundleReferenceConstraint(valid, mismatch), null);
  assert.equal(exactBundleReferenceConstraint(undefined, expected), null);
});

test("F09: one bounded exact label read resolves shared bundle members without altering Catalog rows", async () => {
  const first: PromotionReferenceRow = { id: bundleId, label: "Bundle", source: "reference", bundle: {
    bundleRevision: 2, currency: "IRR", sellerPartyId: seller, components: [
      { offerId: member, quantity: 2, sellerPartyId: seller },
      { offerId: other, quantity: 1, sellerPartyId: seller },
    ],
  } };
  const second: PromotionReferenceRow = { ...first, id: makeId(41), bundle: { ...first.bundle!, components: [
    { offerId: member, quantity: 1, sellerPartyId: seller },
    { offerId: member, quantity: 1, sellerPartyId: foreign },
  ] } };
  let calls = 0;
  const result = await enrichBundleComponentNames([first, second], "gift", async path => {
    calls++;
    const ids = new URL(path, "https://local.invalid").searchParams.getAll("includeId");
    assert.deepEqual(ids, [member, other]);
    return json([raw(member), raw(other, foreign)]);
  });
  assert.equal(calls, 1);
  const correct = componentReferenceKey(member, seller);
  assert.deepEqual(result[0]?.componentNames?.get(correct), { productTitle: "Product", variantLabel: "Standard" });
  assert.equal(result[0]?.componentNames?.get(componentReferenceKey(other, seller)), undefined);
  assert.deepEqual(result[1]?.componentNames?.get(correct), { productTitle: "Product", variantLabel: "Standard" });
  assert.equal(result[1]?.componentNames?.get(componentReferenceKey(member, foreign)), undefined);
  assert.deepEqual(result[0]?.bundle, first.bundle);
  assert.equal("componentNames" in first, false);
});
test("F09: foreign or unavailable label responses leave the original Catalog row intact", async () => {
  const catalog: PromotionReferenceRow = { id: bundleId, label: "Bundle", source: "reference", bundle: {
    bundleRevision: 3, components: [{ offerId: member, quantity: 1, sellerPartyId: seller }],
  } };
  for (const request of [null, async () => json([raw(other)]), async () => new Response("{}", { status: 403 })]) {
    assert.deepEqual(await enrichBundleComponentNames([catalog], "gift", request), [catalog]);
  }
});

test("F04-02 draft gift identity admission is separate from the default-context price", () => {
  const noQuote = { ...row(member), price: { amount: null, currency: "", sellerId: seller } };
  assert.equal(referenceOfferEligible(noQuote, restriction), false);
  const pending = { ...restriction, allowPendingValuation: true };
  assert.equal(referenceOfferEligible(noQuote, pending), true);
  assert.deepEqual(admittedOfferSelection([noQuote], [noQuote], pending), [noQuote]);
  assert.equal(referenceOfferEligible(row(member, foreign), pending), false);
  assert.equal(referenceOfferEligible(row(other), pending), false);
  assert.equal(referenceOfferEligible(row(member, seller, "USD"), pending), true);
  assert.equal(referenceOfferEligible(row(member, seller, "USD"), restriction), false);
});
