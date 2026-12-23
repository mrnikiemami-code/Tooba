// Authenticated DEV proof for the S11 final architect correction (2026-12-23):
// - marketplace-funded, supplier-funded and joint-funded gifts bind an authorized reference Offer
// - supplier-funded bundle gifts require the reference Offer to be a real member of the bundle revision
// - unauthorized party reference Offer selection is rejected without mutating the draft
// - confirmed commitments keep the frozen unit price after the Offer price changes
// Uses only existing DEV identities; never creates or links a Party and never runs a migration.
const base = process.env.TOOBA_HOST || "http://127.0.0.1:5088";
const ADMIN_BASE = "/v1/admin/promotion-campaigns";
const SELLER_BASE = "/v1/seller/promotion-campaigns";
const KNOWN_OFFER_ID = "01a22980-b071-7000-a315-903982365a35";
const OUTSIDER_VARIANT_ID = "01a229eb-1832-7000-820f-21fe560d7f94";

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
const uuid = () => crypto.randomUUID();
const is2xx = (status) => status >= 200 && status < 300;
const is4xx = (status) => status >= 400 && status < 500;
const offerIdOf = (item) => item?.offerId ?? item?.id ?? pick(item, "offerId") ?? pick(item, "id");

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

const failures = [];
const check = (label, ok, detail) => {
  if (!ok) failures.push({ label, detail: detail === undefined ? null : detail });
};
const shortId = () => uuid().slice(0, 8);

function giftBenefit({ benefitId, family, rows }) {
  return {
    benefitId, form: "single", family, tierBasis: null, tierMode: null,
    quantityPrecision: null, receiptMode: "once", repeatStep: null, repeatCap: null,
    percentageBps: null, amountMinor: null, fixedMode: null, setPriceVariant: null,
    bundleId: null, bundleRevision: null, bundleCompositionMode: null, chooseNCount: null,
    bundlePriceMinor: null, chooseCount: null, shippingDiscountKind: null, shippingMethodScope: null,
    shippingPercentageBps: null, shippingAmountMinor: null, creditVersion: null, creditKind: null,
    creditPercentageBps: null, creditAmountMinor: null, creditExpiryKind: null, creditExpiryDays: null,
    loyaltyVersion: null, loyaltyAwardMode: null, loyaltyFixedPoints: null, loyaltyIncrementMinor: null,
    loyaltyPointsPerIncrement: null,
    giftItems: rows,
    setPriceTargets: [], combinationItems: [], shippingMethods: [], tiers: [], caps: [],
  };
}
const offerRow = (offerId, quantity = 1) => ({
  rowId: uuid(), rowKind: "offer", offerId, bundleId: null, bundleRevision: null, quantity,
});
const bundleRow = (offerId, bundleId, bundleRevision = 1, quantity = 1) => ({
  rowId: uuid(), rowKind: "bundle", offerId, bundleId, bundleRevision, quantity,
});
const platformPlan = () => ({
  planId: uuid(), planScope: "campaign_default", benefitId: null, mode: "platform",
  allocations: [{ allocationId: uuid(), partyType: "platform", partyId: null, shareBps: null }],
});
const sellerPlan = () => ({
  planId: uuid(), planScope: "campaign_default", benefitId: null, mode: "seller",
  allocations: [{ allocationId: uuid(), partyType: "seller", partyId: null, shareBps: null }],
});
const jointPlan = (platformBps = 4000, sellerBps = 6000) => ({
  planId: uuid(), planScope: "campaign_default", benefitId: null, mode: "shared",
  allocations: [
    { allocationId: uuid(), partyType: "platform", partyId: null, shareBps: platformBps },
    { allocationId: uuid(), partyType: "seller", partyId: null, shareBps: sellerBps },
  ],
});
const giftDocument = (benefitId, family, rows, plan) => ({
  currency: "IRR", participationDeadline: deadline,
  benefits: [giftBenefit({ benefitId, family, rows })],
  fundingPlans: [plan], limits,
});

