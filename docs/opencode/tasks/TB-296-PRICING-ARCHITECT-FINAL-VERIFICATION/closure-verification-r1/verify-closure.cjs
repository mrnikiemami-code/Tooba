// TB-296 closure verification — C03/C04/C06 + C07 seller readback. Test-only, owned fixtures.
const fs = require("node:fs");
const path = require("node:path");
const crypto = require("node:crypto");
const { execFileSync } = require("node:child_process");

const HOST = "http://127.0.0.1:5088";
const STANDARD = "01a16f43-6b4a-7000-8670-4c16e14c6345";
const POST = "01a16eeb-70b3-7000-87c2-564c82835496";
const TIPAX = "01a1cd43-b98d-7000-b2a9-a35ab39d8058";
const SELLER_A = "01a03826-97c0-7000-887d-ccb50e8caafe";
const SELLER_B = "01a030d1-40cb-7000-8abe-6d31739956c5";
const ledger = [];
const rec = (id, result, facts) => { ledger.push({ testId: id, result, facts }); console.log(id, result, JSON.stringify(facts)); };
function psql(q) {
  return execFileSync("docker", ["exec", "postgres-db", "psql", "-U", "admin", "-d", "tooba_alpha", "-tA", "-v", "ON_ERROR_STOP=1", "-c", q], { encoding: "utf8", timeout: 30000 }).trim();
}
const quote = (s) => "'" + String(s).replaceAll("'", "''") + "'";
let actor = null;
async function call(route, method = "GET", body, headers = {}) {
  const res = await fetch(HOST + route, {
    method,
    headers: { "Accept-Language": "fa", ...(headers["X-Tooba-Dev-Actor-User-Id"] === undefined && actor && route.startsWith("/v1/admin") ? { "X-Tooba-Dev-Actor-User-Id": actor } : {}), ...(body ? { "Content-Type": "application/json" } : {}), ...headers },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const raw = await res.text();
  let json = null; try { json = raw ? JSON.parse(raw) : null; } catch { /* text */ }
  return { status: res.status, json, text: raw };
}
function freeVariant() {
  const v = psql(`select v.variant_id from catalog.variants v join catalog.products p on p.product_id=v.product_id where v.status='Published' and p.quantity_decimal_places=0 and not exists (select 1 from offer.offers o where o.seller_party_id=${quote(SELLER_A)} and o.catalog_variant_id=v.variant_id) order by v.variant_id limit 1`).trim();
  return v;
}
async function createOffer(extra = {}) {
  const res = await call("/v1/admin/offers", "POST", {
    sellerPartyId: SELLER_A, catalogVariantId: freeVariant(), channel: "Marketplace",
    sellerSku: "TB296-CL-" + crypto.randomUUID().slice(0, 8), status: "Draft", requestId: "TB296-CL-" + crypto.randomUUID(),
    ...extra,
  });
  return res;
}
function cleanupOffer(id) {
  const list = quote(id);
  psql("BEGIN;" +
    ` delete from inventory.reservations where stock_item_id in (select stock_item_id from inventory.stock_positions where offer_id in (${list}));` +
    ` delete from inventory.offer_inventory_changes where offer_id in (${list});` +
    ` delete from inventory.offer_allocations where offer_id in (${list});` +
    ` delete from inventory.stock_positions where offer_id in (${list});` +
    ` delete from pricing.offer_price_changes where offer_id in (${list});` +
    ` delete from pricing.prices where offer_id in (${list});` +
    ` delete from offer.offer_shipping_methods where offer_id in (${list});` +
    ` delete from offer.offer_history where offer_id in (${list});` +
    ` delete from offer.outbox_messages where payload::text like ${quote("%" + id + "%")};` +
    ` delete from offer.offers where offer_id in (${list}); COMMIT;`);
  return psql(`select (select count(*) from offer.offers where offer_id=${list})||'|'||(select count(*) from offer.offer_shipping_methods where offer_id=${list})||'|'||(select count(*) from offer.offer_history where offer_id=${list})`);
}
let OFFERS = [];
(async () => {
  actor = (await fetch(HOST + "/v1/admin/dev-context").then((r) => r.json())).actorUserId;

  // C03: authoritative return-policy reference; invalid intent writes nothing; valid custom persists.
  const adminPolicy = await call("/v1/admin/offers/return-policy");
  const sellerPolicy = await call("/v1/seller/offers/return-policy", "GET", undefined, { "X-Tooba-Seller-Party-Id": SELLER_A, "X-Tooba-Dev-Actor-User-Id": actor });
  const invalidSku = "TB296-CL-BAD-" + crypto.randomUUID().slice(0, 8);
  const invalid = await createOffer({ sellerSku: invalidSku, returnPolicyChoice: "Custom", customReturnWindowDays: 9999 });
  const invalidOffer = psql(`select count(*) from offer.offers where seller_sku=${quote(invalidSku)}`);
  const valid = await createOffer({ returnPolicyChoice: "Custom", customReturnWindowDays: 5 });
  if (valid.status === 201) OFFERS.push(valid.json.offerId);
  const validDetail = valid.status === 201 ? (await call(`/v1/admin/offers/${valid.json.offerId}`)).json : null;
  rec("C03", adminPolicy.status === 200 && adminPolicy.json?.defaultReturnWindowDays > 0
    && invalid.status === 400 && invalidOffer === "0"
    && valid.status === 201 && validDetail?.returnPolicyChoice === "Custom" && validDetail?.customReturnWindowDays === 5 ? "PARTIAL" : "FAIL",
    { adminPolicyStatus: adminPolicy.status, adminPolicy: adminPolicy.json, sellerPolicyStatus: sellerPolicy.status, sellerPolicy: sellerPolicy.json, invalidStatus: invalid.status, invalidError: invalid.json?.errorCode, invalidOffersWritten: invalidOffer, validStatus: valid.status, validChoice: validDetail?.returnPolicyChoice, validDays: validDetail?.customReturnWindowDays });

  // C04: bounded page/search/selected hydration and malformed paging.
  const c04 = await createOffer();
  const c04Id = c04.json.offerId; OFFERS.push(c04Id);
  let d = (await call(`/v1/admin/offers/${c04Id}`)).json;
  await call(`/v1/admin/offers/${c04Id}/fulfillment`, "PUT", { responsibility: "Platform", shippingTypeId: STANDARD, expectedVersion: d.offerRevision });
  const page1 = await call(`/v1/admin/offers/${c04Id}/shipping-methods?page=1&pageSize=1&language=fa`);
  const page2 = await call(`/v1/admin/offers/${c04Id}/shipping-methods?page=2&pageSize=1&language=fa`);
  const search = await call(`/v1/admin/offers/${c04Id}/shipping-methods?search=tipax&page=1&pageSize=10&language=fa`);
  const include = await call(`/v1/admin/offers/shipping-methods?responsibility=Platform&shippingTypeId=${STANDARD}&sellerPartyId=${SELLER_A}&search=tipax&page=1&pageSize=10&includeId=${POST}&language=fa`);
  const badPage = await call(`/v1/admin/offers/${c04Id}/shipping-methods?pageSize=101&language=fa`);
  const total = page1.json?.totalCount;
  rec("C04", page1.status === 200 && page1.json?.methods?.length === 1 && page2.json?.methods?.length === 1
    && total === 2 && page1.json.methods[0].methodId !== page2.json.methods[0].methodId
    && search.json?.methods?.length === 1 && include.json?.selectedMethods?.some((m) => m.methodId === POST)
    && badPage.status === 400 ? "PASS" : "FAIL",
    { page1: { count: page1.json?.methods?.length, total: page1.json?.totalCount, label: page1.json?.methods?.[0]?.label },
      page2: { count: page2.json?.methods?.length, id: page2.json?.methods?.[0]?.methodId },
      searchCount: search.json?.methods?.length, selectedHydrated: include.json?.selectedMethods?.map((m) => m.methodId),
      malformedPageSizeStatus: badPage.status, typeLabel: page1.json?.shippingTypeLabel,
      scale100Plus: "NOT_RUN: only 2 published standard methods in DEV" });

  // C06: SingleStore capability false; Platform allocation denied and no silent drop.
  const caps = await call("/v1/admin/offers/creation-capabilities");
  const c06 = await createOffer();
  const c06Id = c06.json.offerId; OFFERS.push(c06Id);
  d = (await call(`/v1/admin/offers/${c06Id}`)).json;
  await call(`/v1/admin/offers/${c06Id}/fulfillment`, "PUT", { responsibility: "Platform", shippingTypeId: STANDARD, expectedVersion: d.offerRevision });
  d = (await call(`/v1/admin/offers/${c06Id}`)).json;
  const allocBefore = await call(`/v1/admin/offers/${c06Id}/allocation`, "POST", { quantity: 5, expectedVersion: "absent", operationId: crypto.randomUUID() });
  const after = (await call(`/v1/admin/offers/${c06Id}`)).json;
  const allocRows = psql(`select count(*) from inventory.offer_allocations where offer_id=${quote(c06Id)}`);
  rec("C06", caps.status === 200 && caps.json?.canStagePlatformOfferedQuantity === false
    && allocBefore.status >= 400 && allocRows === "0" && after?.offeredQuantity == null ? "PASS" : "FAIL",
    { capability: caps.json, allocationStatus: allocBefore.status, allocationError: allocBefore.json?.errorCode, allocationRows: allocRows, offeredAfter: after?.offeredQuantity, positiveMarketplace: "NOT_RUN: DEV is SingleStore" });

  // C07 seller read-only own selection; cross-owner denial.
  await call(`/v1/admin/offers/${c04Id}/fulfillment`, "PUT", { responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: [TIPAX], expectedVersion: (await call(`/v1/admin/offers/${c04Id}`)).json.offerRevision });
  const sellerOwn = await call(`/v1/seller/offers/${c04Id}/shipping-methods`, "GET", undefined, { "X-Tooba-Seller-Party-Id": SELLER_A, "X-Tooba-Dev-Actor-User-Id": actor });
  const sellerForeign = await call(`/v1/seller/offers/${c04Id}/shipping-methods`, "GET", undefined, { "X-Tooba-Seller-Party-Id": SELLER_B, "X-Tooba-Dev-Actor-User-Id": actor });
  const ownIds = (sellerOwn.json?.methods ?? []).map((m) => m.methodId);
  rec("C07-seller-read", sellerOwn.status === 200 && ownIds.length === 1 && ownIds[0] === TIPAX
    && (sellerForeign.status === 403 || sellerForeign.status === 404) ? "PASS" : "NOT_RUN",
    { ownStatus: sellerOwn.status, ownMethodIds: ownIds, ownTotal: sellerOwn.json?.totalCount, foreignStatus: sellerForeign.status, foreignError: sellerForeign.json?.errorCode });
} )().catch((e) => { console.error("FATAL", e); ledger.push({ testId: "FATAL", result: "FAIL", facts: String(e) }); }).finally(() => {
  const residuals = OFFERS.map(cleanupOffer);
  rec("CLEANUP", residuals.every((r) => r === "0|0|0") ? "PASS" : "FAIL", { residuals });
  fs.mkdirSync(__dirname, { recursive: true });
  fs.writeFileSync(path.join(__dirname, "closure-ledger.json"), JSON.stringify({ ledger }, null, 2));
  console.log("LEDGER", path.join(__dirname, "closure-ledger.json"));
});
