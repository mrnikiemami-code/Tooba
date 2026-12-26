import assert from "node:assert/strict";
import test from "node:test";
import { formatSellerParticipationMinor } from "../../lib/i18n/seller-participation-messages.ts";
import {
  formatParticipationRole,
  formatParticipationStatus,
  mapSellerParticipationInbox,
  mapSellerParticipationLetter,
  quoteSellerGiftReplacement,
  submitSellerGiftReplacement,
  withdrawSellerGiftReplacement,
} from "./seller-participation-api.ts";

const defaultOfferId = "22222222-2222-4222-8222-222222222222";
const defaultOfferTargetId = "33333333-3333-4333-8333-333333333333";
const platformDefault = {
  planId: "p1",
  planScope: "campaign_default",
  mode: "platform",
  allocations: [{ allocationId: "a1", partyType: "platform", shareBps: 10000 }],
};
const percentageBenefit = { benefitId: "b1", form: "single", family: "percentage_off", percentageBps: 1000 };

function completeDocument(overrides: Record<string, unknown> = {}) {
  return { currency: "IRR", benefits: [percentageBenefit], fundingPlans: [platformDefault], ...overrides };
}

function offerTarget(overrides: Record<string, unknown> = {}) {
  return {
    targetKind: "offer",
    targetId: defaultOfferTargetId,
    offerId: defaultOfferId,
    specialPriceMinor: 1000,
    currency: "IRR",
    ...overrides,
  };
}