const createCampaign = async (pathBase, headers, name) => {
  const creationId = uuid();
  const response = await call("POST", pathBase, headers, {
    name, effectiveFrom, effectiveTo, creationId,
  });
  return { campaignId: creationId, response };
};
const saveContract = (pathBase, headers, campaignId, expectedRevision, name, document) =>
  call("PUT", `${pathBase}/${campaignId}/contract`, headers, {
    expectedRevision, name, effectiveFrom, effectiveTo, market: "IR", document,
  });
const readContract = (pathBase, headers, campaignId) =>
  call("GET", `${pathBase}/${campaignId}/contract`, headers);
const transition = (pathBase, headers, campaignId, expectedRevision, revisionId, nextStatus) =>
  call("POST", `${pathBase}/${campaignId}/contract/transitions`, headers, {
    expectedRevision, revisionId, nextStatus, reason: null,
  });
const snapshotState = (response) => {
  const items = response.json ? (pick(response.json, "giftItems") || []) : [];
  return {
    httpStatus: response.status,
    lifecycle: response.json ? pick(response.json, "lifecycle") : null,
    campaignRevision: response.json ? pick(response.json, "campaignRevision") : null,
    termsFingerprint: response.json ? pick(response.json, "termsFingerprint") : null,
    referenceOfferId: items[0]?.offerId ?? null,
    bundleId: items[0]?.bundleId ?? null,
  };
};
const sameSnapshot = (a, b) => JSON.stringify(a) === JSON.stringify(b);

async function runPositiveLane({ label, pathBase, headers, name, family, rows, plan, expectedReferenceOfferId, expectedBundleId = null }) {
  const effectiveName = `${name} ${shortId()}`;
  const benefitId = uuid();
  const create = await createCampaign(pathBase, headers, effectiveName);
  const campaignId = create.campaignId;
  check(`${label} create accepted`, is2xx(create.response.status), { status: create.response.status, body: create.response.bodyPreview });
  const save = await saveContract(pathBase, headers, campaignId, 1, effectiveName, giftDocument(benefitId, family, rows, plan));
  const saveOk = is2xx(save.status);
  const revisionId = save.json ? pick(save.json, "revisionId") : null;
  const revision = save.json ? pick(save.json, "campaignRevision") : null;
  const baseline = snapshotState(await readContract(pathBase, headers, campaignId));
  const lane = {
    name: effectiveName,
    ids: { campaignId, benefitId, revisionId, campaignRevision: revision },
    setup: {
      createStatus: create.response.status,
      saveStatus: save.status,
      revisionId, campaignRevision: revision,
      body: saveOk ? undefined : save.bodyPreview,
    },
    baseline,
  };
  check(`${label} save accepted`, saveOk, { status: save.status, body: save.bodyPreview });
  if (!saveOk || !revisionId || revision == null) {
    lane.skippedConfirm = true;
    return lane;
  }
  const confirm = await transition(pathBase, headers, campaignId, revision, revisionId, "confirmed");
  const reread = snapshotState(await readContract(pathBase, headers, campaignId));
  lane.confirm = { status: confirm.status, bodyPreview: is2xx(confirm.status) ? undefined : confirm.bodyPreview };
  lane.reread = reread;
  lane.matches = {
    httpStatusIs200: reread.httpStatus === 200,
    confirmed: reread.lifecycle === "confirmed",
    revisionIncremented: reread.campaignRevision === revision + 1,
    fingerprintPreserved: reread.termsFingerprint === baseline.termsFingerprint,
    referenceOfferBound: reread.referenceOfferId === expectedReferenceOfferId,
    bundleBound: expectedBundleId == null ? undefined : reread.bundleId === expectedBundleId,
  };
  check(`${label} confirm accepted`, is2xx(confirm.status), { status: confirm.status, body: confirm.bodyPreview });
  check(`${label} reread 200`, reread.httpStatus === 200, reread);
  check(`${label} confirmed`, reread.lifecycle === "confirmed", reread);
  check(`${label} revision incremented`, reread.campaignRevision === revision + 1, { before: revision, after: reread.campaignRevision });
  check(`${label} fingerprint preserved`, reread.termsFingerprint === baseline.termsFingerprint, { baseline: baseline.termsFingerprint, reread: reread.termsFingerprint });
  check(`${label} reference offer bound`, reread.referenceOfferId === expectedReferenceOfferId, { expected: expectedReferenceOfferId, actual: reread.referenceOfferId });
  if (expectedBundleId != null)
    check(`${label} bundle bound`, reread.bundleId === expectedBundleId, { expected: expectedBundleId, actual: reread.bundleId });
  return lane;
}

