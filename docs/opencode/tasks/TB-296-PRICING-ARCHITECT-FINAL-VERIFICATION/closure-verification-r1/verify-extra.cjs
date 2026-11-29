// TB-296 final verification — SHIP-02/10/14 + remaining admin assertions. Test-only, owned fixtures.
const net = require("node:net");
const crypto = require("node:crypto");
const fs = require("node:fs");
const path = require("node:path");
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
async function rawPut(pathname, body) {
  return new Promise((resolve) => {
    const payload = JSON.stringify(body);
    const socket = net.connect(5088, "127.0.0.1", () => {
      socket.write(
        `PUT ${pathname} HTTP/1.1\r\nHost: 127.0.0.1:5088\r\nContent-Type: application/json\r\n` +
        `X-Tooba-Dev-Actor-User-Id: ${actor}\r\nAccept-Language: fa\r\nContent-Length: ${Buffer.byteLength(payload)}\r\nConnection: close\r\n\r\n${payload}`);
      setTimeout(() => { socket.destroy(); resolve(); }, 200);
    });
    socket.on("error", () => resolve());
    socket.setTimeout(15000, () => { socket.destroy(); resolve(); });
  });
}
function links() { return JSON.parse(psql(`select coalesce(json_agg(method_id order by method_id),'[]'::json) from offer.offer_shipping_methods where offer_id=${quote(OFFER)}`)); }
function histCount() { return Number(psql(`select count(*) from offer.offer_history where offer_id=${quote(OFFER)}`)); }
let OFFER = null;

