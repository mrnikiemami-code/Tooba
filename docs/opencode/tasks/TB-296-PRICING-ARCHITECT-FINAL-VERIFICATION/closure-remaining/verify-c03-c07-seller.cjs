// TB-296 R2 — C03 seller return policy/ownership + C07 seller read/isolation. Test-only fixtures.
const { execFileSync } = require("node:child_process");
const crypto = require("node:crypto");
const fs = require("node:fs");
const path = require("node:path");
const HOST = "http://127.0.0.1:5088";
const ADMIN = "01a036c2-970e-7000-8eb7-94bf5cc2d8db";
const SELLER_A = "01a030d1-40db-7000-b90c-a0705133f0eb";
const ACTOR_A = "01a03628-3ff0-7000-a04e-6420c2e76f72";
const SELLER_B = "01a030d1-40cb-7000-8abe-6d31739956c5";
const ACTOR_B = "01a03628-3f68-7000-844d-99f1cadb54b0";
const VARIANT = "01a05387-fe75-7000-886e-00fa7e00bbfb";
const STANDARD = "01a16f43-6b4a-7000-8670-4c16e14c6345";
const TIPAX = "01a1cd43-b98d-7000-b2a9-a35ab39d8058";
const ledger = [];
const rec = (id, result, facts) => { ledger.push({ testId: id, result, facts }); console.log(id, result, JSON.stringify(facts)); };
function psql(q) { return execFileSync("docker", ["exec", "postgres-db", "psql", "-U", "admin", "-d", "tooba_alpha", "-tA", "-v", "ON_ERROR_STOP=1", "-c", q], { encoding: "utf8", timeout: 30000 }).trim(); }
const quote = (s) => "'" + String(s).replaceAll("'", "''") + "'";
async function call(route, method = "GET", body, headers = {}) {
  const r = await fetch(HOST + route, { method, headers: { "Accept-Language": "fa", ...(body ? { "Content-Type": "application/json" } : {}), ...headers }, body: body ? JSON.stringify(body) : undefined });
  const raw = await r.text(); let json = null; try { json = raw ? JSON.parse(raw) : null; } catch {}
  return { status: r.status, json, text: raw };
}
const sellerA = { "X-Tooba-Dev-Actor-User-Id": ACTOR_A, "X-Tooba-Seller-Party-Id": SELLER_A };
const sellerB = { "X-Tooba-Dev-Actor-User-Id": ACTOR_B, "X-Tooba-Seller-Party-Id": SELLER_B };
const admin = { "X-Tooba-Dev-Actor-User-Id": ADMIN };
function cleanup(id) {
  psql(`BEGIN; delete from inventory.reservations where stock_item_id in (select stock_item_id from inventory.stock_positions where offer_id=${quote(id)}); delete from inventory.offer_inventory_changes where offer_id=${quote(id)}; delete from inventory.offer_allocations where offer_id=${quote(id)}; delete from inventory.stock_positions where offer_id=${quote(id)}; delete from pricing.offer_price_changes where offer_id=${quote(id)}; delete from pricing.prices where offer_id=${quote(id)}; delete from offer.offer_shipping_methods where offer_id=${quote(id)}; delete from offer.offer_history where offer_id=${quote(id)}; delete from offer.outbox_messages where payload::text like ${quote("%" + id + "%")}; delete from offer.offers where offer_id=${quote(id)}; COMMIT;`);
  return psql(`select (select count(*) from offer.offers where offer_id=${quote(id)})||'|'||(select count(*) from offer.offer_history where offer_id=${quote(id)})`);
}
(async () => {
  let createdId = null;
  try {
    const policy = await call("/v1/seller/offers/return-policy", "GET", undefined, sellerA);
    const invalidSku = "TB296-R2-SELLER-BAD-" + crypto.randomUUID().slice(0, 8);
    const invalid = await call("/v1/seller/offers", "POST", { catalogVariantId: VARIANT, sellerSku: invalidSku, status: "Draft", returnPolicyChoice: "Custom", customReturnWindowDays: 9999, channel: "Marketplace", requestId: "TB296-R2-" + crypto.randomUUID() }, sellerA);
    const invalidCount = psql(`select count(*) from offer.offers where seller_sku=${quote(invalidSku)}`);
    const validSku = "TB296-R2-SELLER-" + crypto.randomUUID().slice(0, 8);
    const valid = await call("/v1/seller/offers", "POST", { catalogVariantId: VARIANT, sellerSku: validSku, status: "Draft", returnPolicyChoice: "Custom", customReturnWindowDays: 4, channel: "Marketplace", requestId: "TB296-R2-" + crypto.randomUUID() }, sellerA);
    createdId = valid.json?.offerId;
    const detail = createdId ? (await call(`/v1/seller/offers/${createdId}`, "GET", undefined, sellerA)).json : null;
    rec("C03-seller-policy", policy.status === 200 && policy.json?.defaultReturnWindowDays > 0 && invalid.status === 400 && invalidCount === "0" && valid.status === 201 && detail?.returnPolicyChoice === "Custom" && detail?.customReturnWindowDays === 4 ? "PASS" : "FAIL",
      { policyStatus: policy.status, policy: policy.json, invalidStatus: invalid.status, invalidError: invalid.json?.errorCode, invalidOffers: invalidCount, validStatus: valid.status, validChoice: detail?.returnPolicyChoice, validDays: detail?.customReturnWindowDays });

    // C07 seller own shipping read after a Platform Specific binding, cross-owner denied.
    if (createdId) {
      let cur = (await call(`/v1/admin/offers/${createdId}`, "GET", undefined, admin)).json;
      await call(`/v1/admin/offers/${createdId}/fulfillment`, "PUT", { responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: [TIPAX], expectedVersion: cur.offerRevision }, admin);
      const own = await call(`/v1/seller/offers/${createdId}/shipping-methods`, "GET", undefined, sellerA);
      const foreign = await call(`/v1/seller/offers/${createdId}/shipping-methods`, "GET", undefined, sellerB);
      const ownIds = (own.json?.methods ?? []).map(m => m.methodId);
      const ownRead = await call(`/v1/seller/offers/${createdId}`, "GET", undefined, sellerA);
      const crossRead = await call(`/v1/seller/offers/${createdId}`, "GET", undefined, sellerB);
      rec("C07-seller-isolation", own.status === 200 && ownIds.length === 1 && ownIds[0] === TIPAX && (foreign.status === 403 || foreign.status === 404) && ownRead.status === 200 && (crossRead.status === 403 || crossRead.status === 404) ? "PASS" : "FAIL",
        { ownStatus: own.status, ownIds, ownTotal: own.json?.totalCount, foreignStatus: foreign.status, foreignError: foreign.json?.errorCode, ownRead: ownRead.status, crossRead: crossRead.status });
    } else {
      rec("C07-seller-isolation", "NOT_RUN", { reason: "seller offer creation failed" });
    }
  } finally {
    const residual = createdId ? cleanup(createdId) : "n/a";
    rec("C03-C07-cleanup", residual === "0|0" ? "PASS" : "FAIL", { residual });
    fs.writeFileSync(path.join(__dirname, "c03-c07-seller-ledger.json"), JSON.stringify({ ledger }, null, 2));
  }
})().catch(e => { console.error("FATAL", e); process.exitCode = 1; });