async function runRejectedSave({ label, pathBase, headers, name, family, rows, plan }) {
  const effectiveName = `${name} ${shortId()}`;
  const benefitId = uuid();
  const create = await createCampaign(pathBase, headers, effectiveName);
  const campaignId = create.campaignId;
  check(`${label} campaign created`, is2xx(create.response.status), { status: create.response.status, body: create.response.bodyPreview });
  const baseline = snapshotState(await readContract(pathBase, headers, campaignId));
  check(`${label} initial read 200`, baseline.httpStatus === 200, baseline);
  const save = await saveContract(pathBase, headers, campaignId, 1, effectiveName, giftDocument(benefitId, family, rows, plan));
  const after = snapshotState(await readContract(pathBase, headers, campaignId));
  const unchanged = sameSnapshot(after, baseline);
  check(`${label} rejected`, is4xx(save.status), { status: save.status, body: save.bodyPreview });
  check(`${label} draft unchanged`, unchanged, { baseline, after });
  return {
    name: effectiveName,
    ids: { campaignId, benefitId },
    createStatus: create.response.status,
    baseline,
    saveStatus: save.status,
    bodyPreview: save.bodyPreview,
    after,
    rejected: is4xx(save.status),
    unchanged,
  };
}

const out = { at: new Date().toISOString(), steps: {} };

// ---- identities and DEV facts ----
const adminRes = await call("GET", "/v1/admin/dev-context");
const ah = { "X-Tooba-Dev-Actor-User-Id": adminRes.json?.actorUserId };
const sellersRes = await call("GET", "/v1/seller/dev-contexts");
const sellers = sellersRes.json?.actors || [];
const sellerHeaders = (seller) => ({
  "X-Tooba-Seller-Party-Id": seller.sellerPartyId,
  "X-Tooba-Dev-Actor-User-Id": seller.actorUserId,
  "X-Tooba-Market": "IR",
});
const sellerQueries = [];
for (const seller of sellers) {
  const headers = sellerHeaders(seller);
  const res = await call("POST", "/v1/seller/offers/query", headers,
    { page: 1, pageSize: 20, search: null, sort: [], filters: [] });
  const items = res.json?.items ?? pick(res.json, "items") ?? [];
  sellerQueries.push({ seller, headers, res, items });
}
let s1Index = sellerQueries.findIndex((q) => q.items.some((o) => offerIdOf(o) === KNOWN_OFFER_ID));
if (s1Index < 0) s1Index = sellerQueries.findIndex((q) => q.items.length > 0);
if (s1Index < 0) s1Index = 0;
const s1Query = sellerQueries[s1Index];
const s1 = s1Query?.seller;
const sh1 = s1Query?.headers;
const s2Query = sellerQueries.find((q) => q?.seller?.sellerPartyId !== s1?.sellerPartyId);
const s2 = s2Query?.seller;
const sh2 = s2Query?.headers;
out.identities = {
  adminStatus: adminRes.status,
  adminActorUserId: adminRes.json?.actorUserId,
  sellers: sellers.map((s) => ({ sellerPartyId: s.sellerPartyId, actorUserId: s.actorUserId, label: s.label })),
  seller1: s1 ? { sellerPartyId: s1.sellerPartyId, actorUserId: s1.actorUserId, label: s1.label } : null,
  seller2: s2 ? { sellerPartyId: s2.sellerPartyId, actorUserId: s2.actorUserId, label: s2.label } : null,
  sellerOfferQueryStatuses: sellerQueries.map((q) => ({ sellerPartyId: q.seller.sellerPartyId, status: q.res.status, itemCount: q.items.length })),
};
check("admin dev context available", is2xx(adminRes.status) && !!adminRes.json?.actorUserId, out.identities);
check("seller 1 available", !!s1?.sellerPartyId, out.identities);
check("seller 2 available", !!s2?.sellerPartyId, out.identities);