(async () => {
  const dev = await fetch(HOST + "/v1/admin/dev-context").then((r) => r.json());
  actor = dev.actorUserId;
  const variant = psql(`select v.variant_id from catalog.variants v join catalog.products p on p.product_id=v.product_id where v.status='Published' and p.quantity_decimal_places=0 and not exists (select 1 from offer.offers o where o.seller_party_id=${quote(SELLER_A)} and o.catalog_variant_id=v.variant_id) order by v.variant_id limit 1`).trim();
  const created = await call("/v1/admin/offers", "POST", { sellerPartyId: SELLER_A, catalogVariantId: variant, channel: "Marketplace", sellerSku: "TB296-EX-" + crypto.randomUUID().slice(0, 8), status: "Draft", requestId: "TB296-EX-" + crypto.randomUUID() });
  if (created.status !== 201) throw new Error("create fixture " + created.status + " " + created.text);
  OFFER = created.json.offerId;
  try {
    let d = (await call(`/v1/admin/offers/${OFFER}`)).json;
    let r = await call(`/v1/admin/offers/${OFFER}/fulfillment`, "PUT", { responsibility: "Platform", shippingTypeId: STANDARD, expectedVersion: d.offerRevision });
    if (r.status !== 200) throw new Error("legacy assign " + r.status + " " + r.text);
    d = (await call(`/v1/admin/offers/${OFFER}`)).json;
    const setRevision = d.offerRevision;
    const histBefore = histCount();

    // SHIP-14: lost response after the server commits, then a stale retry.
    await rawPut(`/v1/admin/offers/${OFFER}/fulfillment`, {
      responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: [TIPAX], expectedVersion: setRevision,
    });
    await new Promise((r2) => setTimeout(r2, 1200));
    const afterLost = (await call(`/v1/admin/offers/${OFFER}`)).json;
    const linksAfterLost = links();
    const histAfterLost = histCount();
    const retry = await call(`/v1/admin/offers/${OFFER}/fulfillment`, "PUT", {
      responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: [TIPAX], expectedVersion: setRevision,
    });
    const linksAfterRetry = links();
    const histAfterRetry = histCount();
    rec("SHIP-14", afterLost.fulfillmentShippingMode === "Specific"
      && JSON.stringify(afterLost.fulfillmentShippingMethodIds) === JSON.stringify([TIPAX])
      && linksAfterLost.length === 1 && histAfterLost === histBefore + 1
      && retry.status === 409 && linksAfterRetry.length === 1 && histAfterRetry === histAfterLost ? "PASS" : "FAIL",
      { committedMode: afterLost.fulfillmentShippingMode, committedIds: afterLost.fulfillmentShippingMethodIds, linksAfterLost, histBefore, histAfterLost, retryStatus: retry.status, retryError: retry.json?.errorCode, linksAfterRetry, histAfterRetry });

    // Remaining assertions: missing revision, malformed mode, no-op identical.
    d = (await call(`/v1/admin/offers/${OFFER}`)).json;
    const missing = await call(`/v1/admin/offers/${OFFER}/fulfillment`, "PUT", { responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: [TIPAX] });
    const malformed = await call(`/v1/admin/offers/${OFFER}/fulfillment`, "PUT", { responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Bogus", shippingMethodIds: [TIPAX], expectedVersion: d.offerRevision });
    const histBeforeNoop = histCount();
    const noop = await call(`/v1/admin/offers/${OFFER}/fulfillment`, "PUT", { responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: [TIPAX], expectedVersion: d.offerRevision });
    const histAfterNoop = histCount();
    const lastHist = JSON.parse(psql(`select coalesce(jsonb_agg(jsonb_build_object('old',old_value,'new',new_value,'kind',change_kind) order by occurred_at desc),'[]'::jsonb) from (select * from offer.offer_history where offer_id=${quote(OFFER)} order by occurred_at desc limit 1) h`));
    rec("SHIP-12-assertions", missing.status === 409 && malformed.status === 400 && noop.status === 200 && histAfterNoop === histBeforeNoop
      && lastHist[0]?.new?.includes("mode=Specific") && lastHist[0]?.old?.includes("mode=Automatic") ? "PASS" : "FAIL",
      { missingStatus: missing.status, missingError: missing.json?.errorCode, malformedStatus: malformed.status, malformedError: malformed.json?.errorCode, noopStatus: noop.status, histBeforeNoop, histAfterNoop, lastHistory: lastHist[0] });

    // SHIP-10: unauthenticated admin write/read and foreign seller read are denied; no seller shipping writer.
    const noAdminPut = await call(`/v1/admin/offers/${OFFER}/fulfillment`, "PUT", { responsibility: "Platform", shippingTypeId: STANDARD, expectedVersion: d.offerRevision }, { "X-Tooba-Dev-Actor-User-Id": "" });
    const noAdminGet = await call(`/v1/admin/offers/${OFFER}/shipping-methods`, "GET", undefined, { "X-Tooba-Dev-Actor-User-Id": "" });
    const foreignSeller = await call(`/v1/seller/offers/${OFFER}`, "GET", undefined, { "X-Tooba-Seller-Party-Id": SELLER_B, "X-Tooba-Dev-Actor-User-Id": actor });
    const sellerShipping = await call(`/v1/seller/offers/${OFFER}/fulfillment`, "PUT", { responsibility: "Platform", shippingTypeId: STANDARD }, { "X-Tooba-Seller-Party-Id": SELLER_A, "X-Tooba-Dev-Actor-User-Id": actor });
    rec("SHIP-10", [noAdminPut, noAdminGet].every((x) => x.status === 401 || x.status === 403)
      && (foreignSeller.status === 403 || foreignSeller.status === 404)
      && sellerShipping.status === 404 ? "PASS" : "FAIL",
      { noAdminPut: noAdminPut.status, noAdminGet: noAdminGet.status, foreignSeller: foreignSeller.status, foreignSellerError: foreignSeller.json?.errorCode, sellerShipping: sellerShipping.status });
  } finally {
    // restore + exact fixture cleanup
    const cur = (await call(`/v1/admin/offers/${OFFER}`)).json;
    if (cur?.offerRevision) await call(`/v1/admin/offers/${OFFER}/fulfillment`, "PUT", { responsibility: null, shippingTypeId: null, shippingMode: "Automatic", expectedVersion: cur.offerRevision });
    const list = quote(OFFER);
    psql("BEGIN;" +
      ` delete from inventory.reservations where stock_item_id in (select stock_item_id from inventory.stock_positions where offer_id in (${list}));` +
      ` delete from inventory.offer_inventory_changes where offer_id in (${list});` +
      ` delete from inventory.offer_allocations where offer_id in (${list});` +
      ` delete from inventory.stock_positions where offer_id in (${list});` +
      ` delete from pricing.offer_price_changes where offer_id in (${list});` +
      ` delete from pricing.prices where offer_id in (${list});` +
      ` delete from offer.offer_shipping_methods where offer_id in (${list});` +
      ` delete from offer.offer_history where offer_id in (${list});` +
      ` delete from offer.outbox_messages where payload::text like ${quote("%" + OFFER + "%")};` +
      ` delete from offer.offers where offer_id in (${list}); COMMIT;`);
    const residual = psql(`select (select count(*) from offer.offers where offer_id=${list})||'|'||(select count(*) from offer.offer_shipping_methods where offer_id=${list})||'|'||(select count(*) from offer.offer_history where offer_id=${list})`);
    rec("SHIP-25-extra-cleanup", residual === "0|0|0" ? "PASS" : "FAIL", { residual });
    fs.writeFileSync(path.join(__dirname, "shipping-ledger-extra.json"), JSON.stringify({ offer: OFFER, ledger }, null, 2));
    console.log("LEDGER", path.join(__dirname, "shipping-ledger-extra.json"));
  }
})().catch((e) => { console.error("FATAL", e); process.exitCode = 1; });
