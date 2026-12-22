// Authenticated DEV operational proof for S11: save, edit, seller consent, decline, exclude, gift valuation.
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
  return { status: response.status, json, text: json ? undefined : text.slice(0, 400) };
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
function findByCampaign(json, campaignId) {
  const items = pick(json, "rows") || pick(json, "items") || pick(json, "requests") || [];
  const list = Array.isArray(items) ? items : [];
  return list.find((item) => JSON.stringify(item).toLowerCase().includes(campaignId.toLowerCase()));
}

const now = Date.now();
const iso = (days) => new Date(now + days * 86400000).toISOString();
const effectiveFrom = iso(10);
const effectiveTo = iso(20);
const deadline = iso(5);

const admin = await call("GET", "/v1/admin/dev-context");
const ah = { "X-Tooba-Dev-Actor-User-Id": admin.json?.actorUserId };
const sellersRes = await call("GET", "/v1/seller/dev-contexts");
const sellers = sellersRes.json?.actors || [];
const s1 = sellers[0];
const s2 = sellers[1];
const sh1 = { "X-Tooba-Seller-Party-Id": s1.sellerPartyId, "X-Tooba-Dev-Actor-User-Id": s1.actorUserId };
const sh2 = { "X-Tooba-Seller-Party-Id": s2.sellerPartyId, "X-Tooba-Dev-Actor-User-Id": s2.actorUserId };