// ---- Offer A (valid gift Offer already owned by seller 1) ----
const giftOfferRow = s1Query?.items.find((o) => offerIdOf(o) === KNOWN_OFFER_ID)
  || s1Query?.items.find((o) => (o.availableUnits ?? pick(o, "availableUnits") ?? 0) > 0)
  || s1Query?.items[0];
const giftOfferId = offerIdOf(giftOfferRow);
out.offerA = {
  offerId: giftOfferId ?? null,
  queryStatus: s1Query?.res?.status ?? null,
  item: giftOfferRow ? {
    offerId: offerIdOf(giftOfferRow),
    productTitle: giftOfferRow.productTitle ?? pick(giftOfferRow, "productTitle"),
    sellerDisplayName: giftOfferRow.sellerDisplayName ?? pick(giftOfferRow, "sellerDisplayName"),
    status: giftOfferRow.status ?? pick(giftOfferRow, "status"),
    channel: giftOfferRow.channel ?? pick(giftOfferRow, "channel"),
    amount: giftOfferRow.amount ?? pick(giftOfferRow, "amount"),
    currency: giftOfferRow.currency ?? pick(giftOfferRow, "currency"),
    availableUnits: giftOfferRow.availableUnits ?? pick(giftOfferRow, "availableUnits"),
    giftCapable: giftOfferRow.giftCapable ?? pick(giftOfferRow, "giftCapable"),
  } : null,
};
check("offer A resolved", !!giftOfferId, out.offerA);
if (giftOfferId) {
  const cap = await call("POST", `/v1/seller/offers/${giftOfferId}/capability`, sh1, { saleCapable: true, giftCapable: true });
  const detail = await call("GET", `/v1/seller/offers/${giftOfferId}`, sh1);
  const d = detail.json;
  out.offerA.capabilityStatus = cap.status;
  out.offerA.detailStatus = detail.status;
  out.offerA.detail = d ? {
    offerId: d.offerId, sellerPartyId: d.sellerPartyId, productTitle: d.productTitle,
    sellerDisplayName: d.sellerDisplayName, status: d.status, channel: d.channel,
    amount: d.amount, currency: d.currency, giftCapable: d.giftCapable,
    availableUnits: d.availableUnits, offerRevision: d.offerRevision, priceRevision: d.priceRevision,
  } : null;
  check("offer A gift capability", is2xx(cap.status) && d?.giftCapable === true, { status: cap.status, body: cap.bodyPreview, giftCapable: d?.giftCapable });
  check("offer A active gift price", d?.status === "Active" && d?.amount > 0 && d?.currency === "IRR", out.offerA.detail);
}

