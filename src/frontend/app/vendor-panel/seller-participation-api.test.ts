import assert from "node:assert/strict";
import test from "node:test";
import { formatSellerParticipationMinor } from "../../lib/i18n/seller-participation-messages.ts";
import {
  formatParticipationRole,
  formatParticipationStatus,
  mapSellerParticipationInbox,
  mapSellerParticipationLetter,
} from "./seller-participation-api.ts";

test("participation inbox maps rows, preserves total and paging", () => {
  const page = mapSellerParticipationInbox({
    rows: [
      {
        requestId: "r1",
        campaignId: "c1",
        campaignName: "کمپین نوروز",
        effectiveFrom: "2027-03-01T00:00:00Z",
        effectiveTo: "2027-03-10T00:00:00Z",
        responseDeadline: "2027-02-20T00:00:00Z",
        status: "pending",
        roles: ["selling"],
        createdAt: "2027-02-01T00:00:00Z",
        respondedAt: null,
      },
    ],
    totalCount: 42,
    page: 2,
    pageSize: 20,
  });
  assert.ok(page);
  assert.equal(page?.totalCount, 42);
  assert.equal(page?.page, 2);
  assert.equal(page?.rows.length, 1);
  assert.equal(page?.rows[0].requestId, "r1");
  assert.deepEqual(page?.rows[0].roles, ["selling"]);
  assert.equal(page?.rows[0].respondedAt, null);
});

test("participation inbox drops rows without a request id", () => {
  const page = mapSellerParticipationInbox({ rows: [{ campaignName: "x" }, { requestId: "ok" }], totalCount: 2 });
  assert.equal(page?.rows.length, 1);
  assert.equal(page?.rows[0].requestId, "ok");
});

test("participation letter derives canRespond strictly from server flag", () => {
  const open = mapSellerParticipationLetter({ requestId: "r1", status: "pending", canRespond: true });
  assert.equal(open?.canRespond, true);
  assert.equal(open?.canAccept, false);
  assert.equal(open?.termsStale, false);
  assert.equal(open?.terms, null);
  assert.equal(mapSellerParticipationLetter({ requestId: "r1", canRespond: true, canAccept: true })?.canAccept, false);
  assert.equal(mapSellerParticipationLetter({ requestId: "r1", canRespond: false, canAccept: true })?.canAccept, false);
  const closed = mapSellerParticipationLetter({ requestId: "r1", status: "pending", canRespond: false });
  assert.equal(closed?.canRespond, false);
  const missing = mapSellerParticipationLetter({ requestId: "r1" });
  assert.equal(missing?.canRespond, false);
});

test("participation letter maps immutable terms and stale marker", () => {
  const letter = mapSellerParticipationLetter({
    requestId: "r1",
    status: "pending",
    canRespond: true,
    canAccept: false,
    termsStale: true,
    terms: {
      revisionId: "rev1",
      revisionNumber: 3,
      lifecycle: "confirmed",
      currency: "IRR",
      market: "ir",
      effectiveFrom: "2027-03-01T00:00:00Z",
      effectiveTo: "2027-03-10T00:00:00Z",
      participationDeadline: "2027-02-20T00:00:00Z",
      termsFingerprint: "abc",
      document: {
        currency: "IRR",
        participationDeadline: "2027-02-20T00:00:00Z",
        benefits: [
          {
            benefitId: "b1",
            form: "single",
            family: "percentage_off",
            percentageBps: 1500,
            giftItems: [{ rowId: "g1", rowKind: "offer", offerId: "o1", quantity: 1 }],
            caps: [{ benefitId: "b1", unit: "money", capAmount: 5000000 }],
          },
        ],
        fundingPlans: [
          {
            planId: "p1",
            planScope: "campaign_default",
            mode: "platform",
            allocations: [{ allocationId: "a1", partyType: "platform", shareBps: 10000 }],
          },
        ],
        limits: { budgetMode: "limited", budgetCapMinor: 100000000, claimPolicy: "auto", funderLimits: [] },
      },
      itemScope: [{ kind: "offer_id", ids: ["o1"] }],
    },
  });
  assert.equal(letter?.termsStale, true);
  assert.equal(letter?.canRespond, false);
  assert.equal(letter?.canAccept, false);
  assert.equal(letter?.terms?.revisionNumber, 3);
  assert.equal(letter?.terms?.document.currency, "IRR");
  assert.equal(letter?.terms?.document.benefits[0].percentageBps, 1500);
  assert.equal(letter?.terms?.document.benefits[0].giftItems[0].offerId, "o1");
  assert.equal(letter?.terms?.document.fundingPlans[0].allocations[0].shareBps, 10000);
  assert.equal(letter?.terms?.document.limits?.budgetCapMinor, 100000000);
  assert.deepEqual(letter?.terms?.itemScope, [{ kind: "offer_id", ids: ["o1"] }]);
});