const out = {
  at: new Date().toISOString(),
  admin: { actorUserId: admin.json?.actorUserId, tenantId: admin.json?.tenantId },
  sellers: sellers.map((s) => ({ sellerPartyId: s.sellerPartyId, actorUserId: s.actorUserId, label: s.label })),
  steps: {},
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
const limits = {
  budgetMode: "limited", budgetCapMinor: 1000000, maxCampaignOrders: 100, maxUsesPerCustomer: 2,
  perCustomerPeriod: "campaign", maxMonetaryPerOrderMinor: 500000, claimPolicy: "auto", couponCode: null,
  funderLimits: [],
};
const pctBenefit = (benefitId, bps) => benefit({ benefitId, family: "percentage_off", percentageBps: bps });
const save = (campaignId, expectedRevision, name, document) =>
  call("PUT", `/v1/admin/promotion-campaigns/${campaignId}/contract`, ah, {
    expectedRevision, name, effectiveFrom, effectiveTo, market: "IR", document,
  });
const createCampaign = async (name) => {
  const creationId = crypto.randomUUID();
  const res = await call("POST", "/v1/admin/promotion-campaigns", ah, {
    name, effectiveFrom, effectiveTo, creationId,
  });
  return { creationId, res };
};

// ---- Campaign A: create, save, edit, confirm, seller accept + decline ----
const b1 = crypto.randomUUID();
const docA = (bps) => ({
  currency: "IRR", participationDeadline: deadline, benefits: [pctBenefit(b1, bps)],
  fundingPlans: [platformPlan()], limits,
});
const createA = await createCampaign("S11 Operational Proof A");
const campaignA = createA.creationId;
out.steps.createA = { status: createA.res.status, body: createA.res.json };
const saveA1 = await save(campaignA, 1, "S11 Operational Proof A", docA(1000));
const revA2 = pick(saveA1.json, "campaignRevision");
out.steps.saveA = { status: saveA1.status, campaignRevision: revA2, lifecycle: pick(saveA1.json, "lifecycle") };
const saveA2 = await save(campaignA, revA2, "S11 Operational Proof A edited", docA(1200));
const revA3 = pick(saveA2.json, "campaignRevision");
out.steps.editA = {
  status: saveA2.status, expectedRevision: revA2, campaignRevision: revA3,
  percentageBps: pick(saveA2.json, "percentageBps"),
};
const confirmA = await call("POST", `/v1/admin/promotion-campaigns/${campaignA}/contract/transitions`, ah, {
  expectedRevision: revA3, revisionId: pick(saveA2.json, "revisionId"), nextStatus: "confirmed", reason: null,
});
const revA4 = pick(confirmA.json, "campaignRevision");
out.steps.confirmA = { status: confirmA.status, expectedRevision: revA3, campaignRevision: revA4, body: confirmA.json };
out.steps.participationA = await call("GET", `/v1/admin/promotion-campaigns/${campaignA}/participation`, ah);

const listInbox = (headers) => call("GET", "/v1/seller/promotion-participation-requests?page=1&pageSize=20", headers);
const inbox1 = await listInbox(sh1);
const inbox2 = await listInbox(sh2);
const req1 = findByCampaign(inbox1.json, campaignA);
const req2 = findByCampaign(inbox2.json, campaignA);
const req1Id = req1 && (pick(req1, "requestId") || pick(req1, "id"));
const req2Id = req2 && (pick(req2, "requestId") || pick(req2, "id"));
out.steps.inboxA = {
  seller1RequestId: req1Id, seller1Status: req1 && pick(req1, "status"),
  seller2RequestId: req2Id, seller2Status: req2 && pick(req2, "status"),
  seller1CampaignRevision: req1 && pick(req1, "campaignRevision"),
};
out.steps.letterA = req1Id ? await call("GET", `/v1/seller/promotion-participation-requests/${req1Id}`, sh1) : { skipped: true };
out.steps.acceptA = req1Id
  ? await call("POST", `/v1/seller/promotion-participation-requests/${req1Id}/accept`, sh1)
  : { skipped: true };
out.steps.declineA = req2Id
  ? await call("POST", `/v1/seller/promotion-participation-requests/${req2Id}/decline`, sh2)
  : { skipped: true };
out.steps.statusAfterResponseA = {
  seller1: req1Id ? await call("GET", `/v1/seller/promotion-participation-requests/${req1Id}`, sh1) : null,
  seller2: req2Id ? await call("GET", `/v1/seller/promotion-participation-requests/${req2Id}`, sh2) : null,
};

// ---- Campaign B: confirm then admin exclude a pending request ----
const bB = crypto.randomUUID();
const createB = await createCampaign("S11 Operational Proof B");
const campaignB = createB.creationId;
const saveB = await save(campaignB, 1, "S11 Operational Proof B", {
  currency: "IRR", participationDeadline: deadline, benefits: [pctBenefit(bB, 1500)],
  fundingPlans: [platformPlan()], limits,
});
const revB2 = pick(saveB.json, "campaignRevision");
const confirmB = await call("POST", `/v1/admin/promotion-campaigns/${campaignB}/contract/transitions`, ah, {
  expectedRevision: revB2, revisionId: pick(saveB.json, "revisionId"), nextStatus: "confirmed", reason: null,
});
out.steps.confirmB = { createStatus: createB.res.status, saveStatus: saveB.status, confirmStatus: confirmB.status };
const inbox2B = await listInbox(sh2);
const reqB2 = findByCampaign(inbox2B.json, campaignB);
const reqB2Id = reqB2 && (pick(reqB2, "requestId") || pick(reqB2, "id"));
const partB = confirmB.status < 400
  ? await call("GET", `/v1/admin/promotion-campaigns/${campaignB}/participation`, ah)
  : null;
const revB = (partB && pick(partB.json, "confirmedRevision"))
  || (reqB2 && pick(reqB2, "campaignRevision")) || 1;
out.steps.excludeB = reqB2Id
  ? await call("POST", `/v1/admin/promotion-campaigns/${campaignB}/participation/exclude`, ah, {
      campaignRevision: revB, sellerPartyId: s2.sellerPartyId,
    })
  : { skipped: true, seller2Found: !!reqB2 };
out.steps.letterAfterExcludeB = reqB2Id
  ? await call("GET", `/v1/seller/promotion-participation-requests/${reqB2Id}`, sh2)
  : { skipped: true };

// ---- Campaign C: gift benefit + pending vendor valuation + marketplace approval ----
const offers1 = await call("POST", "/v1/seller/offers/query", sh1,
  { page: 1, pageSize: 20, search: null, sort: [], filters: [] });
const offerItems = pick(offers1.json, "items") || [];
const giftOffer = offerItems.find((o) => (pick(o, "availableUnits") ?? 0) > 0) || offerItems[0];
const giftOfferId = giftOffer && (pick(giftOffer, "offerId") || pick(giftOffer, "id"));
out.steps.giftOffer = { status: offers1.status, offerId: giftOfferId, availableUnits: giftOffer && pick(giftOffer, "availableUnits") };
out.steps.setGiftCapability = giftOfferId
  ? await call("POST", `/v1/seller/offers/${giftOfferId}/capability`, sh1, { saleCapable: true, giftCapable: true })
  : { skipped: true };

const bC = crypto.randomUUID();
const rowC = crypto.randomUUID();
const valuationC = crypto.randomUUID();
const creationC = crypto.randomUUID();
const createC = await call("POST", "/v1/admin/promotion-campaigns", ah, {
  name: "S11 Operational Proof Gift", effectiveFrom, effectiveTo, creationId: creationC,
});
const campaignC = creationC;
const saveC = await save(campaignC, 1, "S11 Operational Proof Gift", {
  currency: "IRR", participationDeadline: deadline,
  benefits: [benefit({
    benefitId: bC, family: "gift_product",
    giftItems: [{ rowId: rowC, rowKind: "offer", offerId: giftOfferId, bundleId: null, bundleRevision: null, quantity: 1 }],
    giftValuations: [{
      valuationId: valuationC, benefitId: bC, giftItemId: rowC, tierGiftId: null, status: "pending_supplier",
      authority: null, authorityPartyId: null, valuationBasis: null, amountMinor: null, currency: null,
      validityDays: null, agreementRef: null, approvedAt: null, approvedByPartyId: null,
    }],
  })],
  fundingPlans: [platformPlan()], limits,
});
const revC = pick(saveC.json, "campaignRevision");
const revisionIdC = pick(saveC.json, "revisionId");
const benefitsC = pick(saveC.json, "benefits") || [];
const savedGift = benefitsC.find((x) => x.family === "gift_product");
const savedBenefitC = savedGift ? savedGift.benefitId : bC;
const savedValuations = savedGift ? (savedGift.giftValuations || []) : [];
const savedValuationC = savedValuations[0] ? savedValuations[0].valuationId : valuationC;
out.steps.saveGiftC = {
  createStatus: createC.status, createBody: createC.status >= 400 ? createC.json : undefined,
  status: saveC.status, campaignRevision: revC, revisionId: revisionIdC,
  savedBenefitId: savedBenefitC, savedValuationId: savedValuationC,
  body: saveC.status >= 400 ? saveC.json : undefined,
};
out.steps.approveValuationC = saveC.status < 400
  ? await call("POST", `/v1/admin/promotion-campaigns/${campaignC}/contract/valuations/${savedValuationC}/approval`, ah, {
      expectedRevision: revC, revisionId: revisionIdC, benefitId: savedBenefitC,
      authority: "marketplace", basis: "per_unit", amountMinor: 45000, currency: "IRR",
      validityDays: 30, agreementRef: "S11-DEV-PROOF",
    })
  : { skipped: true };
out.steps.valuationAfterC = saveC.status < 400
  ? await call("GET", `/v1/admin/promotion-campaigns/${campaignC}/contract`, ah)
  : { skipped: true };

console.log(JSON.stringify(out, null, 2));