// ---- Offer X: dedicated supplier-funded reference Offer owned by seller 1 (separate from Offer A) ----
let offerXId = null;
out.offerX = { createStatus: null, offerId: null };
if (giftOfferId) {
  const existingX = (s1Query?.items || []).find((o) =>
    offerIdOf(o) !== giftOfferId
    && (o.status ?? pick(o, "status")) === "Active"
    && (o.giftCapable ?? pick(o, "giftCapable")) === true);
  if (existingX) {
    offerXId = offerIdOf(existingX);
    out.offerX = { source: "existing-active-offer", createStatus: 200, offerId: offerXId };
  } else {
    const sellerSku = `S11-X-${uuid().replaceAll("-", "").slice(0, 10).toUpperCase()}`;
    const createX = await call("POST", "/v1/seller/offers", sh1, {
      catalogVariantId: OUTSIDER_VARIANT_ID, sellerSku, status: "Active", returnPolicyChoice: "Default",
      requestId: uuid(), channel: "Marketplace",
    });
    offerXId = createX.json ? offerIdOf(createX.json) : null;
    out.offerX = {
      source: "created", createStatus: createX.status, offerId: offerXId, sellerSku,
      bodyPreview: is2xx(createX.status) ? undefined : createX.bodyPreview,
    };
    check("offer X created", is2xx(createX.status) && !!offerXId, out.offerX);
    if (offerXId) {
      const initialPrice = await call("POST", `/v1/seller/offers/${offerXId}/price`, sh1, {
        amount: 500000, currency: "IRR", market: "IR", expectedVersion: "absent", operationId: uuid(),
      });
      out.offerX.initialPriceStatus = initialPrice.status;
      out.offerX.initialPriceBody = is2xx(initialPrice.status) ? undefined : initialPrice.bodyPreview;
      check("offer X initial price accepted", is2xx(initialPrice.status), out.offerX);
    }
  }
  if (offerXId) {
    const capX = await call("POST", `/v1/seller/offers/${offerXId}/capability`, sh1, { saleCapable: true, giftCapable: true });
    const detailX = await call("GET", `/v1/seller/offers/${offerXId}`, sh1);
    const d = detailX.json;
    out.offerX.capabilityStatus = capX.status;
    out.offerX.detailStatus = detailX.status;
    out.offerX.initialDetail = d ? {
      offerId: d.offerId, sellerPartyId: d.sellerPartyId, productTitle: d.productTitle,
      status: d.status, channel: d.channel, giftCapable: d.giftCapable,
      amount: d.amount, currency: d.currency, offerRevision: d.offerRevision,
      priceRevision: d.priceRevision, revisions: d.revisions ?? null, prices: d.prices ?? null,
    } : null;
    check("offer X capability", is2xx(capX.status) && d?.giftCapable === true, { status: capX.status, body: capX.bodyPreview, giftCapable: d?.giftCapable });
    check("offer X active gift price", d?.status === "Active" && d?.amount > 0 && d?.currency === "IRR", out.offerX.initialDetail);
    check("offer X price revision present", typeof d?.priceRevision === "string" && d.priceRevision.length > 0 && d.priceRevision !== "absent", out.offerX.initialDetail);
  }
}

// ---- Bundle B1: seller 1 bundle revision 1 containing Offer A ----
const bundleId = uuid();
let bundleCreated = false;
out.bundle = { bundleId, bundleRevision: 1, createStatus: null };
if (giftOfferId) {
  const bundleRes = await call("POST", `/v1/seller/catalog/bundles/${bundleId}/revisions`, sh1, {
    bundleRevision: 1, compositionMode: "fixed_all_of", sellerPartyId: s1.sellerPartyId,
    currency: "IRR", compositionFingerprint: null,
    components: [{ offerId: giftOfferId, quantity: 1, sellerPartyId: s1.sellerPartyId }],
  });
  bundleCreated = is2xx(bundleRes.status);
  out.bundle.createStatus = bundleRes.status;
  out.bundle.bodyPreview = bundleCreated ? undefined : bundleRes.bodyPreview;
  const b = bundleRes.json;
  out.bundle.response = b ? {
    bundleId: pick(b, "bundleId"), bundleRevision: pick(b, "bundleRevision"),
    compositionMode: pick(b, "compositionMode"), sellerPartyId: pick(b, "sellerPartyId"),
    currency: pick(b, "currency"), components: pick(b, "components"),
  } : null;
  check("bundle B1 created", bundleCreated, out.bundle);
}

// ---- positive lanes ----
if (giftOfferId) {
  out.marketplaceLane = await runPositiveLane({
    label: "marketplace lane", pathBase: ADMIN_BASE, headers: ah,
    name: "S11 RO Marketplace Funded Gift", family: "gift_product",
    rows: [offerRow(giftOfferId)], plan: platformPlan(), expectedReferenceOfferId: giftOfferId,
  });
} else {
  out.marketplaceLane = { skipped: "offer A missing" };
  check("marketplace lane executed", false, "offer A missing");
}

if (offerXId) {
  out.supplierLane = await runPositiveLane({
    label: "supplier lane", pathBase: SELLER_BASE, headers: sh1,
    name: "S11 RO Supplier Funded Gift", family: "gift_product",
    rows: [offerRow(offerXId)], plan: sellerPlan(), expectedReferenceOfferId: offerXId,
  });
} else {
  out.supplierLane = { skipped: "offer X missing" };
  check("supplier lane executed", false, "offer X missing");
}

