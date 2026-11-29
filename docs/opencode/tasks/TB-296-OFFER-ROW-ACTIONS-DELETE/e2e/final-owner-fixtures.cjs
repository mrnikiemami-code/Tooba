// Shared exact-ID fixtures for the final remaining owner-dependency cases.
const assert=require("node:assert/strict");
const crypto=require("node:crypto");
const path=require("node:path");
const {execFileSync}=require("node:child_process");
const F=require("./final-fixtures.cjs");
const STANDARD="01a16f43-6b4a-7000-8670-4c16e14c6345";
function owner(mode,offer,extra){
  assert.equal(process.env.TB296_DEV_VERIFIED,"1");
  assert.equal(process.env.TB296_DEV_EDITION,"SingleStore");
  assert.ok(process.env.TB296_DEV_CONNECTION,"Supply verified DEV connection in environment");
  const args=["run","--project",path.join(__dirname,"fixture-cli","FixtureTool.csproj"),"--no-build","--",mode,offer.offerId,offer.sku,F.SELLER];
  if(extra)args.push(extra);
  return execFileSync("dotnet",args,{encoding:"utf8",timeout:90000}).trim();
}
async function stock(offer){
  const locations=await F.call("/v1/admin/offers/inventory-locations");
  assert.equal(locations.status,200);
  const locationId=locations.json[0]?.locationId; assert.ok(locationId);
  const p=await F.call("/v1/admin/offers/"+offer.offerId+"/inventory/positions","POST",{locationId});
  assert.equal(p.status,200,JSON.stringify(p.json));
  const detail=await F.call("/v1/admin/offers/"+offer.offerId); assert.equal(detail.status,200);
  const row=detail.json.inventoryLocations.find(x=>x.stockItemId===p.json.stockItemId); assert.ok(row);
  const set=await F.call("/v1/admin/offers/"+offer.offerId+"/inventory","PUT",{onHand:5,reason:"TB296 final fixture",stockItemId:row.stockItemId,expectedVersion:row.revision,operationId:crypto.randomUUID()});
  assert.equal(set.status,200,JSON.stringify(set.json));
  return row.stockItemId;
}
async function auto(offer){
  const detail=await F.call("/v1/admin/offers/"+offer.offerId); assert.equal(detail.status,200);
  const r=await F.call("/v1/admin/offers/"+offer.offerId+"/fulfillment","PUT",{responsibility:"Platform",shippingTypeId:STANDARD,shippingMode:"Automatic",expectedVersion:detail.json.offerRevision});
  assert.equal(r.status,200,JSON.stringify(r.json));
}
async function protectedDelete(offer){
  const detail=await F.call("/v1/admin/offers/"+offer.offerId); assert.equal(detail.status,200);
  offer.revision=detail.json.offerRevision;
  const before=F.state(offer), response=await F.del(offer), after=F.state(offer);
  assert.equal(response.status,409,JSON.stringify(response.json));
  assert.equal(response.json.errorCode,"offer.delete.protected");
  assert.deepEqual(after,before,"denial must not mutate Offer/history/fence/price");
}
function cleanOwnerRows(offer){
  const k=F.id(offer.offerId);
  assert.equal(F.psql("SELECT count(*) FROM offer.offers WHERE offer_id="+k+" AND seller_party_id="+F.id(F.SELLER)+" AND seller_sku='"+offer.sku+"'"),"1");
  assert.equal(F.psql("SELECT count(*) FROM cart.cart_lines WHERE offer_id="+k),"0");
  assert.equal(F.psql('SELECT count(*) FROM "order".order_lines WHERE offer_id='+k),"0");
  const stocks=F.psql("SELECT stock_item_id FROM inventory.stock_positions WHERE offer_id="+k).split("\n").filter(Boolean);
  const reservations=F.psql("SELECT r.reservation_id FROM inventory.reservations r JOIN inventory.stock_positions s ON s.stock_item_id=r.stock_item_id WHERE s.offer_id="+k).split("\n").filter(Boolean);
  const promos=F.psql("SELECT promotion_id FROM promotion.promotions WHERE offer_id="+k).split("\n").filter(Boolean);
  const campaigns=F.psql("SELECT campaign_id FROM promotion.merchandising_campaign_offers WHERE seller_offer_id="+k).split("\n").filter(Boolean);
  const ids=[offer.offerId,...stocks,...reservations,...promos,...campaigns]; ids.forEach(F.id);
  const payload=ids.map(v=>"payload::text LIKE '%"+v+"%'").join(" OR ");
  F.psql("BEGIN; DELETE FROM inventory.reservation_consumptions WHERE stock_item_id IN (SELECT stock_item_id FROM inventory.stock_positions WHERE offer_id="+k+"); DELETE FROM inventory.reservations WHERE stock_item_id IN (SELECT stock_item_id FROM inventory.stock_positions WHERE offer_id="+k+"); DELETE FROM inventory.offer_inventory_changes WHERE offer_id="+k+"; DELETE FROM inventory.offer_allocations WHERE offer_id="+k+"; DELETE FROM inventory.stock_positions WHERE offer_id="+k+"; DELETE FROM tax.offer_classifications WHERE offer_id="+k+"; DELETE FROM promotion.promotions WHERE offer_id="+k+"; DELETE FROM promotion.merchandising_campaign_offers WHERE seller_offer_id="+k+"; DELETE FROM cart.offer_usage_facts WHERE offer_id="+k+"; DELETE FROM inventory.outbox_messages WHERE "+payload+"; DELETE FROM promotion.outbox_messages WHERE "+payload+"; COMMIT;");
}
module.exports={owner,stock,auto,protectedDelete,cleanOwnerRows};
