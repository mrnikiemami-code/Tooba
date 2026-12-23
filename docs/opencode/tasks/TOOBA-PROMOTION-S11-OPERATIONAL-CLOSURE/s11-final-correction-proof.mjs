// Authenticated DEV proof for the S11 reference Offer decision (2026-12-23):
// supplier-funded and marketplace-funded gift rows bind a real reference Offer and record
// their financial commitment at draft -> confirmed; invalid Offers are rejected.
// Uses only existing DEV identities; never creates or links a Party.
const base = process.env.TOOBA_HOST || "http://127.0.0.1:5088";

async function call(method, path, headers = {}, body) {
  const response = await fetch(base + path, {
    method,
    headers: { Accept: "application/json", "Content-Type": "application/json", ...headers },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await response.text();
  let json = null;
  try { json = text ? JSON.parse(text) : null; } catch { /* non-json */ }
  return {
    status: response.status,
    json,
    bodyLength: text.length,
    bodyPreview: text.slice(0, 400),
    contentType: response.headers.get("content-type"),
  };
}

function findAll(obj, key, acc = []) {
  if (Array.isArray(obj)) { for (const v of obj) findAll(v, key, acc); return acc; }
  if (obj && typeof obj === "object") {
    for (const [k, v] of Object.entries(obj)) {
      if (k.toLowerCase() === key.toLowerCase()) acc.push(v);
      findAll(v, key, acc);
    }
  }
  return acc;
}
const pick = (obj, key) => findAll(obj, key)[0];

const now = Date.now();
const iso = (days) => new Date(now + days * 86400000).toISOString();
const effectiveFrom = iso(10);
const effectiveTo = iso(20);
const deadline = iso(5);
const limits = {
  budgetMode: "limited", budgetCapMinor: 1000000, maxCampaignOrders: 100, maxUsesPerCustomer: 2,
  perCustomerPeriod: "campaign", maxMonetaryPerOrderMinor: 500000, claimPolicy: "auto", couponCode: null,
  funderLimits: [],
};

function benefit({ benefitId, offerId, quantity = 1 }) {
  return {
    benefitId, form: "single", family: "gift_product", tierBasis: null, tierMode: null,
    quantityPrecision: null, receiptMode: "once", repeatStep: null, repeatCap: null,
    percentageBps: null, amountMinor: null, fixedMode: null, setPriceVariant: null,
    bundleId: null, bundleRevision: null, bundleCompositionMode: null, chooseNCount: null,
    bundlePriceMinor: null, chooseCount: null, shippingDiscountKind: null, shippingMethodScope: null,
    shippingPercentageBps: null, shippingAmountMinor: null, creditVersion: null, creditKind: null,
    creditPercentageBps: null, creditAmountMinor: null, creditExpiryKind: null, creditExpiryDays: null,
    loyaltyVersion: null, loyaltyAwardMode: null, loyaltyFixedPoints: null, loyaltyIncrementMinor: null,
    loyaltyPointsPerIncrement: null,
    giftItems: [{ rowId: crypto.randomUUID(), rowKind: "offer", offerId, bundleId: null, bundleRevision: null, quantity }],
    setPriceTargets: [], combinationItems: [], shippingMethods: [], tiers: [], caps: [],
  };
}
const platformPlan = () => ({
  planId: crypto.randomUUID(), planScope: "campaign_default", benefitId: null, mode: "platform",
  allocations: [{ allocationId: crypto.randomUUID(), partyType: "platform", partyId: null, shareBps: null }],
});
const sellerPlan = () => ({
  planId: crypto.randomUUID(), planScope: "campaign_default", benefitId: null, mode: "seller",
  allocations: [{ allocationId: crypto.randomUUID(), partyType: "seller", partyId: null, shareBps: null }],
});
const giftDocument = (benefitId, offerId, plan) => ({
  currency: "IRR", participationDeadline: deadline,
  benefits: [benefit({ benefitId, offerId })],
  fundingPlans: [plan], limits,
});

const createCampaign = async (headers, name) => {
  const creationId = crypto.randomUUID();
  const response = await call("POST", "/v1/admin/promotion-campaigns", headers, {
    name, effectiveFrom, effectiveTo, creationId,
  });
  return { campaignId: creationId, response };
};
const saveContract = (headers, campaignId, expectedRevision, name, document) =>
  call("PUT", `/v1/admin/promotion-campaigns/${campaignId}/contract`, headers, {
    expectedRevision, name, effectiveFrom, effectiveTo, market: "IR", document,
  });
const adminContract = (headers, campaignId) =>
  call("GET", `/v1/admin/promotion-campaigns/${campaignId}/contract`, headers);
const snapshotState = (response) => ({
  httpStatus: response.status,
  lifecycle: response.json && pick(response.json, "lifecycle"),
  campaignRevision: response.json && pick(response.json, "campaignRevision"),
  termsFingerprint: response.json && pick(response.json, "termsFingerprint"),
  referenceOfferId: response.json ? (pick(response.json, "giftItems") || [])[0]?.offerId : null,
});

const out = { at: new Date().toISOString(), steps: {} };

const adminRes = await call("GET", "/v1/admin/dev-context");
const ah = { "X-Tooba-Dev-Actor-User-Id": adminRes.json?.actorUserId };
const sellersRes = await call("GET", "/v1/seller/dev-contexts");
const sellers = sellersRes.json?.actors || [];
const s1 = sellers[0];
const sh1 = {
  "X-Tooba-Seller-Party-Id": s1.sellerPartyId,
  "X-Tooba-Dev-Actor-User-Id": s1.actorUserId,
  "X-Tooba-Market": "IR",
};
out.identities = {
  adminActorUserId: adminRes.json?.actorUserId,
  sellers: sellers.map((s) => ({ sellerPartyId: s.sellerPartyId, actorUserId: s.actorUserId, label: s.label })),
};

const offersRes = await call("POST", "/v1/seller/offers/query", sh1,
  { page: 1, pageSize: 20, search: null, sort: [], filters: [] });
const offerItems = pick(offersRes.json, "items") || [];
const giftOffer = offerItems.find((o) => (pick(o, "availableUnits") ?? 0) > 0) || offerItems[0];
const giftOfferId = giftOffer && (pick(giftOffer, "offerId") || pick(giftOffer, "id"));
out.giftOffer = { status: offersRes.status, offerId: giftOfferId, availableUnits: giftOffer && pick(giftOffer, "availableUnits") };
out.setGiftCapability = await call("POST", `/v1/seller/offers/${giftOfferId}/capability`, sh1,
  { saleCapable: true, giftCapable: true });

// ---- Lane 1: supplier-funded platform-owned gift ----
const supplierBenefitId = crypto.randomUUID();
const supplierCreate = await createCampaign(ah, "S11 RO Supplier Funded Gift");
const supplierCampaignId = supplierCreate.campaignId;
const supplierSave = await saveContract(ah, supplierCampaignId, 1, "S11 RO Supplier Funded Gift",
  giftDocument(supplierBenefitId, giftOfferId, sellerPlan()));
const supplierRevisionId = supplierSave.json && pick(supplierSave.json, "revisionId");
const supplierRevision = supplierSave.json && pick(supplierSave.json, "campaignRevision");
const supplierBaseline = snapshotState(await adminContract(ah, supplierCampaignId));
out.supplierLane = {
  setup: {
    createStatus: supplierCreate.response.status,
    saveStatus: supplierSave.status,
    campaignRevision: supplierRevision,
    revisionId: supplierRevisionId,
    body: supplierSave.status >= 400 ? supplierSave.bodyPreview : undefined,
  },
  baseline: supplierBaseline,
};

// Invalid reference Offer cannot attach.
const invalidSave = await saveContract(ah, supplierCampaignId, supplierRevision, "S11 RO Invalid Offer",
  giftDocument(crypto.randomUUID(), crypto.randomUUID(), sellerPlan()));
const supplierAfterInvalid = snapshotState(await adminContract(ah, supplierCampaignId));
out.invalidReferenceOffer = {
  saveStatus: invalidSave.status,
  bodyPreview: invalidSave.bodyPreview,
  unchanged: JSON.stringify(supplierAfterInvalid) === JSON.stringify(supplierBaseline),
  after: supplierAfterInvalid,
};

const supplierConfirm = await call("POST", `/v1/admin/promotion-campaigns/${supplierCampaignId}/contract/transitions`, ah, {
  expectedRevision: supplierRevision, revisionId: supplierRevisionId, nextStatus: "confirmed", reason: null,
});
const supplierReread = snapshotState(await adminContract(ah, supplierCampaignId));
out.supplierLane.confirm = {
  status: supplierConfirm.status,
  bodyPreview: supplierConfirm.status >= 400 ? supplierConfirm.bodyPreview : undefined,
};
out.supplierLane.adminReread = supplierReread;
out.supplierLane.matches = {
  httpStatusIs200: supplierReread.httpStatus === 200,
  confirmed: supplierReread.lifecycle === "confirmed",
  revisionIncremented: supplierReread.campaignRevision === (supplierRevision + 1),
  fingerprintPreserved: supplierReread.termsFingerprint === supplierBaseline.termsFingerprint,
  referenceOfferBound: supplierReread.referenceOfferId === giftOfferId,
};

// ---- Lane 2: marketplace-funded platform-owned gift (previous blocker) ----
const marketplaceBenefitId = crypto.randomUUID();
const marketplaceCreate = await createCampaign(ah, "S11 RO Marketplace Funded Gift");
const marketplaceCampaignId = marketplaceCreate.campaignId;
const marketplaceSave = await saveContract(ah, marketplaceCampaignId, 1, "S11 RO Marketplace Funded Gift",
  giftDocument(marketplaceBenefitId, giftOfferId, platformPlan()));
const marketplaceRevisionId = marketplaceSave.json && pick(marketplaceSave.json, "revisionId");
const marketplaceRevision = marketplaceSave.json && pick(marketplaceSave.json, "campaignRevision");
const marketplaceBaseline = snapshotState(await adminContract(ah, marketplaceCampaignId));
const marketplaceConfirm = await call("POST", `/v1/admin/promotion-campaigns/${marketplaceCampaignId}/contract/transitions`, ah, {
  expectedRevision: marketplaceRevision, revisionId: marketplaceRevisionId, nextStatus: "confirmed", reason: null,
});
const marketplaceReread = snapshotState(await adminContract(ah, marketplaceCampaignId));
out.marketplaceLane = {
  setup: {
    createStatus: marketplaceCreate.response.status,
    saveStatus: marketplaceSave.status,
    campaignRevision: marketplaceRevision,
    revisionId: marketplaceRevisionId,
    body: marketplaceSave.status >= 400 ? marketplaceSave.bodyPreview : undefined,
  },
  baseline: marketplaceBaseline,
  confirm: {
    status: marketplaceConfirm.status,
    bodyPreview: marketplaceConfirm.status >= 400 ? marketplaceConfirm.bodyPreview : undefined,
  },
  adminReread: marketplaceReread,
  matches: {
    httpStatusIs200: marketplaceReread.httpStatus === 200,
    confirmed: marketplaceReread.lifecycle === "confirmed",
    revisionIncremented: marketplaceReread.campaignRevision === (marketplaceRevision + 1),
    fingerprintPreserved: marketplaceReread.termsFingerprint === marketplaceBaseline.termsFingerprint,
    referenceOfferBound: marketplaceReread.referenceOfferId === giftOfferId,
  },
};

console.log(JSON.stringify(out, null, 2));
