// TB-296 R2 — C07 seller own read/cross-owner denial on an existing clean seller offer. Test-only.
const { execFileSync } = require("node:child_process");
const fs = require("node:fs");
const path = require("node:path");
const HOST = "http://127.0.0.1:5088";
const ADMIN = "01a036c2-970e-7000-8eb7-94bf5cc2d8db";
const SELLER_A = "01a030d1-40db-7000-b90c-a0705133f0eb";
const ACTOR_A = "01a03628-3ff0-7000-a04e-6420c2e76f72";
const SELLER_B = "01a030d1-40cb-7000-8abe-6d31739956c5";
const ACTOR_B = "01a03628-3f68-7000-844d-99f1cadb54b0";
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
(async () => {
  const offerId = psql(`select o.offer_id from offer.offers o join pricing.prices p on p.offer_id=o.offer_id and p.status='Active' join inventory.stock_positions s on s.offer_id=o.offer_id where o.seller_party_id=${quote(SELLER_A)} and o.status='Active' and o.channel='Marketplace' and o.fulfillment_responsibility is null and not exists(select 1 from "order".order_lines l where l.offer_id=o.offer_id) order by o.offer_id limit 1`).trim();
  if (!/^[0-9a-f-]{36}$/i.test(offerId)) { rec("C07-seller-read", "NOT_RUN", { reason: "no clean existing offer for seller A" }); return; }
  const initial = JSON.parse(psql(`select json_build_object('updatedAt',updated_at,'mode',shipping_selection_mode) from offer.offers where offer_id=${quote(offerId)}`));
  const started = new Date().toISOString();
  try {
    const cur = (await call(`/v1/admin/offers/${offerId}`, "GET", undefined, admin)).json;
    const set = await call(`/v1/admin/offers/${offerId}/fulfillment`, "PUT", { responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: [TIPAX], expectedVersion: cur.offerRevision }, admin);
    const own = await call(`/v1/seller/offers/${offerId}/shipping-methods`, "GET", undefined, sellerA);
    const foreign = await call(`/v1/seller/offers/${offerId}/shipping-methods`, "GET", undefined, sellerB);
    const ownDetail = await call(`/v1/seller/offers/${offerId}`, "GET", undefined, sellerA);
    const crossDetail = await call(`/v1/seller/offers/${offerId}`, "GET", undefined, sellerB);
    const ownIds = (own.json?.methods ?? []).map(m => m.methodId);
    rec("C07-seller-read", set.status === 200 && own.status === 200 && ownIds.length === 1 && ownIds[0] === TIPAX
      && (foreign.status === 403 || foreign.status === 404) && ownDetail.status === 200 && (crossDetail.status === 403 || crossDetail.status === 404) ? "PASS" : "FAIL",
      { offerId, setStatus: set.status, ownStatus: own.status, ownIds, ownTotal: own.json?.totalCount, foreignStatus: foreign.status, foreignError: foreign.json?.errorCode, ownDetail: ownDetail.status, crossDetail: crossDetail.status });
  } finally {
    const cur = (await call(`/v1/admin/offers/${offerId}`, "GET", undefined, admin)).json;
    if (cur?.revisions?.offer) await call(`/v1/admin/offers/${offerId}/fulfillment`, "PUT", { responsibility: null, shippingTypeId: null, shippingMode: "Automatic", expectedVersion: cur.revisions.offer }, admin);
    psql(`delete from offer.offer_shipping_methods where offer_id=${quote(offerId)}; delete from offer.offer_history where offer_id=${quote(offerId)} and occurred_at >= ${quote(started)}; update offer.offers set shipping_selection_mode=null, updated_at=${quote(initial.updatedAt)} where offer_id=${quote(offerId)};`);
    const residual = psql(`select (select coalesce(shipping_selection_mode,'NULL') from offer.offers where offer_id=${quote(offerId)})||'|'||(select count(*) from offer.offer_shipping_methods where offer_id=${quote(offerId)})||'|'||(select count(*) from offer.offer_history where offer_id=${quote(offerId)} and occurred_at >= ${quote(started)})`);
    rec("C07-seller-cleanup", residual.startsWith("NULL|0|0") ? "PASS" : "FAIL", { residual });
    fs.writeFileSync(path.join(__dirname, "c07-seller-ledger.json"), JSON.stringify({ offerId, ledger }, null, 2));
  }
})().catch(e => { console.error("FATAL", e); process.exitCode = 1; });