test("participation labels localize status and role", () => {
  assert.equal(formatParticipationStatus("pending"), "در انتظار پاسخ شما");
  assert.equal(formatParticipationStatus("accepted"), "پذیرفته‌شده");
  assert.equal(formatParticipationStatus("accepted", "en-US"), "Accepted");
  assert.equal(formatParticipationStatus("accepted", "ru-RU"), "Принято");
  assert.equal(formatParticipationStatus("excluded"), "مستثنا‌شده");
  assert.equal(formatParticipationStatus("excluded", "en-US"), "Excluded");
  assert.equal(formatParticipationRole("selling"), "فروشندهٔ کالا");
  assert.equal(formatParticipationRole("gift-supplier"), "تأمین‌کنندهٔ هدیه");
});

test("F07 large seller letter is metadata only; malformed snapshot identity blocks consent", () => {
  const selection = {
    selectionSetId: "10000000-0000-4000-8000-000000000001",
    nodeId: "10000000-0000-4000-8000-000000000002",
    setRevision: 9, memberCount: 500000,
  };
  const makeLetter = (itemScope: unknown) => mapSellerParticipationLetter({
    requestId: "r1", canRespond: true, canAccept: true,
    terms: { revisionId: "rev1", termsFingerprint: "fp", itemScope, document: {},
      conditions: { mode: "conditions", root: { kind: "predicate", operator: "in", fact: "offer_id", memberCount: 500000, children: [] } } },
  });
  const group = { kind: "offer_id", ids: [], selections: [selection] };
  const letter = makeLetter([group]);
  assert.deepEqual(letter?.terms?.itemScope, [group]);
  assert.equal(letter?.canAccept, true);
  assert.equal(mapSellerParticipationLetter({ ...letter, canRespond: true, canAccept: true, termsStale: true })?.canAccept, false);
  assert.equal(makeLetter([{ ...group, selections: [{ ...selection, setRevision: 0 }] }])?.canAccept, false);
  assert.equal(makeLetter([{ ...group, selections: [{ ...selection, memberCount: 500001 }] }])?.terms, null);
  assert.equal(makeLetter([{ ...group, ids: Array(21).fill("id") }])?.terms, null);
});

test("F06 frozen typed condition values survive and missing or invalid operands block acceptance", () => {
  const productId = "10000000-0000-4000-8000-000000000001";
  const quantity = { kind: "predicate", operator: "gte", fact: "qualifying_product_quantities", memberCount: 1, children: [],
    productQuantities: { rows: [{ productId, requiredQuantity: 8 }] } };
  const price = { kind: "predicate", operator: "between", fact: "offer_sale_price", memberCount: 0, children: [],
    salePrice: { operator: "between", threshold: "900719925474099.0001", upperThreshold: "900719925474099.0002", currency: "IRR" } };
  const map = (children: unknown[]) => mapSellerParticipationLetter({
    requestId: "r1", canRespond: true, canAccept: true,
    terms: { revisionId: "rev1", termsFingerprint: "fp", currency: "IRR", itemScope: [], document: {},
      conditions: { mode: "conditions", productLabels: { "en-US": { [productId]: "Product A" } }, root: { kind: "group", operator: "all", memberCount: 1, children } } },
  });
  const valid = map([quantity, price]);
  assert.equal(valid?.canAccept, true);
  assert.equal(valid?.terms?.conditions.productLabels["en-us"][productId], "Product A");
  assert.deepEqual(valid?.terms?.conditions.root?.children[0].productQuantities, quantity.productQuantities.rows);
  assert.deepEqual(valid?.terms?.conditions.root?.children[1].salePrice, price.salePrice);
  assert.equal(map([{ ...quantity, productQuantities: null }, price])?.canAccept, false);
  assert.equal(map([quantity, { ...price, salePrice: { ...price.salePrice, upperThreshold: "900719925474099.0000" } }])?.canAccept, false);
  assert.equal(map([quantity, null])?.canAccept, false);
  assert.equal(mapSellerParticipationLetter({ requestId: "r1", canRespond: true, canAccept: true,
    terms: { revisionId: "rev1", termsFingerprint: "fp", itemScope: [], document: {} } })?.canAccept, false);
});

