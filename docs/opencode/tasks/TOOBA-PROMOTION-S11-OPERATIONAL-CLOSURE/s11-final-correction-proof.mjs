// Authenticated DEV proof for the S11 final correction valuation lanes.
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
const last = (obj, key) => { const all = findAll(obj, key); return all[all.length - 1]; };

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

function benefit(fields) {
  return {
    benefitId: fields.benefitId, form: "single", family: fields.family, tierBasis: null, tierMode: null,
    quantityPrecision: null, receiptMode: "once", repeatStep: null, repeatCap: null,
    percentageBps: fields.percentageBps ?? null, amountMinor: null, fixedMode: null, setPriceVariant: null,
    bundleId: null, bundleRevision: null, bundleCompositionMode: null, chooseNCount: null,
    bundlePriceMinor: null, chooseCount: null, shippingDiscountKind: null, shippingMethodScope: null,
    shippingPercentageBps: null, shippingAmountMinor: null, creditVersion: null, creditKind: null,
    creditPercentageBps: null, creditAmountMinor: null, creditExpiryKind: null, creditExpiryDays: null,
    loyaltyVersion: null, loyaltyAwardMode: null, loyaltyFixedPoints: null, loyaltyIncrementMinor: null,
    loyaltyPointsPerIncrement: null,
    giftItems: fields.giftItems ?? [], setPriceTargets: [], combinationItems: [], shippingMethods: [],
    tiers: [], caps: [], giftValuations: fields.giftValuations ?? [],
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
const pendingValuation = (valuationId, benefitId, rowId) => ({
  valuationId, benefitId, giftItemId: rowId, tierGiftId: null, status: "pending_supplier",
  authority: null, authorityPartyId: null, valuationBasis: null, amountMinor: null, currency: null,
  validityDays: null, agreementRef: null, approvedAt: null, approvedByPartyId: null,
});
const giftDocument = (benefitId, rowId, valuationId, offerId, plan) => ({
  currency: "IRR", participationDeadline: deadline,
  benefits: [benefit({
    benefitId, family: "gift_product",
    giftItems: [{ rowId, rowKind: "offer", offerId, bundleId: null, bundleRevision: null, quantity: 1 }],
    giftValuations: [pendingValuation(valuationId, benefitId, rowId)],
  })],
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
const valuationView = (contract) => {
  const benefit = pick(contract, "benefits");
  const valuation = benefit && (pick(benefit, "giftValuations") || [])[0];
  return {
    status: valuation && valuation.status,
    authority: valuation && valuation.authority,
    authorityPartyId: valuation && valuation.authorityPartyId,
    approvedByPartyId: valuation && valuation.approvedByPartyId,
    amountMinor: valuation && valuation.amountMinor,
    valuationBasis: valuation && (valuation.valuationBasis ?? valuation.basis),
    currency: valuation && valuation.currency,
    validityDays: valuation && valuation.validityDays,
    agreementRef: valuation && valuation.agreementRef,
  };
};
const snapshotState = (response) => ({
  httpStatus: response.status,
  campaignRevision: response.json && pick(response.json, "campaignRevision"),
  termsFingerprint: response.json && pick(response.json, "termsFingerprint"),
  valuation: response.json ? valuationView(response.json) : null,
});
const approvalPath = (campaignId, valuationId) =>
  `/v1/seller/promotion-campaigns/${campaignId}/contract/valuations/${valuationId}/approval`;
const adminApprovalPath = (campaignId, valuationId) =>
  `/v1/admin/promotion-campaigns/${campaignId}/contract/valuations/${valuationId}/approval`;

const out = { at: new Date().toISOString(), steps: {} };

const adminRes = await call("GET", "/v1/admin/dev-context");
const ah = { "X-Tooba-Dev-Actor-User-Id": adminRes.json?.actorUserId };
const sellersRes = await call("GET", "/v1/seller/dev-contexts");
const sellers = sellersRes.json?.actors || [];
const s1 = sellers[0];
const s2 = sellers[1];
const sh1 = {
  "X-Tooba-Seller-Party-Id": s1.sellerPartyId,
  "X-Tooba-Dev-Actor-User-Id": s1.actorUserId,
  "X-Tooba-Market": "IR",
};
const sh2 = {
  "X-Tooba-Seller-Party-Id": s2.sellerPartyId,
  "X-Tooba-Dev-Actor-User-Id": s2.actorUserId,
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

// ---- Lane 2: supplier-funded platform-owned gift, approved by its real supplier ----
const supplierBenefitId = crypto.randomUUID();
const supplierRowId = crypto.randomUUID();
const supplierValuationId = crypto.randomUUID();
const supplierCreate = await createCampaign(ah, "S11 FC Supplier Funded Gift");
const supplierCampaignId = supplierCreate.campaignId;
const supplierSave = await saveContract(ah, supplierCampaignId, 1, "S11 FC Supplier Funded Gift",
  giftDocument(supplierBenefitId, supplierRowId, supplierValuationId, giftOfferId, sellerPlan()));
const supplierRevisionId = supplierSave.json && pick(supplierSave.json, "revisionId");
const supplierRevision = supplierSave.json && pick(supplierSave.json, "campaignRevision");
const supplierSavedBenefit = supplierSave.json && (pick(supplierSave.json, "benefits") || [])[0];
const supplierSavedValuation = supplierSavedBenefit && (supplierSavedBenefit.giftValuations || [])[0];
const supplierBenefit = supplierSavedBenefit && supplierSavedBenefit.benefitId || supplierBenefitId;
const supplierValuation = supplierSavedValuation && supplierSavedValuation.valuationId || supplierValuationId;
out.lane2Setup = {
  create: { status: supplierCreate.response.status, body: supplierCreate.response.status >= 400 ? supplierCreate.response.bodyPreview : undefined },
  save: {
    status: supplierSave.status,
    campaignRevision: supplierRevision,
    revisionId: supplierRevisionId,
    savedBenefitId: supplierBenefit,
    savedValuationId: supplierValuation,
    body: supplierSave.status >= 400 ? supplierSave.bodyPreview : undefined,
  },
};
const baseRequest = {
  expectedRevision: supplierRevision,
  revisionId: supplierRevisionId,
  benefitId: supplierBenefit,
  authority: "supplier",
  basis: "per_unit",
  amountMinor: 45000,
  currency: "IRR",
  validityDays: 30,
  agreementRef: "S11-FC-PROOF",
};
const adminBaseline = snapshotState(await adminContract(ah, supplierCampaignId));
out.lane2Baseline = adminBaseline;

// Lane 3 negatives: wrong supplier, wrong gift/benefit, stale revision, wrong authority.
const negative = async (name, headers, path, valuationId, body) => {
  const response = await call("POST", path, headers, body);
  const after = snapshotState(await adminContract(ah, supplierCampaignId));
  return {
    response: {
      status: response.status,
      bodyLength: response.bodyLength,
      bodyPreview: response.bodyPreview,
    },
    unchanged: JSON.stringify(after) === JSON.stringify(adminBaseline),
    after,
  };
};
out.lane3DifferentSupplier = await negative("different-supplier", sh2,
  approvalPath(supplierCampaignId, supplierValuation), supplierValuation, baseRequest);
out.lane3WrongValuationGift = await negative("wrong-gift-valuation", sh1,
  approvalPath(supplierCampaignId, crypto.randomUUID()), crypto.randomUUID(), baseRequest);
out.lane3WrongBenefit = await negative("wrong-benefit", sh1,
  approvalPath(supplierCampaignId, supplierValuation), supplierValuation,
  { ...baseRequest, benefitId: crypto.randomUUID() });
out.lane3StaleRevision = await negative("stale-revision", sh1,
  approvalPath(supplierCampaignId, supplierValuation), supplierValuation,
  { ...baseRequest, expectedRevision: Math.max(0, (supplierRevision || 1) - 1) });
out.lane3WrongFundingAuthority = await negative("wrong-funding-authority", sh1,
  approvalPath(supplierCampaignId, supplierValuation), supplierValuation,
  { ...baseRequest, authority: "marketplace" });

// Lane 2 positive: actual supplier approval returns 204 no body, admin reread matches.
const supplierApproval = await call("POST", approvalPath(supplierCampaignId, supplierValuation), sh1, baseRequest);
out.lane2Approval = {
  status: supplierApproval.status,
  bodyLength: supplierApproval.bodyLength,
  bodyPreview: supplierApproval.bodyPreview,
  contentType: supplierApproval.contentType,
  exposesContractText: /contract|campaign|gift|valuation|benefit/i.test(supplierApproval.bodyPreview || ""),
};
const supplierReread = snapshotState(await adminContract(ah, supplierCampaignId));
out.lane2AdminReread = supplierReread;
out.lane2AdminRereadMatches = {
  httpStatusIs200: supplierReread.httpStatus === 200,
  revisionIncremented: supplierReread.campaignRevision === (supplierRevision + 1),
  valued: supplierReread.valuation?.status === "valued",
  supplierAuthority: supplierReread.valuation?.authority === "supplier",
  authorityPartyIsSupplier: supplierReread.valuation?.authorityPartyId === s1.sellerPartyId,
  approvedByIsSupplier: supplierReread.valuation?.approvedByPartyId === s1.sellerPartyId,
  amountMatches: supplierReread.valuation?.amountMinor === 45000,
  currencyMatches: supplierReread.valuation?.currency === "IRR",
};

// ---- Lane 1 blocker probe: marketplace-funded pending gift needs a real operator Party ----
const marketplaceBenefitId = crypto.randomUUID();
const marketplaceRowId = crypto.randomUUID();
const marketplaceValuationId = crypto.randomUUID();
const marketplaceCreate = await createCampaign(ah, "S11 FC Marketplace Funded Gift");
const marketplaceCampaignId = marketplaceCreate.campaignId;
const marketplaceSave = await saveContract(ah, marketplaceCampaignId, 1, "S11 FC Marketplace Funded Gift",
  giftDocument(marketplaceBenefitId, marketplaceRowId, marketplaceValuationId, giftOfferId, platformPlan()));
const marketplaceRevisionId = marketplaceSave.json && pick(marketplaceSave.json, "revisionId");
const marketplaceRevision = marketplaceSave.json && pick(marketplaceSave.json, "campaignRevision");
const marketplaceSavedBenefit = marketplaceSave.json && (pick(marketplaceSave.json, "benefits") || [])[0];
const marketplaceSavedValuation = marketplaceSavedBenefit && (marketplaceSavedBenefit.giftValuations || [])[0];
const marketplaceBenefit = marketplaceSavedBenefit && marketplaceSavedBenefit.benefitId || marketplaceBenefitId;
const marketplaceValuation = marketplaceSavedValuation && marketplaceSavedValuation.valuationId || marketplaceValuationId;
const marketplaceBaseline = snapshotState(await adminContract(ah, marketplaceCampaignId));
const marketplaceApproval = await call("POST",
  adminApprovalPath(marketplaceCampaignId, marketplaceValuation), ah, {
    expectedRevision: marketplaceRevision,
    revisionId: marketplaceRevisionId,
    benefitId: marketplaceBenefit,
    authority: "marketplace",
    basis: "per_unit",
    amountMinor: 45000,
    currency: "IRR",
    validityDays: 30,
    agreementRef: "S11-FC-MARKETPLACE",
  });
const marketplaceAfter = snapshotState(await adminContract(ah, marketplaceCampaignId));
out.lane1Marketplace = {
  setup: {
    createStatus: marketplaceCreate.response.status,
    saveStatus: marketplaceSave.status,
    campaignRevision: marketplaceRevision,
    savedValuationId: marketplaceValuation,
  },
  blocker:
    "No real unambiguous Marketplace operator Party binding exists in existing DEV; " +
    "admin-actor@tooba.local has no user_party_link or membership and no operator Party exists. " +
    "Per architect correction, no UserId substitution or invented Party was created.",
  attempt: {
    status: marketplaceApproval.status,
    bodyLength: marketplaceApproval.bodyLength,
    bodyPreview: marketplaceApproval.bodyPreview,
  },
  unchanged: JSON.stringify(marketplaceAfter) === JSON.stringify(marketplaceBaseline),
  adminReread: marketplaceAfter,
};

console.log(JSON.stringify(out, null, 2));