if (giftOfferId) {
  out.jointLane = await runPositiveLane({
    label: "joint lane", pathBase: ADMIN_BASE, headers: ah,
    name: "S11 RO Joint Funded Gift", family: "gift_product",
    rows: [offerRow(giftOfferId)], plan: jointPlan(4000, 6000), expectedReferenceOfferId: giftOfferId,
  });
} else {
  out.jointLane = { skipped: "offer A missing" };
  check("joint lane executed", false, "offer A missing");
}

if (giftOfferId && bundleCreated) {
  out.bundleLane = await runPositiveLane({
    label: "bundle lane", pathBase: SELLER_BASE, headers: sh1,
    name: "S11 RO Supplier Bundle Gift", family: "gift_bundle",
    rows: [bundleRow(giftOfferId, bundleId, 1, 1)], plan: sellerPlan(),
    expectedReferenceOfferId: giftOfferId, expectedBundleId: bundleId,
  });
} else {
  out.bundleLane = { skipped: "offer A or bundle B1 missing" };
  check("bundle lane executed", false, "offer A or bundle B1 missing");
}

// ---- rejection lanes ----
out.invalidReferenceOffer = giftOfferId
  ? await runRejectedSave({
      label: "invalid reference offer", pathBase: ADMIN_BASE, headers: ah,
      name: "S11 RO Invalid Reference Offer", family: "gift_product",
      rows: [offerRow(uuid())], plan: platformPlan(),
    })
  : { skipped: "offer A missing" };

out.unauthorizedAdminSellerPlan = giftOfferId
  ? await runRejectedSave({
      label: "admin seller-plan selection", pathBase: ADMIN_BASE, headers: ah,
      name: "S11 RO Reject Admin Seller Plan", family: "gift_product",
      rows: [offerRow(giftOfferId)], plan: sellerPlan(),
    })
  : { skipped: "offer A missing" };

out.unauthorizedSellerPlatformPlan = giftOfferId
  ? await runRejectedSave({
      label: "seller platform-plan selection", pathBase: SELLER_BASE, headers: sh1,
      name: "S11 RO Reject Seller Platform Plan", family: "gift_product",
      rows: [offerRow(giftOfferId)], plan: platformPlan(),
    })
  : { skipped: "offer A missing" };

out.unauthorizedSellerJointPlan = giftOfferId
  ? await runRejectedSave({
      label: "seller joint-plan selection", pathBase: SELLER_BASE, headers: sh1,
      name: "S11 RO Reject Seller Joint Plan", family: "gift_product",
      rows: [offerRow(giftOfferId)], plan: jointPlan(4000, 6000),
    })
  : { skipped: "offer A missing" };

out.unrelatedBundleOfferSameSeller = (giftOfferId && offerXId && bundleCreated)
  ? await runRejectedSave({
      label: "unrelated bundle offer same seller", pathBase: SELLER_BASE, headers: sh1,
      name: "S11 RO Reject Unrelated Bundle Offer", family: "gift_bundle",
      rows: [bundleRow(offerXId, bundleId, 1, 1)], plan: sellerPlan(),
    })
  : { skipped: "offer A, offer X or bundle B1 missing" };

out.unrelatedSupplierForeignOffer = (s2 && sh2 && giftOfferId)
  ? await runRejectedSave({
      label: "unrelated supplier foreign offer", pathBase: SELLER_BASE, headers: sh2,
      name: "S11 RO Reject Seller2 Foreign Offer", family: "gift_product",
      rows: [offerRow(giftOfferId)], plan: sellerPlan(),
    })
  : { skipped: "seller 2 or offer A missing" };
if (!s2 || !sh2) check("unrelated supplier lane executed", false, "seller 2 missing");