test("F06 separate physical and money caps preserve exact quantity, zero, unlimited and scope binding", () => {
  const make = (amount: number | null, echo: string | null, binding = "a".repeat(64)) => mapSellerParticipationLetter({
    requestId: "r1", canRespond: true, canAccept: true,
    terms: { revisionId: "rev1", termsFingerprint: "fp", currency: "IRR", itemScope: [], conditions: { mode: "all_items" },
      document: { benefits: [{ benefitId: "b1", family: "set_price", quantityPrecision: 6, setPriceScopeMode: "items",
        setPriceScopeBinding: binding, caps: [
          { benefitId: "b1", unit: "money", capAmount: 0 },
          { benefitId: "b1", unit: "quantity", quantityAmount: amount, quantityAmountExact: echo, quantityPrecision: 6 },
        ] }] } },
  });
  const valid = make(2.500001, "2.500001");
  assert.equal(valid?.canAccept, true);
  assert.equal(valid?.terms?.document.benefits[0].quantityPrecision, 6);
  assert.equal(valid?.terms?.document.benefits[0].caps[1].quantityAmountExact, "2.500001");
  assert.equal(valid?.terms?.document.benefits[0].caps[0].capAmount, 0);
  assert.equal(make(0, "0")?.canAccept, true);
  assert.equal(make(null, null)?.canAccept, true);
  assert.equal(make(2.500001, "2.500002")?.canAccept, false);
  assert.equal(make(0, "0", "invalid")?.canAccept, false);
});

test("frozen currency scale formats exact minor amounts without locale inference", () => {
  assert.equal(formatSellerParticipationMinor(1234, "KWD", "en-US", 3), "1.234 KWD");
  assert.equal(formatSellerParticipationMinor(9007199254740991, "USD", "en-US", 2), "90,071,992,547,409.91 USD");
  assert.equal(formatSellerParticipationMinor(1234, "IRR", "en-US", 0), "1,234 IRR");
  assert.match(formatSellerParticipationMinor(1234, "KWD", "en-US"), /stored minor units/);
  const make = (scale: number, capAmount: number) => mapSellerParticipationLetter({
    requestId: "r1", canRespond: true, canAccept: true,
    terms: { revisionId: "rev1", termsFingerprint: "fp", currency: "KWD", currencyDecimalPlaces: scale,
      itemScope: [], conditions: { mode: "all_items" },
      document: { benefits: [{ benefitId: "b1", caps: [{ benefitId: "b1", unit: "money", capAmount }] }] } },
  });
  assert.equal(make(3, 1234)?.terms?.currencyDecimalPlaces, 3);
  assert.equal(make(3, 1234)?.canAccept, true);
  assert.equal(make(3, Number.MAX_SAFE_INTEGER + 1)?.canAccept, false);
  assert.equal(make(5, 1234)?.terms, null);
});

test("R04-02 seller letter retains exact bundle revision and mixed target obligations", () => {
  const bundleId = "11111111-1111-4111-8111-111111111111";
  const offerId = "22222222-2222-4222-8222-222222222222";
  const keys = [{ bundleId, bundleRevision: 1 }, { bundleId, bundleRevision: 2 }];
  const targets = [
    { targetKind: "offer", targetId: "33333333-3333-4333-8333-333333333333", offerId, specialPriceMinor: 1234, currency: "USD" },
    ...keys.map((key, i) => ({ ...key, targetKind: "bundle", targetId: `44444444-4444-4444-8444-44444444444${i}`,
      offerId: null, specialPriceMinor: 2000 + i, currency: "USD" })),
  ];
  const make = (revisions: unknown, rows: unknown) => mapSellerParticipationLetter({
    requestId: "r1", canRespond: true, canAccept: true,
    terms: { revisionId: "rev1", termsFingerprint: "fp", currency: "USD", itemScope: [],
      conditions: { mode: "conditions", root: { kind: "predicate", operator: "in", fact: "bundle_revision",
        memberCount: 2, bundleRevisions: revisions, children: [] } },
      document: { benefits: [{ benefitId: "b1", family: "set_price", setPriceVariant: "unit", setPriceScopeMode: "items",
        setPriceScopeBinding: "a".repeat(64), setPriceTargets: rows }] } },
  });
  const valid = make({ keys }, targets);
  assert.equal(valid?.canAccept, true);
  assert.deepEqual(valid?.terms?.conditions.root?.bundleRevisions, keys);
  assert.equal(valid?.terms?.document.benefits[0].setPriceTargets[2].bundleRevision, 2);
  assert.equal(valid?.terms?.document.benefits[0].setPriceTargets[2].specialPriceMinor, 2001);
  assert.equal(make(null, targets)?.canAccept, false);
  assert.equal(make({ keys: [keys[0], keys[0]] }, targets)?.canAccept, false);
  assert.equal(make({ keys }, targets.slice(0, 2))?.canAccept, false);
  assert.equal(make({ keys }, [...targets.slice(0, 2), { ...targets[2], bundleRevision: 3 }])?.canAccept, false);
  assert.equal(make({ keys }, [...targets.slice(0, 2), { ...targets[2], offerId }])?.canAccept, false);
  assert.equal(make({ keys }, [...targets.slice(0, 2), { ...targets[2], specialPriceMinor: Number.MAX_SAFE_INTEGER + 1 }])?.canAccept, false);
});
