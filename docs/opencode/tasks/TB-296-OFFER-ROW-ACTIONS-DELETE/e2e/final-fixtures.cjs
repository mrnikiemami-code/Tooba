// Test-only fixtures: exact DEV identity, normal HTTP writes, no synthetic coverage upgrades.
const { execFileSync } = require("node:child_process");
const crypto = require("node:crypto");
const assert = require("node:assert/strict");
const HOST = "http://127.0.0.1:5088";
const SELLER = "01a030d1-40db-7000-b90c-a0705133f0eb";
const prefix = "TB296-FINAL-" + crypto.randomUUID().slice(0,8);
const owned = [];
const quote = v => "'" + String(v).replaceAll("'", "''") + "'";
const id = v => { assert.match(v, /^[0-9a-f-]{36}$/i); return quote(v); };
const psql = q => execFileSync("docker", ["exec","postgres-db","psql","-X","-U","admin","-d","tooba_alpha","-tA","-v","ON_ERROR_STOP=1","-c",q], {encoding:"utf8",timeout:30000}).trim();
let admin;
async function call(route, method="GET", body) {
  const response = await fetch(HOST+route, { method, signal: AbortSignal.timeout(30000),
    headers: { "Accept-Language":"fa", ...(admin ? {"X-Tooba-Dev-Actor-User-Id":admin}:{}), ...(body === undefined ? {}:{"Content-Type":"application/json"}) },
    body: body === undefined ? undefined : JSON.stringify(body) });
  const raw = await response.text(); let json = null; try { json=JSON.parse(raw); } catch {}
  return { status:response.status, json };
}
async function start() {
  assert.equal(process.env.TB296_DEV_VERIFIED,"1","Operator must verify DEV identity, backup and stop old binaries before tests");
  assert.equal(psql("SELECT current_database()"),"tooba_alpha");
  const dev = await call("/v1/admin/dev-context");
  assert.equal(dev.status,200); admin=dev.json.actorUserId; id(admin);
  return admin;
}
function getFence(offerId) {
  return JSON.parse(psql(`SELECT json_build_object('epoch',coverage_epoch,'protected',protected_at IS NOT NULL,'deleted',deleted_at IS NOT NULL) FROM offer.reference_fences WHERE offer_id=${id(offerId)}`));
}
async function create(status="Draft", suffix=String(owned.length)) {
  const variant=psql(`SELECT v.variant_id FROM catalog.variants v JOIN catalog.products p ON p.product_id=v.product_id WHERE v.status='Published' AND p.quantity_decimal_places=0 AND NOT EXISTS(SELECT 1 FROM offer.offers o WHERE o.catalog_variant_id=v.variant_id AND o.seller_party_id=${id(SELLER)}) ORDER BY v.variant_id LIMIT 1`);
  assert.ok(variant,"No free published variant for authorized DEV seller");
  const sku=prefix+"-"+suffix, requestId=prefix+"-"+crypto.randomUUID();
  const response=await call("/v1/admin/offers","POST",{sellerPartyId:SELLER,catalogVariantId:variant,channel:"Marketplace",sellerSku:sku,status,requestId});
  assert.equal(response.status,201,JSON.stringify(response.json));
  const offerId=response.json.offerId; id(offerId);
  const fixture={offerId,sku,requestId,variant,status}; owned.push(fixture);
  const detail=await call("/v1/admin/offers/"+offerId); assert.equal(detail.status,200);
  fixture.revision=detail.json.offerRevision; assert.ok(fixture.revision);
  assert.deepEqual(getFence(offerId),{epoch:2,protected:false,deleted:false});
  return fixture;
}
const price = offer => call("/v1/admin/offers/"+offer.offerId+"/price","PUT",{amount:100000,currency:null,market:null,expectedVersion:"absent",operationId:crypto.randomUUID()});
const del = (offer, operationId=crypto.randomUUID()) => call("/v1/admin/offers/"+offer.offerId+"/delete","POST",{sellerPartyId:SELLER,expectedVersion:offer.revision,operationId});
function state(offer) { return JSON.parse(psql(`SELECT json_build_object('offer',(SELECT count(*) FROM offer.offers WHERE offer_id=${id(offer.offerId)}),'price',(SELECT count(*) FROM pricing.prices WHERE offer_id=${id(offer.offerId)}),'history',(SELECT count(*) FROM offer.offer_history WHERE offer_id=${id(offer.offerId)}),'fence',(SELECT json_build_object('epoch',coverage_epoch,'protected',protected_at IS NOT NULL,'deleted',deleted_at IS NOT NULL) FROM offer.reference_fences WHERE offer_id=${id(offer.offerId)}))`)); }
function cleanup() {
  for (const fixture of owned) {
    const key=id(fixture.offerId);
    // Only exact generated IDs, only this run's known seller/SKU prefix, never unrelated carts/orders.
    const valid=psql(`SELECT CASE WHEN EXISTS(SELECT 1 FROM offer.offers WHERE offer_id=${key} AND (seller_party_id<>${id(SELLER)} OR seller_sku IS NULL OR seller_sku NOT LIKE ${quote(prefix+"%")})) THEN 'bad' WHEN EXISTS(SELECT 1 FROM cart.cart_lines WHERE offer_id=${key}) OR EXISTS(SELECT 1 FROM "order".order_lines WHERE offer_id=${key}) OR EXISTS(SELECT 1 FROM inventory.stock_positions WHERE offer_id=${key}) OR EXISTS(SELECT 1 FROM promotion.promotions WHERE offer_id=${key}) OR EXISTS(SELECT 1 FROM promotion.merchandising_campaign_offers WHERE seller_offer_id=${key}) OR EXISTS(SELECT 1 FROM tax.offer_classifications WHERE offer_id=${key}) THEN 'bad' ELSE 'ok' END`);
    assert.equal(valid,"ok","Unexpected fixture dependency: stop cleanup without touching owner data");
    psql(`BEGIN; DELETE FROM pricing.offer_price_changes WHERE offer_id=${key}; DELETE FROM pricing.prices WHERE offer_id=${key}; DELETE FROM offer.offer_shipping_methods WHERE offer_id=${key}; DELETE FROM offer.offer_history WHERE offer_id=${key}; DELETE FROM offer.outbox_messages WHERE payload::text LIKE ${quote("%"+fixture.offerId+"%")}; DELETE FROM offer.offers WHERE offer_id=${key}; DELETE FROM offer.reference_fences WHERE offer_id=${key}; COMMIT;`);
    assert.equal(psql(`SELECT count(*) FROM offer.offers WHERE offer_id=${key}`),"0");
  }
}
module.exports={start,create,call,price,del,state,getFence,cleanup,psql,id,prefix,SELLER};