function acceptLetter(document: unknown, conditions: unknown = { mode: "all_items" }, currency = "IRR") {
  return mapSellerParticipationLetter({
    requestId: "r1",
    status: "pending",
    canRespond: true,
    canAccept: true,
    terms: {
      revisionId: "rev1",
      termsFingerprint: "fp",
      currency,
      itemScope: [],
      conditions,
      document,
    },
  });
}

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
    terms: { revisionId: "rev1", termsFingerprint: "fp", currency: "IRR", itemScope, document: completeDocument(),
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
    terms: { revisionId: "rev1", termsFingerprint: "fp", currency: "IRR", itemScope: [], document: completeDocument(),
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
      document: { currency: "IRR", fundingPlans: [platformDefault], benefits: [{ benefitId: "b1", form: "single",
        family: "set_price", setPriceVariant: "unit", quantityPrecision: 6, setPriceScopeMode: "items",
        setPriceScopeBinding: binding, setPriceTargets: [offerTarget()], caps: [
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
      document: { currency: "KWD", fundingPlans: [platformDefault], benefits: [{ benefitId: "b1", form: "single",
        family: "percentage_off", percentageBps: 1000, caps: [{ benefitId: "b1", unit: "money", capAmount }] }] } },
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
      document: { currency: "USD", fundingPlans: [platformDefault],
        benefits: [{ benefitId: "b1", form: "single", family: "set_price", setPriceVariant: "unit", setPriceScopeMode: "items",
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

test("A02: unknown benefits, malformed percentages and mismatched frozen currency cannot be accepted", () => {
  assert.equal(acceptLetter(completeDocument())?.canAccept, true);
  for (const benefit of [
    { ...percentageBenefit, percentageBps: undefined },
    { ...percentageBenefit, percentageBps: "1000" },
    { ...percentageBenefit, percentageBps: 10001 },
    { ...percentageBenefit, family: "unknown_family" },
  ]) {
    const letter = acceptLetter(completeDocument({ benefits: [benefit] }));
    assert.equal(letter?.canAccept, false);
    assert.ok(letter?.terms);
  }
  const currencyMismatch = acceptLetter(completeDocument({ currency: "USD" }));
  assert.equal(currencyMismatch?.canAccept, false);
  assert.ok(currencyMismatch?.terms);
});

test("participation letter blocks acceptance for incomplete or inconsistent contract economics while staying readable", () => {
  const valid = acceptLetter(completeDocument());
  assert.equal(valid?.canAccept, true);

  const withCaps = (caps: unknown) =>
    acceptLetter(completeDocument({ benefits: [{ ...percentageBenefit, caps }] }));
  const zero = withCaps([{ benefitId: "b1", unit: "money", capAmount: 0 }]);
  assert.equal(zero?.canAccept, true);
  assert.equal(zero?.terms?.document.benefits[0].caps[0].capAmount, 0);
  const unlimited = withCaps([{ benefitId: "b1", unit: "money", capAmount: null }]);
  assert.equal(unlimited?.canAccept, true);
  assert.equal(unlimited?.terms?.document.benefits[0].caps[0].capAmount, null);
  assert.equal(withCaps([{ benefitId: "b1", unit: "money", capAmount: "100" }])?.canAccept, false);
  assert.equal(withCaps([
    { benefitId: "b1", unit: "money", capAmount: 100 },
    { benefitId: "b1", unit: "money", capAmount: 200 },
  ])?.canAccept, false);
  assert.equal(withCaps([{ benefitId: "b2", unit: "money", capAmount: 100 }])?.canAccept, false);
  const malformedCaps = withCaps([null]);
  assert.equal(malformedCaps?.canAccept, false);
  assert.ok(malformedCaps?.terms);
  assert.equal(malformedCaps?.terms?.document.benefits[0].caps.length, 0);

  const emptyBenefits = acceptLetter(completeDocument({ benefits: [] }));
  assert.equal(emptyBenefits?.canAccept, false);
  assert.ok(emptyBenefits?.terms);
  assert.equal(emptyBenefits?.terms?.document.benefits.length, 0);
  const malformedBenefit = acceptLetter(completeDocument({ benefits: [null] }));
  assert.equal(malformedBenefit?.canAccept, false);
  assert.ok(malformedBenefit?.terms);
  assert.equal(malformedBenefit?.terms?.document.benefits.length, 0);
  assert.equal(acceptLetter(completeDocument({ benefits: [percentageBenefit, percentageBenefit] }))?.canAccept, false);
  assert.equal(acceptLetter(completeDocument({ benefits: [{ ...percentageBenefit, benefitId: "" }] }))?.canAccept, false);
  assert.equal(acceptLetter(completeDocument({ benefits: [{ ...percentageBenefit, benefitId: 5 }] }))?.canAccept, false);

  const missingFunding = acceptLetter({ currency: "IRR", benefits: [percentageBenefit] });
  assert.equal(missingFunding?.canAccept, false);
  assert.ok(missingFunding?.terms);
  assert.equal(missingFunding?.terms?.document.fundingPlans.length, 0);
  assert.equal(acceptLetter(completeDocument({ fundingPlans: [] }))?.canAccept, false);

  const withPlans = (fundingPlans: unknown) => acceptLetter(completeDocument({ fundingPlans }));
  const withDefaultAllocations = (allocations: unknown) =>
    withPlans([{ ...platformDefault, allocations }]);
  assert.equal(withDefaultAllocations([{ allocationId: "a1", partyType: "platform" }])?.canAccept, true);
  assert.equal(withDefaultAllocations([{ allocationId: "a1", partyType: "platform", shareBps: null }])?.canAccept, true);
  assert.equal(withDefaultAllocations([{ allocationId: "a1", partyType: "platform", shareBps: 0 }])?.canAccept, false);
  assert.equal(withDefaultAllocations([{ allocationId: "a1", partyType: "platform", shareBps: 9999 }])?.canAccept, false);
  assert.equal(withDefaultAllocations([{ allocationId: "a1", partyType: "platform", partyId: "seller-1" }])?.canAccept, false);
  assert.equal(withDefaultAllocations([])?.canAccept, false);
  assert.equal(withDefaultAllocations([null])?.canAccept, false);

  const shared = { ...platformDefault, mode: "shared", allocations: [
    { allocationId: "a1", partyType: "platform", shareBps: 6000 },
    { allocationId: "a2", partyType: "seller", shareBps: 4000 },
  ] };
  assert.equal(withPlans([shared])?.canAccept, true);
  assert.equal(withPlans([{ ...shared, allocations: [shared.allocations[0], { ...shared.allocations[1], shareBps: 3999 }] }])?.canAccept, false);
  assert.equal(withPlans([{ ...shared, allocations: [shared.allocations[0], { ...shared.allocations[1], shareBps: null }] }])?.canAccept, false);
  assert.equal(withPlans([{ ...shared, allocations: [shared.allocations[0], { ...shared.allocations[1], shareBps: 0 }] }])?.canAccept, false);
  assert.equal(withPlans([{ ...shared, allocations: [shared.allocations[0]] }])?.canAccept, false);
  assert.equal(withPlans([{ ...shared, allocations: [shared.allocations[0], { allocationId: "a2", partyType: "platform", shareBps: 4000 }] }])?.canAccept, false);

  const partner = { planId: "p2", planScope: "campaign_default", mode: "partner",
    allocations: [{ allocationId: "a2", partyType: "partner", partyId: "partner-1", shareBps: null }] };
  assert.equal(withPlans([partner])?.canAccept, true);
  assert.equal(withPlans([{ ...partner, allocations: [{ allocationId: "a2", partyType: "partner", shareBps: 10000 }] }])?.canAccept, false);

  const override = { planId: "p2", planScope: "benefit_override", benefitId: "b1", mode: "seller",
    allocations: [{ allocationId: "a2", partyType: "seller", shareBps: 10000 }] };
  assert.equal(withPlans([platformDefault, override])?.canAccept, true);
  assert.equal(withPlans([platformDefault, { ...override, benefitId: "b2" }])?.canAccept, false);
  assert.equal(withPlans([platformDefault, override, { ...override, planId: "p3",
    allocations: [{ allocationId: "a3", partyType: "seller", shareBps: 10000 }] }])?.canAccept, false);
  assert.equal(withPlans([platformDefault, { ...override, planId: "p1" }])?.canAccept, false);
  assert.equal(withPlans([platformDefault, { ...override, allocations: [{ allocationId: "a1", partyType: "seller", shareBps: 10000 }] }])?.canAccept, false);
  assert.equal(withPlans([platformDefault, { ...platformDefault, planId: "p2",
    allocations: [{ allocationId: "a2", partyType: "platform", shareBps: 10000 }] }])?.canAccept, false);
  assert.equal(withPlans([{ ...platformDefault, benefitId: "b1" }])?.canAccept, false);
  assert.equal(withPlans([override])?.canAccept, false);
});

test("Offer-only items price matrices enforce bounded, distinct and complete rows without bundle revisions", () => {
  const matrix = (targets: unknown) => acceptLetter(completeDocument({
    benefits: [{ benefitId: "b1", form: "single", family: "set_price", setPriceVariant: "unit",
      setPriceScopeMode: "items", setPriceScopeBinding: "a".repeat(64), setPriceTargets: targets }],
  }));
  const guidFor = (value: number) => `00000000-0000-4000-8000-${value.toString(16).padStart(12, "0")}`;
  const rows = (count: number) => Array.from({ length: count }, (_, index) => offerTarget({
    targetId: guidFor(index + 1),
    offerId: guidFor(1000 + index),
  }));
  const valid = matrix([offerTarget()]);
  assert.equal(valid?.canAccept, true);
  assert.equal(valid?.terms?.document.benefits[0].setPriceTargets[0].targetKind, "offer");
  assert.equal(matrix(rows(60))?.canAccept, true);
  assert.equal(matrix(rows(61))?.canAccept, false);
  assert.equal(matrix([])?.canAccept, false);
  assert.equal(matrix(null)?.canAccept, false);
  assert.equal(matrix([null])?.canAccept, false);
  assert.equal(matrix([offerTarget(), offerTarget({ targetId: guidFor(2) })])?.canAccept, false);
  assert.equal(matrix([offerTarget(), offerTarget({ offerId: guidFor(1001) })])?.canAccept, false);
  assert.equal(matrix([offerTarget({ targetId: "not-a-guid" })])?.canAccept, false);
  assert.equal(matrix([offerTarget({ offerId: "offer-1" })])?.canAccept, false);
  assert.equal(matrix([offerTarget({ targetKind: "bundle" })])?.canAccept, false);
  assert.equal(matrix([{ ...offerTarget(), bundleId: "11111111-1111-4111-8111-111111111111" }])?.canAccept, false);
  assert.equal(matrix([offerTarget({ specialPriceMinor: 0 })])?.canAccept, false);
  assert.equal(matrix([offerTarget({ specialPriceMinor: -1 })])?.canAccept, false);
  assert.equal(matrix([offerTarget({ specialPriceMinor: Number.MAX_SAFE_INTEGER + 1 })])?.canAccept, false);
  assert.equal(matrix([offerTarget({ specialPriceMinor: "1000" })])?.canAccept, false);
  assert.equal(matrix([offerTarget({ currency: "USD" })])?.canAccept, false);
  assert.equal(matrix([offerTarget({ currency: "irr" })])?.canAccept, false);
});

const grantSellerId = "11111111-1111-4111-8111-111111111111";
const grantRequestId = "22222222-2222-4222-8222-222222222222";
const grantCampaignId = "33333333-3333-4333-8333-333333333333";
const grantProposalId = "44444444-4444-4444-8444-444444444444";
const grantRevisionId = "55555555-5555-4555-8555-555555555555";
const grantBenefitId = "66666666-6666-4666-8666-666666666666";
const grantGiftRowId = "77777777-7777-4777-8777-777777777777";
const grantPlanId = "88888888-8888-4888-8888-888888888888";
const grantPriceId = "99999999-9999-4999-8999-999999999999";
const grantOfferA = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";
const grantOfferB = "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb";
const grantBundleId = "cccccccc-cccc-4ccc-8ccc-cccccccccccc";
const grantAgreementId = "dddddddd-dddd-4ddd-8ddd-dddddddddddd";
const grantActorId = "eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee";
const grantAllocationId = "ffffffff-ffff-4fff-8fff-ffffffffffff";
const grantFpA = "a".repeat(64);
const grantFpB = "b".repeat(64);
const grantFpC = "c".repeat(64);

function grantSide(rowKind: "offer" | "bundle", referenceOfferId: string, overrides: Record<string, unknown> = {}) {
  const bundle = rowKind === "bundle";
  return {
    revisionId: grantRevisionId, benefitId: grantBenefitId, tierId: null, giftRowId: grantGiftRowId,
    rowKind, referenceOfferId, bundleId: bundle ? grantBundleId : null, bundleRevision: bundle ? 2 : null,
    quantity: 1, authority: "platform", planId: grantPlanId, market: "ir", currency: "IRR",
    currencyDecimalPlaces: 0, salesChannel: 1, priceId: grantPriceId,
    unitPriceMinor: 200000, totalMinor: 200000, customerChargeMinor: 200000,
    shares: [{ allocationId: grantAllocationId, allocationOrder: 0, partyType: "platform", partyId: null,
      shareBps: 10000, shareAmountMinor: 200000 }],
    ...overrides,
  };
}

function grantProposal(overrides: Record<string, unknown> = {}) {
  return {
    proposalId: grantProposalId, requestId: grantRequestId, campaignId: grantCampaignId, campaignRevision: 4,
    revisionId: grantRevisionId, proposalVersion: 2, status: "pending", termsFingerprint: grantFpA,
    originalTermsFingerprint: grantFpB, proposedTermsFingerprint: grantFpC,
    benefitId: grantBenefitId, tierId: null, giftRowId: grantGiftRowId,
    originalRowKind: "offer", originalReferenceOfferId: grantOfferA, originalBundleId: null, originalBundleRevision: null,
    proposedRowKind: "offer", proposedReferenceOfferId: grantOfferB, proposedBundleId: null, proposedBundleRevision: null,
    quantity: 1, authority: "platform", planId: grantPlanId, market: "ir", currency: "IRR",
    currencyDecimalPlaces: 0, salesChannel: 1, proposedPriceId: grantPriceId,
    proposedUnitPriceMinor: 200000, proposedTotalMinor: 200000, customerChargeMinor: 200000,
    original: grantSide("offer", grantOfferA), proposed: grantSide("offer", grantOfferB),
    responseDeadline: "2026-12-28T12:00:00Z", submittedByPartyId: grantSellerId,
    submittedAt: "2026-12-26T10:00:00Z", decidedByActorId: null, decidedAt: null, ...overrides,
  };
}

function grantAgreement(overrides: Record<string, unknown> = {}) {
  return {
    agreementId: grantAgreementId, proposalId: grantProposalId, requestId: grantRequestId, campaignId: grantCampaignId,
    campaignRevision: 4, revisionId: grantRevisionId, termsFingerprint: grantFpA, sellerPartyId: grantSellerId,
    proposalVersion: 2, benefitId: grantBenefitId, tierId: null, giftRowId: grantGiftRowId,
    original: grantSide("offer", grantOfferA), proposed: grantSide("offer", grantOfferB),
    approvedByActorId: grantActorId, approvedAt: "2026-12-26T11:00:00Z", ...overrides,
  };
}

function grantQuote(overrides: Record<string, unknown> = {}) {
  return {
    requestId: grantRequestId, campaignId: grantCampaignId, campaignRevision: 4, revisionId: grantRevisionId,
    revisionTermsFingerprint: grantFpA, responseDeadline: "2026-12-28T12:00:00Z", sellerPartyId: grantSellerId,
    giftRowId: grantGiftRowId, benefitId: grantBenefitId, tierId: null,
    original: grantSide("offer", grantOfferA), proposed: grantSide("offer", grantOfferB),
    originalTermsFingerprint: grantFpB, proposedTermsFingerprint: grantFpC, termsFingerprint: grantFpA, ...overrides,
  };
}

function grantLetter(overrides: Record<string, unknown> = {}) {
  return mapSellerParticipationLetter({
    requestId: grantRequestId, status: "pending", canRespond: true, canAccept: true,
    allowSellerGiftReplacement: true, canProposeGiftReplacement: true,
    terms: { revisionId: grantRevisionId, termsFingerprint: grantFpA, currency: "IRR", itemScope: [],
      conditions: { mode: "all_items" }, document: completeDocument() },
    ...overrides,
  });
}

test("F04: legacy letter defaults gift replacement off and stays ordinarily acceptable", () => {
  const letter = acceptLetter(completeDocument());
  assert.equal(letter?.allowSellerGiftReplacement, false);
  assert.equal(letter?.canProposeGiftReplacement, false);
  assert.deepEqual(letter?.replaceableGiftRows, []);
  assert.equal(letter?.pendingGiftReplacement, null);
  assert.deepEqual(letter?.giftReplacementHistory, []);
  assert.equal(letter?.effectiveGiftReplacement, null);
  assert.equal(letter?.canAccept, true);
});

test("F04: pending proposal blocks ordinary acceptance and malformed gift state fails closed while readable", () => {
  const pendingLetter = grantLetter({ pendingGiftReplacement: grantProposal(),
    replaceableGiftRows: [{ giftRowId: grantGiftRowId, benefitId: grantBenefitId, tierId: null,
      rowKind: "offer", referenceOfferId: grantOfferA, bundleId: null, bundleRevision: null, quantity: 1 }] });
  assert.equal(pendingLetter?.canAccept, false);
  assert.equal(pendingLetter?.canProposeGiftReplacement, false);
  assert.equal(pendingLetter?.pendingGiftReplacement?.proposalVersion, 2);
  assert.equal(pendingLetter?.pendingGiftReplacement?.proposed.referenceOfferId, grantOfferB);
  assert.equal(pendingLetter?.pendingGiftReplacement?.original.referenceOfferId, grantOfferA);
  assert.equal(pendingLetter?.replaceableGiftRows[0].giftRowId, grantGiftRowId);
  assert.ok(pendingLetter?.terms);

  assert.equal(grantLetter({ pendingGiftReplacement: grantProposal({ status: "bogus" }) })?.canAccept, false);
  assert.equal(grantLetter({ pendingGiftReplacement: grantProposal({ proposed: grantSide("offer", grantOfferA) }) })?.canAccept, false);
  assert.equal(grantLetter({ pendingGiftReplacement: grantProposal({ proposedRowKind: "bundle" }) })?.canAccept, false);
  assert.equal(grantLetter({ giftReplacementHistory: [grantProposal({ status: "approved" }), { bad: true }] })?.canAccept, false);
  assert.equal(grantLetter({ giftReplacementHistory: "bad" })?.canAccept, false);
  assert.equal(grantLetter({ effectiveGiftReplacement: { bad: true } })?.canAccept, false);
  assert.equal(grantLetter({ replaceableGiftRows: [null] })?.canAccept, false);
  assert.equal(grantLetter({ canProposeGiftReplacement: true, allowSellerGiftReplacement: false })?.canProposeGiftReplacement, false);
  assert.equal(grantLetter({ canProposeGiftReplacement: true, pendingGiftReplacement: grantProposal() })?.canProposeGiftReplacement, false);
  assert.equal(grantLetter({ canAccept: false })?.canAccept, false);
});

test("F04: approved agreement remains mapped and history keeps decided states", () => {
  const approved = grantProposal({ status: "approved", decidedByActorId: grantActorId, decidedAt: "2026-12-26T11:00:00Z" });
  const letter = grantLetter({ canAccept: false, canProposeGiftReplacement: false,
    pendingGiftReplacement: null, giftReplacementHistory: [approved], effectiveGiftReplacement: grantAgreement() });
  assert.equal(letter?.pendingGiftReplacement, null);
  assert.equal(letter?.giftReplacementHistory[0].status, "approved");
  assert.equal(letter?.effectiveGiftReplacement?.sellerPartyId, grantSellerId);
  assert.equal(letter?.effectiveGiftReplacement?.termsFingerprint, grantFpA);
  assert.equal(letter?.effectiveGiftReplacement?.proposed?.referenceOfferId, grantOfferB);
  assert.equal(letter?.effectiveGiftReplacement?.proposed?.shares[0].shareAmountMinor, 200000);
});

test("F04: seller gift replacement quote, submit and withdraw bind exact payloads and fail closed", async () => {
  const originalFetch = globalThis.fetch;
  const calls: { url: string; init: RequestInit | undefined }[] = [];
  let respond: () => Response = () => new Response("{}", { status: 200 });
  globalThis.fetch = (async (input: RequestInfo | URL, init?: RequestInit) => {
    calls.push({ url: String(input), init });
    return respond();
  }) as typeof fetch;
  const json = (value: unknown, status = 200) =>
    new Response(JSON.stringify(value), { status, headers: { "content-type": "application/json" } });
  try {
    const selection = { giftRowId: grantGiftRowId, proposedRowKind: "offer" as const,
      proposedReferenceOfferId: grantOfferB, proposedBundleId: null, proposedBundleRevision: null };
    const signal = new AbortController().signal;
    respond = () => json(grantQuote());
    const quoted = await quoteSellerGiftReplacement(grantSellerId, grantRequestId, selection, signal);
    assert.equal(quoted.ok, true);
    if (quoted.ok) {
      assert.equal(quoted.quote.proposed.referenceOfferId, grantOfferB);
      assert.equal(calls[0].url, `/v1/seller/promotion-participation-requests/${grantRequestId}/gift-replacement/quote`);
      assert.equal(calls[0].init?.method, "POST");
      assert.equal(calls[0].init?.signal, signal);
      assert.deepEqual(JSON.parse(String(calls[0].init?.body)), {
        giftRowId: grantGiftRowId, proposedRowKind: "offer", proposedReferenceOfferId: grantOfferB,
        proposedBundleId: null, proposedBundleRevision: null,
      });

      respond = () => json(grantLetter({ pendingGiftReplacement: grantProposal(), canAccept: false }));
      const submitted = await submitSellerGiftReplacement(grantSellerId, grantRequestId, quoted.quote, signal);
      assert.equal(submitted.ok, true);
      if (submitted.ok) assert.equal(submitted.letter?.pendingGiftReplacement?.proposalId, grantProposalId);
      assert.equal(calls[1].url, `/v1/seller/promotion-participation-requests/${grantRequestId}/gift-replacement`);
      assert.deepEqual(JSON.parse(String(calls[1].init?.body)), {
        giftRowId: grantGiftRowId, proposedRowKind: "offer", proposedReferenceOfferId: grantOfferB,
        proposedBundleId: null, proposedBundleRevision: null,
        originalTermsFingerprint: grantFpB, proposedTermsFingerprint: grantFpC, termsFingerprint: grantFpA,
      });

      respond = () => json(grantLetter({ pendingGiftReplacement: null, canAccept: true }));
      const withdrawn = await withdrawSellerGiftReplacement(grantSellerId, grantRequestId, grantProposalId, 2, signal);
      assert.equal(withdrawn.ok, true);
      assert.equal(calls[2].url,
        `/v1/seller/promotion-participation-requests/${grantRequestId}/gift-replacement/${grantProposalId}/withdraw`);
      assert.deepEqual(JSON.parse(String(calls[2].init?.body)), { proposalVersion: 2 });
      assert.equal(calls[2].init?.signal, signal);
    }

    const before = calls.length;
    const invalidSelection = await quoteSellerGiftReplacement(grantSellerId, grantRequestId,
      { ...selection, proposedRowKind: "bundle" });
    assert.deepEqual(invalidSelection, { ok: false, errorCode: "seller-participation-invalid-selection" });
    assert.equal((await quoteSellerGiftReplacement(grantSellerId, grantRequestId,
      { ...selection, proposedReferenceOfferId: "bad" })).ok, false);
    assert.equal((await submitSellerGiftReplacement(grantSellerId, grantRequestId,
      grantQuote({ sellerPartyId: grantOfferA }))).ok, false);
    assert.equal((await withdrawSellerGiftReplacement(grantSellerId, grantRequestId, grantProposalId, 0)).ok, false);
    assert.equal(calls.length, before);

    respond = () => json({ errorCode: "promotion.participation.gift_replacement_not_allowed" }, 400);
    assert.deepEqual(await quoteSellerGiftReplacement(grantSellerId, grantRequestId, selection),
      { ok: false, errorCode: "promotion.participation.gift_replacement_not_allowed" });
    respond = () => json({}, 403);
    assert.deepEqual(await withdrawSellerGiftReplacement(grantSellerId, grantRequestId, grantProposalId, 2),
      { ok: false, errorCode: "seller.authorization.denied", denied: true });
    respond = () => json({ errorCode: "promotion.participation.gift_replacement_rejected" }, 409);
    assert.deepEqual(await submitSellerGiftReplacement(grantSellerId, grantRequestId, grantQuote()),
      { ok: false, errorCode: "promotion.participation.gift_replacement_rejected" });
    respond = () => json(grantQuote({ requestId: grantOfferA }));
    assert.deepEqual(await quoteSellerGiftReplacement(grantSellerId, grantRequestId, selection),
      { ok: false, errorCode: "seller-participation-invalid" });
    respond = () => json(grantQuote({ proposed: grantSide("bundle", grantOfferB) }));
    assert.deepEqual(await quoteSellerGiftReplacement(grantSellerId, grantRequestId, selection),
      { ok: false, errorCode: "seller-participation-invalid" });
    respond = () => json(grantQuote({ proposed: grantSide("offer", grantOfferB, { giftRowId: grantOfferA }) }));
    assert.deepEqual(await quoteSellerGiftReplacement(grantSellerId, grantRequestId, selection),
      { ok: false, errorCode: "seller-participation-invalid" });
    respond = () => json({ errorCode: "promotion.participation.gift_replacement_missing" }, 404);
    assert.deepEqual(await withdrawSellerGiftReplacement(grantSellerId, grantRequestId, grantProposalId, 2),
      { ok: false, errorCode: "promotion.participation.gift_replacement_missing" });
  } finally {
    globalThis.fetch = originalFetch;
  }
});
