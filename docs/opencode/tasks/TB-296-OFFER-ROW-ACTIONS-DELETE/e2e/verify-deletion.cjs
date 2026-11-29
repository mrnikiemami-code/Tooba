// TB-296 row-actions delete — D01-D09 real HTTP/PostgreSQL. Test-only, owned fixtures, exact cleanup.
process.env.P1C_PSQL = process.env.P1C_PSQL || "D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TB-296-P1-C-INTEGRATION/p1c-psql.exe";
const L = require("D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TB-296-P1-C-INTEGRATION/finalacceptance-d2-lib.cjs");
const { execFileSync } = require("node:child_process");
const crypto = require("node:crypto");
const fs = require("node:fs");
const path = require("node:path");
const HOST = "http://127.0.0.1:5088";
const ADMIN = "01a036c2-970e-7000-8eb7-94bf5cc2d8db";
const SELLER_A = "01a030d1-40db-7000-b90c-a0705133f0eb";
const ACTOR_B = "01a03628-3f68-7000-844d-99f1cadb54b0";
const SELLER_B = "01a030d1-40cb-7000-8abe-6d31739956c5";
const VARIANT = "01a05387-fe75-7000-886e-00fa7e00bbfb";
const VARIANT_B = "004dd892-61cc-486b-ba2f-1f245039835a";
const VARIANT_C = "00b77ede-39fc-4e9f-ab76-fbcc4f6c81a5";
const ledger = [];
const rec = (id, result, facts) => { ledger.push({ testId:id, result, facts }); console.log(id, result, JSON.stringify(facts)); };
function psql(q){ return execFileSync("docker",["exec","postgres-db","psql","-U","admin","-d","tooba_alpha","-tA","-v","ON_ERROR_STOP=1","-c",q],{encoding:"utf8",timeout:30000}).trim(); }
const quote = s => "'" + String(s).replaceAll("'","''") + "'";
let actor = ADMIN;
async function call(route, method="GET", body, headers={}) {
  const r = await fetch(HOST+route,{method,headers:{"Accept-Language":"fa",...(body?{"Content-Type":"application/json"}:{}),...headers},body:body?JSON.stringify(body):undefined});
  const raw = await r.text(); let json=null; try { json=raw?JSON.parse(raw):null; } catch {}
  return { status:r.status, json, text:raw };
}
const admin = { "X-Tooba-Dev-Actor-User-Id": ADMIN };
async function createOffer(status="Draft", variant=VARIANT) {
  const sku = "TB296-DEL-" + crypto.randomUUID().slice(0,8);
  const r = await call("/v1/admin/offers","POST",{sellerPartyId:SELLER_A,catalogVariantId:variant,channel:"Marketplace",sellerSku:sku,status,requestId:"TB296-DEL-"+crypto.randomUUID()},admin);
  if (r.status!==201) throw new Error("create "+r.status+" "+r.text);
  const d = (await call(`/v1/admin/offers/${r.json.offerId}`, "GET", undefined, admin)).json;
  return { offerId:r.json.offerId, sku, revision:d.offerRevision };
}
async function price(offerId) {
  const p = await call(`/v1/admin/offers/${offerId}/price`,"PUT",{amount:100000,currency:null,market:null,expectedVersion:"absent",operationId:crypto.randomUUID()},admin);
  if (p.status!==200) throw new Error("price "+p.status+" "+p.text);
}
async function stock(offerId) {
  const locations = (await call("/v1/admin/offers/inventory-locations","GET",undefined,admin)).json;
  const locationId = Array.isArray(locations) ? locations[0]?.locationId : null;
  if (!locationId) throw new Error("no inventory location");
  const pos = await call(`/v1/admin/offers/${offerId}/inventory/positions`,"POST",{locationId},admin);
  if (pos.status !== 200) throw new Error("position "+pos.status+" "+pos.text);
  const d = (await call(`/v1/admin/offers/${offerId}`,"GET",undefined,admin)).json;
  const row = d.inventoryLocations.find(x => x.stockItemId === pos.json.stockItemId);
  const inv = await call(`/v1/admin/offers/${offerId}/inventory`,"PUT",{onHand:5,reason:"TB296 delete test",stockItemId:row.stockItemId,expectedVersion:row.revision,operationId:crypto.randomUUID()},admin);
  if (inv.status !== 200) throw new Error("inventory "+inv.status+" "+inv.text);
}
async function del(offerId, revision, opId, headers=admin) {
  return call(`/v1/admin/offers/${offerId}/delete`,"POST",{expectedVersion:revision,operationId:opId||crypto.randomUUID(),sellerPartyId:SELLER_A},headers);
}
function freeVariants(n){ return JSON.parse(psql(`select coalesce(json_agg(v.variant_id),'[]'::json) from (select v.variant_id from catalog.variants v join catalog.products p on p.product_id=v.product_id where v.status='Published' and p.quantity_decimal_places=0 and not exists (select 1 from offer.offers o where o.catalog_variant_id=v.variant_id) order by v.variant_id limit ${n}) v`)); }
function fence(id){ return JSON.parse(psql(`select json_build_object('epoch',coverage_epoch,'protected',protected_at is not null,'deleted',deleted_at is not null,'op',deletion_operation_id) from offer.reference_fences where offer_id=${quote(id)}`)); }
function cleanupOffer(id){ psql(`BEGIN; delete from inventory.reservations where stock_item_id in (select stock_item_id from inventory.stock_positions where offer_id=${quote(id)}); delete from inventory.offer_inventory_changes where offer_id=${quote(id)}; delete from inventory.offer_allocations where offer_id=${quote(id)}; delete from inventory.stock_positions where offer_id=${quote(id)}; delete from pricing.offer_price_changes where offer_id=${quote(id)}; delete from pricing.prices where offer_id=${quote(id)}; delete from offer.offer_shipping_methods where offer_id=${quote(id)}; delete from offer.offer_history where offer_id=${quote(id)}; delete from offer.outbox_messages where payload::text like ${quote("%"+id+"%")}; delete from offer.offers where offer_id=${quote(id)}; delete from offer.reference_fences where offer_id=${quote(id)}; COMMIT;`); }
(async()=>{
  const created=[];
  const ownedCarts=[]; let customer=null;
  try {
    // D01 bare Draft
    const d1=await createOffer("Draft"); created.push(d1.offerId);
    const f1=fence(d1.offerId);
    const r1=await del(d1.offerId, d1.revision);
    const after1=psql(`select (select count(*) from offer.offers where offer_id=${quote(d1.offerId)})||'|'||(select count(*) from offer.offer_history where offer_id=${quote(d1.offerId)})||'|'||(select deleted_at is not null from offer.reference_fences where offer_id=${quote(d1.offerId)})`);
    rec("D01", r1.status===200 && r1.json?.status==="deleted" && f1.epoch===1 && after1.startsWith("0|") && !after1.endsWith("|f") ? "PASS":"FAIL", {offerId:d1.offerId, revision:d1.revision, fence:f1, deleteStatus:r1.status, deleteBody:r1.json, after:after1});

    // D02 bare Active
    const d2=await createOffer("Active"); created.push(d2.offerId);
    const f2=fence(d2.offerId);
    const r2=await del(d2.offerId, d2.revision);
    rec("D02", r2.status===200 && r2.json?.status==="deleted" && f2.epoch===1 ? "PASS":"FAIL", {offerId:d2.offerId, fence:f2, deleteStatus:r2.status, deleteBody:r2.json});

    customer=await L.registerCustomer("tb296-del");
    // D03 current cart blocks (priced offer so the cart write succeeds; Cart admission sets protected_at)
    const d3=await createOffer("Active"); created.push(d3.offerId); await price(d3.offerId); await stock(d3.offerId);
    const cart3=await L.createCartWithLine(customer,d3.offerId,1); ownedCarts.push(cart3.cartId);
    const f3=fence(d3.offerId), usage3=psql(`select count(*) from cart.offer_usage_facts where offer_id=${quote(d3.offerId)}`);
    const r3=await del(d3.offerId, d3.revision);
    const exists3=psql(`select count(*) from offer.offers where offer_id=${quote(d3.offerId)}`);
    rec("D03", f3.protected===true && usage3!=="0" && r3.status>=400 && exists3==="1" ? "PASS":"FAIL", {offerId:d3.offerId, fence:f3, usageFact:usage3, deleteStatus:r3.status, error:r3.json?.errorCode, offerExists:exists3});

    // D04 historic removed cart blocks (positive fact remains after line removal)
    const line4=psql(`select line_id from cart.cart_lines where cart_id=${quote(cart3.cartId)} and offer_id=${quote(d3.offerId)} limit 1`);
    const curVer4=psql(`select version from cart.carts where cart_id=${quote(cart3.cartId)}`);
    const remove4=await call(`/v1/storefront/cart/${cart3.cartId}/lines/${line4}`,"DELETE",undefined,{"X-Tooba-Guest-Secret":cart3.secret,"X-Tooba-Cart-Version":String(curVer4)});
    const usage4=psql(`select count(*) from cart.offer_usage_facts where offer_id=${quote(d3.offerId)}`);
    const r4=await del(d3.offerId, d3.revision);
    rec("D04", (remove4.status===200||remove4.status===204) && usage4!=="0" && r4.status>=400 ? "PASS":"FAIL", {offerId:d3.offerId, removeStatus:remove4.status, usageFact:usage4, deleteStatus:r4.status, error:r4.json?.errorCode});

    // D05 durable order reference blocks (existing order line; no order/history change)
    const orderOffer=psql(`select offer_id from "order".order_lines limit 1`);
    const orderRev=(await call(`/v1/admin/offers/${orderOffer}`,"GET",undefined,admin)).json?.offerRevision;
    const orderLinesBefore=psql(`select count(*) from "order".order_lines where offer_id=${quote(orderOffer)}`);
    const histBefore=psql(`select count(*) from offer.offer_history where offer_id=${quote(orderOffer)}`);
    const r5=orderRev?await del(orderOffer,orderRev):{status:0,json:null};
    const orderLinesAfter=psql(`select count(*) from "order".order_lines where offer_id=${quote(orderOffer)}`);
    const histAfter=psql(`select count(*) from offer.offer_history where offer_id=${quote(orderOffer)}`);
    rec("D05", r5.status>=400 && orderLinesBefore===orderLinesAfter && histBefore===histAfter ? "PASS":"FAIL", {offerId:orderOffer, deleteStatus:r5.status, error:r5.json?.errorCode, orderLinesBefore, orderLinesAfter, histBefore, histAfter});

    // D06 inventory/pricing reference blocks
    const d6=await createOffer("Draft", VARIANT_B); created.push(d6.offerId); await price(d6.offerId);
    const priceId=psql(`select price_id from pricing.prices where offer_id=${quote(d6.offerId)} limit 1`);
    const r6=await del(d6.offerId, d6.revision);
    rec("D06", r6.status>=400 && priceId!=="" && psql(`select count(*) from offer.offers where offer_id=${quote(d6.offerId)}`)==="1" ? "PASS":"FAIL", {offerId:d6.offerId, priceId, deleteStatus:r6.status, error:r6.json?.errorCode});
    // D07 concurrent add-to-cart vs delete: exactly one safe outcome, no dangling line
    cleanupOffer(d3.offerId); cleanupOffer(d6.offerId);
    const d7=await createOffer("Active", VARIANT); created.push(d7.offerId); await price(d7.offerId); await stock(d7.offerId);
    const raw7=await call("/v1/storefront/cart","POST",null,{...customer.auth});
    const id7=L.uuid(raw7.json?.cartId);
    const m7=await call("/v1/storefront/cart/merge","POST",{cartId:id7},{...customer.auth,"X-Tooba-Guest-Secret":raw7.json?.guestSecret});
    const c7=L.uuid(m7.json?.cartId ?? id7); const v7=m7.json?.version ?? raw7.json?.version;
    ownedCarts.push(c7,id7);
    const [add7,del7]=await Promise.all([
      call(`/v1/storefront/cart/${c7}/lines`,"POST",{offerId:d7.offerId,quantity:1},{...customer.auth,"X-Tooba-Cart-Version":String(v7)}),
      del(d7.offerId,d7.revision),
    ]);
    const exists7=psql(`select count(*) from offer.offers where offer_id=${quote(d7.offerId)}`);
    const lines7=psql(`select count(*) from cart.cart_lines where offer_id=${quote(d7.offerId)}`);
    rec("D07", ((exists7==="1"&&lines7==="1")||(exists7==="0"&&lines7==="0")) && !(exists7==="0"&&lines7!=="0") ? "PASS":"FAIL",
      {offerId:d7.offerId, addStatus:add7.status, addError:add7.json?.errorCode, deleteStatus:del7.status, deleteError:del7.json?.errorCode, offerExists:exists7, cartLines:lines7});
    cleanupOffer(d7.offerId);

    // D08 stale revision, replay, unauthenticated and cross-seller denial
    const d8=await createOffer("Draft", VARIANT_B); created.push(d8.offerId);
    const stale=await del(d8.offerId,"2000-01-01T00:00:00Z",crypto.randomUUID());
    const op8=crypto.randomUUID();
    const ok8=await del(d8.offerId,d8.revision,op8);
    const replay8=await del(d8.offerId,d8.revision,op8);
    const free8=freeVariants(1); const d8b=await createOffer("Draft", free8[0]); created.push(d8b.offerId);
    const unauth=await call(`/v1/admin/offers/${d8b.offerId}/delete`,"POST",{expectedVersion:d8b.revision,operationId:crypto.randomUUID()},{});
    const cross=await call(`/v1/seller/offers/${d8b.offerId}/delete`,"POST",{expectedVersion:d8b.revision,operationId:crypto.randomUUID()},{"X-Tooba-Dev-Actor-User-Id":ACTOR_B,"X-Tooba-Seller-Party-Id":SELLER_B});
    const exists8b=psql(`select count(*) from offer.offers where offer_id=${quote(d8b.offerId)}`);
    rec("D08", stale.status===409 && ok8.status===200 && ok8.json?.status==="deleted"
      && replay8.status===200 && replay8.json?.status==="replayed"
      && unauth.status===401 && (cross.status===403||cross.status===404) && exists8b==="1" ? "PASS":"FAIL",
      {staleStatus:stale.status, staleError:stale.json?.errorCode, deleteStatus:ok8.status, replayStatus:replay8.status, replayBody:replay8.json, unauthStatus:unauth.status, crossStatus:cross.status, crossError:cross.json?.errorCode, crossOfferExists:exists8b});
    cleanupOffer(d8b.offerId);

    // D09 mixed bulk, dedup and bound
    const free9=freeVariants(3);
    const d9bare=await createOffer("Draft", free9[0]); created.push(d9bare.offerId);
    const d9gone=await createOffer("Draft", free9[1]); created.push(d9gone.offerId); await del(d9gone.offerId,d9gone.revision);
    const d9prot=await createOffer("Active", free9[2]); created.push(d9prot.offerId); await price(d9prot.offerId); await stock(d9prot.offerId);
    const c9=await L.createCartWithLine(customer,d9prot.offerId,1); ownedCarts.push(c9.cartId);
    const bulk9=await call("/v1/admin/offers/delete-bulk","POST",{items:[
      {offerId:d9gone.offerId,expectedVersion:d9gone.revision},
      {offerId:d9prot.offerId,expectedVersion:d9prot.revision},
      {offerId:d9bare.offerId,expectedVersion:d9bare.revision},
      {offerId:d9bare.offerId,expectedVersion:d9bare.revision},
    ]},admin);
    const rows9=Array.isArray(bulk9.json?.items)?bulk9.json.items:[];
    const by9=(id)=>rows9.find(x=>x.offerId===id);
    const tooMany=await call("/v1/admin/offers/delete-bulk","POST",{items:Array.from({length:101},()=>({offerId:d9bare.offerId,expectedVersion:d9bare.revision}))},admin);
    rec("D09", bulk9.status===200 && rows9.length===3 && by9(d9gone.offerId)?.status==="not_found"
      && by9(d9prot.offerId)?.status==="failed" && by9(d9prot.offerId)?.errorCode==="offer.delete.protected"
      && by9(d9bare.offerId)?.status==="deleted" && tooMany.status===400 ? "PASS":"FAIL",
      {bulkStatus:bulk9.status, rows:rows9, tooManyStatus:tooMany.status});
    cleanupOffer(d9prot.offerId);  } finally {
    for(const id of created) cleanupOffer(id);
    if(customer) L.cleanupOwned({cartIds:ownedCarts,checkoutIds:[crypto.randomUUID()],userId:customer.userId});
    rec("CLEANUP-D01-D06", psql(`select count(*) from offer.offers where seller_sku like 'TB296-DEL-%'`)+"|"+psql(`select count(*) from cart.carts where created_at>now()-interval '30 minutes'`), {});
    fs.writeFileSync(path.join(__dirname,"deletion-ledger.json"),JSON.stringify({ledger},null,2));
    console.log("LEDGER",path.join(__dirname,"deletion-ledger.json"));
  }
})().catch(e=>{console.error("FATAL",e);process.exitCode=1;});
