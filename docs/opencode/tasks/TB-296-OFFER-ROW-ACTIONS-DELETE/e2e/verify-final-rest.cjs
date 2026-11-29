// TB-296 final candidate — remaining D01-D04/D06/D08/D09 HTTP+PG. Reuses architect final fixtures.
const assert=require("node:assert/strict");
const crypto=require("node:crypto");
const F=require("./final-fixtures.cjs");
const L=require("../../TB-296-P1-C-INTEGRATION/finalacceptance-d2-lib.cjs");
const STANDARD="01a16f43-6b4a-7000-8670-4c16e14c6345";
const POST="01a16eeb-70b3-7000-87c2-564c82835496";
const SELLER_B="01a030d1-40cb-7000-8abe-6d31739956c5", ACTOR_B="01a03628-3f68-7000-844d-99f1cadb54b0";
const rec=(id,status,facts)=>{console.log(id,status,JSON.stringify(facts));results.push({id,status,facts});};
const results=[]; const created=[];
const q=v=>"'" + String(v).replaceAll("'","''") + "'";
async function make(status,suffix){ const f=await F.create(status,suffix); created.push(f); return f; }
async function setAuto(offer){
  const d=(await F.call("/v1/admin/offers/"+offer.offerId)).json;
  const r=await F.call("/v1/admin/offers/"+offer.offerId+"/fulfillment","PUT",{responsibility:"Platform",shippingTypeId:STANDARD,shippingMode:"Automatic",expectedVersion:d.offerRevision});
  assert.equal(r.status,200,JSON.stringify(r.json));
}
async function setSpecific(offer){
  const d=(await F.call("/v1/admin/offers/"+offer.offerId)).json;
  const r=await F.call("/v1/admin/offers/"+offer.offerId+"/fulfillment","PUT",{responsibility:"Platform",shippingTypeId:STANDARD,shippingMode:"Specific",shippingMethodIds:[POST],expectedVersion:d.offerRevision});
  assert.equal(r.status,200,JSON.stringify(r.json));
}
async function stock(offer){
  const locations=(await F.call("/v1/admin/offers/inventory-locations")).json;
  const locationId=Array.isArray(locations)?locations[0]?.locationId:null; assert.ok(locationId);
  const p=await F.call("/v1/admin/offers/"+offer.offerId+"/inventory/positions","POST",{locationId});
  assert.equal(p.status,200,JSON.stringify(p.json));
  const d=(await F.call("/v1/admin/offers/"+offer.offerId)).json;
  const row=d.inventoryLocations.find(x=>x.stockItemId===p.json.stockItemId);
  const r=await F.call("/v1/admin/offers/"+offer.offerId+"/inventory","PUT",{onHand:5,reason:"TB296 final",stockItemId:row.stockItemId,expectedVersion:row.revision,operationId:crypto.randomUUID()});
  assert.equal(r.status,200,JSON.stringify(r.json));
}
async function shipGroups(cartId,version,methodCode,date,window){
  return F.call("/v1/storefront/shipping/selection","PUT",{cartId,expectedCartVersion:version,recipientName:"TB296 Final",contactMobile:"09120000000",provinceName:"تهران",cityName:"تهران",postalAddress:"TB296 final address",postalCode:"1234567890",savedAddressId:null,firstName:"TB296",lastName:"Final",shippingMethodCode:methodCode,selectedDeliveryDate:date,selectedDeliveryTimeWindow:window,customerNote:null});
}
(async()=>{
  await F.start();
  const carts=[]; let customer=null, checkoutId=null;
  try {
    // D01 bare Draft
    const d1=await make("Draft","d01");
    const before1=F.state(d1);
    const r1=await F.del(d1);
    const after1=F.state(d1);
    rec("D01", r1.status===200 && r1.json.status==="deleted" && after1.offer===0 && after1.history===before1.history && after1.fence.deleted && after1.price===0 ? "PASS":"FAIL", {before:before1,after:after1,delete:r1.status});

    // D02 bare Active + Offer-owned shipping link (cascade only)
    const d2=await make("Active","d02");
    await setSpecific(d2);
    d2.revision=(await F.call("/v1/admin/offers/"+d2.offerId)).json.offerRevision;
    const linksBefore=Number(F.psql(`select count(*) from offer.offer_shipping_methods where offer_id=${F.id(d2.offerId)}`));
    const before2=F.state(d2);
    const r2=await F.del(d2);
    const after2=F.state(d2);
    const linksAfter=Number(F.psql(`select count(*) from offer.offer_shipping_methods where offer_id=${F.id(d2.offerId)}`));
    rec("D02", r2.status===200 && after2.offer===0 && linksBefore>=1 && linksAfter===0 && after2.history===before2.history ? "PASS":"FAIL", {linksBefore,linksAfter,before:before2,after:after2,delete:r2.status});

    // D03/D04 sellable offer -> Cart current then removed history
    customer=await L.registerCustomer("tb296-final-rest");
    const d3=await make("Active","d03"); await F.price(d3); await stock(d3); await setAuto(d3);
    const base=await L.createCartWithLine(customer,d3.offerId,1); carts.push(base.cartId);
    const fence3=F.getFence(d3.offerId); const usage3=F.psql(`select count(*) from cart.offer_usage_facts where offer_id=${F.id(d3.offerId)}`);
    const r3=await F.del(d3);
    rec("D03", fence3.protected && usage3!=="0" && r3.status===409 && r3.json.errorCode==="offer.delete.protected" && F.state(d3).offer===1 ? "PASS":"FAIL", {fence:fence3,usageFact:usage3,delete:r3.status,error:r3.json.errorCode});
    const line=Number(F.psql(`select count(*) from cart.cart_lines where cart_id=${q(base.cartId)}`));
    const lineId=F.psql(`select line_id from cart.cart_lines where cart_id=${q(base.cartId)} limit 1`);
    const version=Number(F.psql(`select version from cart.carts where cart_id=${q(base.cartId)}`));
    let removeStatus=0;
    if(lineId){ const rr=await fetch("http://127.0.0.1:5088/v1/storefront/cart/"+base.cartId+"/lines/"+lineId,{method:"DELETE",headers:{"X-Tooba-Guest-Secret":base.secret,"X-Tooba-Cart-Version":String(version)}}); removeStatus=rr.status; }
    const usage4=F.psql(`select count(*) from cart.offer_usage_facts where offer_id=${F.id(d3.offerId)}`);
    const r4=await F.del(d3);
    rec("D04", removeStatus>=200 && removeStatus<300 && usage4!=="0" && r4.status===409 && F.state(d3).offer===1 ? "PASS":"FAIL", {removeStatus,usageFact:usage4,delete:r4.status,error:r4.json.errorCode});

    // D05 real synthetic order: order line protects the epoch-2 Offer
    const d5=await make("Active","d05"); await F.price(d5); await stock(d5); await setAuto(d5);
    const c5raw=await fetch("http://127.0.0.1:5088/v1/storefront/cart",{method:"POST",headers:{...customer.auth}}); const c5j=await c5raw.json();
    const c5merge=await fetch("http://127.0.0.1:5088/v1/storefront/cart/merge",{method:"POST",headers:{...customer.auth,"X-Tooba-Guest-Secret":c5j.guestSecret,"Content-Type":"application/json"},body:JSON.stringify({cartId:c5j.cartId})}); const c5m=await c5merge.json();
    const base5={cartId:c5m.cartId??c5j.cartId,secret:null,cartVersion:c5m.version};
    const c5add=await fetch("http://127.0.0.1:5088/v1/storefront/cart/"+base5.cartId+"/lines",{method:"POST",headers:{...customer.auth,"X-Tooba-Cart-Version":String(base5.cartVersion),"Content-Type":"application/json"},body:JSON.stringify({offerId:d5.offerId,quantity:1})}); const c5a=await c5add.json(); base5.cartVersion=c5a.version; carts.push(base5.cartId,c5j.cartId);
    const p5=await fetch("http://127.0.0.1:5088/v1/storefront/shipping/projection",{method:"POST",headers:{...customer.auth,"Content-Type":"application/json","Accept-Language":"fa"},body:JSON.stringify({cartId:base5.cartId,provinceName:"تهران",cityName:"تهران",language:"fa",methodCode:"tipax:express"})});
    const p5b=await p5.json().catch(()=>null);
    const date5=p5b?.deliveryDates?.[0]?.value??p5b?.minimumDeliveryDate, win5=p5b?.deliveryTimeWindows?.[0]?.value??"9-12";
    const s5=await fetch("http://127.0.0.1:5088/v1/storefront/shipping/selection",{method:"PUT",headers:{...customer.auth,"Content-Type":"application/json","Accept-Language":"fa"},body:JSON.stringify({cartId:base5.cartId,expectedCartVersion:base5.cartVersion,recipientName:"TB296 Final",contactMobile:"09120000000",provinceName:"تهران",cityName:"تهران",postalAddress:"TB296 final address",postalCode:"1234567890",savedAddressId:null,firstName:"TB296",lastName:"Final",shippingMethodCode:"tipax:express",selectedDeliveryDate:date5,selectedDeliveryTimeWindow:win5,customerNote:null})});
    const s5b=await s5.json().catch(()=>null);
    let c5=null,c5b=null;
    if(s5.status===200){ c5=await fetch("http://127.0.0.1:5088/v1/storefront/shipping/commit",{method:"POST",headers:{...customer.auth,"Content-Type":"application/json","Accept-Language":"fa"},body:JSON.stringify({cartId:base5.cartId,expectedCartVersion:base5.cartVersion,idempotencyKey:"TB296-d05-"+crypto.randomUUID()})}); c5b=await c5.json().catch(()=>null); if(c5.status===200&&c5b?.checkoutId) checkoutId=c5b.checkoutId; }
    const orderLines=F.psql(`select count(*) from "order".order_lines where offer_id=${F.id(d5.offerId)}`);
    const r5=await F.del(d5);
    const orderLinesAfter=F.psql(`select count(*) from "order".order_lines where offer_id=${F.id(d5.offerId)}`);
    rec("D05", s5.status===200 && c5?.status===200 && orderLines!=="0" && r5.status===409 && r5.json.errorCode==="offer.delete.protected" && orderLinesAfter===orderLines && F.state(d5).offer===1 ? "PASS":"FAIL", {projection:p5.status,selection:s5.status,selectionError:s5b?.errorCode,commit:c5?.status,commitError:c5b?.errorCode,orderLines,delete:r5.status,deleteError:r5.json?.errorCode,orderLinesAfter});    // D06 price-only (isolated) and position-only (isolated)
    const d6p=await make("Draft","d06p"); const pr=await F.price(d6p);
    const r6p=await F.del(d6p);
    rec("D06-price", pr.status===200 && r6p.status===409 && r6p.json.errorCode==="offer.delete.protected" && F.state(d6p).offer===1 && F.state(d6p).price===1 ? "PASS":"FAIL", {price:pr.status,delete:r6p.status,error:r6p.json.errorCode});
    const d6s=await make("Draft","d06s"); await stock(d6s);
    const r6s=await F.del(d6s);
    rec("D06-position", r6s.status===409 && r6s.json.errorCode==="offer.delete.protected" && F.state(d6s).offer===1 ? "PASS":"FAIL", {delete:r6s.status,error:r6s.json.errorCode});

    // D08 stale/replay/unauth/cross-seller/view-only
    const d8=await make("Draft","d08");
    const stale=await F.call("/v1/admin/offers/"+d8.offerId+"/delete","POST",{sellerPartyId:F.SELLER,expectedVersion:"2000-01-01T00:00:00Z",operationId:crypto.randomUUID()});
    const op=crypto.randomUUID(); const ok=await F.del(d8,op); const replay=await F.del(d8,op);
    const d8b=await make("Draft","d08b");
    const unauth=await fetch("http://127.0.0.1:5088/v1/admin/offers/"+d8b.offerId+"/delete",{method:"POST",headers:{"Content-Type":"application/json","Accept-Language":"fa"},body:JSON.stringify({sellerPartyId:F.SELLER,expectedVersion:d8b.revision,operationId:crypto.randomUUID()})});
    const cross=await fetch("http://127.0.0.1:5088/v1/seller/offers/"+d8b.offerId+"/delete",{method:"POST",headers:{"Content-Type":"application/json","Accept-Language":"fa","X-Tooba-Dev-Actor-User-Id":ACTOR_B,"X-Tooba-Seller-Party-Id":SELLER_B},body:JSON.stringify({expectedVersion:d8b.revision,operationId:crypto.randomUUID()})});
    const viewOnlyActor=customer.userId;
    const viewOnly=await fetch("http://127.0.0.1:5088/v1/admin/offers/"+d8b.offerId+"/delete",{method:"POST",headers:{"Content-Type":"application/json","Accept-Language":"fa","X-Tooba-Dev-Actor-User-Id":viewOnlyActor},body:JSON.stringify({sellerPartyId:F.SELLER,expectedVersion:d8b.revision,operationId:crypto.randomUUID()})});
    const exists8=F.state(d8b).offer;
    rec("D08", stale.status===409 && ok.status===200 && replay.status===200 && replay.json.status==="replayed" && unauth.status===401 && cross.status===404 && (viewOnly.status===401||viewOnly.status===403) && exists8===1 ? "PASS":"FAIL", {stale:stale.status,delete:ok.status,replay:replay.status,unauth:unauth.status,cross:cross.status,viewOnly:viewOnly.status,offerExists:exists8});

    // D09 mixed bulk count/dedup/cleanup
    const bare=await make("Draft","d09b");
    const gone=await make("Draft","d09g"); const goneOp=crypto.randomUUID(); await F.del(gone,goneOp);
    const prot=await make("Draft","d09p"); await F.price(prot);
    const bulk=await F.call("/v1/admin/offers/delete-bulk","POST",{items:[
      {offerId:gone.offerId,sellerPartyId:F.SELLER,expectedVersion:gone.revision,operationId:goneOp},
      {offerId:prot.offerId,sellerPartyId:F.SELLER,expectedVersion:prot.revision},
      {offerId:bare.offerId,sellerPartyId:F.SELLER,expectedVersion:bare.revision},
      {offerId:bare.offerId,sellerPartyId:F.SELLER,expectedVersion:bare.revision},
    ]});
    const rows=Array.isArray(bulk.json?.items)?bulk.json.items:[];
    const by=id=>rows.find(x=>x.offerId===id);
    rec("D09", bulk.status===200 && rows.length===3 && (by(gone.offerId)?.status==="replayed"||by(gone.offerId)?.status==="not_found") && by(prot.offerId)?.status==="failed" && by(prot.offerId)?.errorCode==="offer.delete.protected" && by(bare.offerId)?.status==="deleted" && F.state(bare).offer===0 ? "PASS":"FAIL", {rows});
  } finally {
    if(customer) L.cleanupOwned({cartIds:carts,checkoutIds:checkoutId?[checkoutId]:[crypto.randomUUID()],userId:customer.userId});
    // test-owned usage facts + positions before fixture cleanup
    for(const fixture of created) {
      F.psql(`delete from cart.offer_usage_facts where offer_id=${F.id(fixture.offerId)}`);
      F.psql(`delete from inventory.reservations where stock_item_id in (select stock_item_id from inventory.stock_positions where offer_id=${F.id(fixture.offerId)})`);
      F.psql(`delete from inventory.offer_inventory_changes where offer_id=${F.id(fixture.offerId)}`);
      F.psql(`delete from inventory.offer_allocations where offer_id=${F.id(fixture.offerId)}`);
      F.psql(`delete from inventory.stock_positions where offer_id=${F.id(fixture.offerId)}`);
    }
    F.cleanup();
    const residual=F.psql(`select count(*) from offer.offers where seller_sku like ${q(F.prefix+"%")}`);
    rec("CLEANUP", residual==="0"?"PASS":"FAIL",{residual});
    require("node:fs").writeFileSync(require("node:path").join(__dirname,"final-rest-ledger.json"),JSON.stringify({results},null,2));
  }
})().catch(e=>{console.error(e);process.exitCode=1});