// Seller 2 must not change seller 1's confirmed supplier campaign contract.
out.foreignCampaignWriteRejected = { skipped: "supplier lane or seller 2 missing" };
if (sh2 && out.supplierLane?.ids?.campaignId && out.supplierLane?.reread?.campaignRevision != null) {
  const supplierCampaignId = out.supplierLane.ids.campaignId;
  const before = snapshotState(await readContract(SELLER_BASE, sh1, supplierCampaignId));
  const foreignSave = await saveContract(SELLER_BASE, sh2, supplierCampaignId,
    out.supplierLane.reread.campaignRevision + 1, "S11 RO Seller2 Foreign Campaign Write",
    giftDocument(uuid(), "gift_product", [offerRow(giftOfferId)], sellerPlan()));
  const after = snapshotState(await readContract(SELLER_BASE, sh1, supplierCampaignId));
  const unchanged = sameSnapshot(after, before);
  out.foreignCampaignWriteRejected = {
    campaignId: supplierCampaignId,
    saveStatus: foreignSave.status,
    bodyPreview: foreignSave.bodyPreview,
    before, after, unchanged,
    rejected: is4xx(foreignSave.status),
  };
  check("foreign campaign write rejected", is4xx(foreignSave.status), out.foreignCampaignWriteRejected);
  check("foreign campaign write left seller1 contract unchanged", unchanged, out.foreignCampaignWriteRejected);
}

// ---- commitment stability: change Offer X price after supplier confirmation ----
out.priceChange = { skipped: "offer X or supplier lane missing" };
if (offerXId && out.supplierLane?.ids?.campaignId && out.offerX?.initialDetail?.priceRevision) {
  const initialAmount = out.offerX.initialDetail.amount;
  const changedAmount = initialAmount === 500000 ? 750000 : initialAmount + 250000;
  const expectedPriceRevision = out.offerX.initialDetail.priceRevision;
  const priceUpdate = await call("POST", `/v1/seller/offers/${offerXId}/price`, sh1, {
    amount: changedAmount, currency: "IRR", market: "IR", expectedVersion: expectedPriceRevision, operationId: uuid(),
  });
  const detailAfter = await call("GET", `/v1/seller/offers/${offerXId}`, sh1);
  const d = detailAfter.json;
  const supplierAfterPrice = snapshotState(await readContract(SELLER_BASE, sh1, out.supplierLane.ids.campaignId));
  out.priceChange = {
    offerId: offerXId,
    expectedVersion: expectedPriceRevision,
    status: priceUpdate.status,
    bodyPreview: is2xx(priceUpdate.status) ? undefined : priceUpdate.bodyPreview,
    before: { amount: initialAmount, currency: "IRR", priceRevision: expectedPriceRevision },
    after: d ? {
      amount: d.amount, currency: d.currency, priceRevision: d.priceRevision,
      revisions: d.revisions ?? null, prices: d.prices ?? null,
    } : null,
    confirmedContractAfter: supplierAfterPrice,
  };
  check(`offer X price changed to ${changedAmount}`, is2xx(priceUpdate.status) && d?.amount === changedAmount && d?.currency === "IRR", out.priceChange);
  check("confirmed supplier contract stable after offer price change",
    supplierAfterPrice.httpStatus === 200
      && supplierAfterPrice.lifecycle === "confirmed"
      && supplierAfterPrice.termsFingerprint === out.supplierLane.baseline.termsFingerprint
      && supplierAfterPrice.referenceOfferId === offerXId,
    supplierAfterPrice);
}

const laneIds = (lane) => (lane?.ids ? {
  campaignId: lane.ids.campaignId,
  benefitId: lane.ids.benefitId,
  revisionId: lane.ids.revisionId,
  campaignRevision: lane.ids.campaignRevision,
} : null);
out.idsForDbEvidence = {
  offerA: giftOfferId ?? null,
  offerX: offerXId ?? null,
  bundleId,
  bundleRevision: 1,
  marketplace: laneIds(out.marketplaceLane),
  supplier: laneIds(out.supplierLane),
  joint: laneIds(out.jointLane),
  bundle: laneIds(out.bundleLane),
};
out.failures = failures;
out.passed = failures.length === 0;

console.log(JSON.stringify(out, null, 2));
if (failures.length > 0) process.exitCode = 1;
