// D05: one real authenticated order through PendingPayment -> Paid -> Cancelled.
const assert=require("node:assert/strict");
const crypto=require("node:crypto");
const F=require("./final-fixtures.cjs");
const O=require("./final-owner-fixtures.cjs");
const L=require("../../TB-296-P1-C-INTEGRATION/finalacceptance-d2-lib.cjs");
const HOST="http://127.0.0.1:5088";
async function request(customer,route,method,body,headers={}){
  const r=await fetch(HOST+route,{method,headers:{...customer.auth,"Accept-Language":"fa","Content-Type":"application/json",...headers},body:body===undefined?undefined:JSON.stringify(body),signal:AbortSignal.timeout(30000)});
  const json=await r.json().catch(()=>null);
  assert.equal(r.status,200,route+" "+JSON.stringify(json));
  return json;
}
async function raceAgainstDelete(offer,label,write){
  const detail=await F.call("/v1/admin/offers/"+offer.offerId); assert.equal(detail.status,200);
  offer.revision=detail.json.offerRevision;
  const before=F.state(offer); assert.equal(before.offer,1); assert.equal(before.fence.protected,true);
  const [result,denial]=await Promise.all([write(),F.del(offer)]);
  assert.equal(denial.status,409,JSON.stringify(denial.json));
  assert.equal(denial.json.errorCode,"offer.delete.protected");
  assert.deepEqual(F.state(offer),before);
  console.log(JSON.stringify({id:label,status:"PASS",note:"sellable Offer already protected; connected invariant, not isolated fence race"}));
  return result;
}
async function waitStatus(checkoutId,status){
  const deadline=Date.now()+15000;
  let state;
  do { state=L.orderState(checkoutId); if(state.sellerOrders.length===1&&state.sellerOrders[0].status===status)return state; await new Promise(r=>setTimeout(r,250)); } while(Date.now()<deadline);
  throw Error("Expected "+status+": "+JSON.stringify(state));
}
(async()=>{
  await F.start();
  let offer,customer,checkoutId; const carts=[];
  try{
    offer=await F.create("Active","d05-order");
    assert.equal((await F.price(offer)).status,200); await O.stock(offer); await O.auto(offer);
    console.log(O.owner("tax",offer));
    customer=await L.registerCustomer("tb296-final-order");
    const guest=await request(customer,"/v1/storefront/cart","POST"); carts.push(guest.cartId);
    const merged=await request(customer,"/v1/storefront/cart/merge","POST",{cartId:guest.cartId},{"X-Tooba-Guest-Secret":guest.guestSecret});
    const cartId=merged.cartId??guest.cartId; if(!carts.includes(cartId))carts.push(cartId);
    const line=await raceAgainstDelete(offer,"D07-cart",()=>request(customer,"/v1/storefront/cart/"+cartId+"/lines","POST",{offerId:offer.offerId,quantity:1},{"X-Tooba-Cart-Version":String(merged.version)}));
    assert.equal(F.psql("SELECT count(*) FROM cart.cart_lines WHERE cart_id="+F.id(cartId)+" AND offer_id="+F.id(offer.offerId)),"1");
    const version=line.version;
    const projection=await request(customer,"/v1/storefront/shipping/projection","POST",{cartId,provinceName:"تهران",cityName:"تهران",language:"fa",methodCode:"tipax:express"});
    const date=projection.deliveryDates?.[0]?.value??projection.minimumDeliveryDate;
    const window=projection.deliveryTimeWindows?.[0]?.value??"9-12"; assert.ok(date);
    await request(customer,"/v1/storefront/shipping/selection","PUT",{cartId,expectedCartVersion:version,recipientName:"TB296 Final",contactMobile:"09120000000",provinceName:"تهران",cityName:"تهران",postalAddress:"TB296 final address",postalCode:"1234567890",savedAddressId:null,firstName:"TB296",lastName:"Final",shippingMethodCode:"tipax:express",selectedDeliveryDate:date,selectedDeliveryTimeWindow:window,customerNote:null});
    const committed=await raceAgainstDelete(offer,"D07-checkout",()=>request(customer,"/v1/storefront/shipping/commit","POST",{cartId,expectedCartVersion:version,idempotencyKey:"TB296-d05-"+crypto.randomUUID()}));
    checkoutId=committed.checkoutId; F.id(checkoutId);
    const unpaid=await waitStatus(checkoutId,"PendingPayment"); assert.ok(unpaid.lines.some(l=>l.offer===offer.offerId));
    await O.protectedDelete(offer); assert.deepEqual(L.orderState(checkoutId),unpaid);
    console.log(JSON.stringify({id:"D05-unpaid",status:"PASS",checkoutId,state:unpaid}));
    const init=await request(customer,"/v1/storefront/checkout/"+checkoutId+"/payments","POST",{cartId,idempotencyKey:"TB296-pay-"+crypto.randomUUID(),useWallet:false,providerCode:"gateway"});
    const paid=await request(customer,"/v1/storefront/payments/"+init.paymentId+"/sandbox/complete","POST",{cartId,attemptId:init.attemptId,providerRequestReference:init.providerRequestReference,outcome:"success"});
    assert.equal(paid.status,"Succeeded");
    const paidState=await waitStatus(checkoutId,"Paid"); assert.ok(paidState.payments.some(p=>p.status==="Succeeded"&&p.provider==="fake"));
    await O.protectedDelete(offer); assert.deepEqual(L.orderState(checkoutId),paidState);
    console.log(JSON.stringify({id:"D05-paid",status:"PASS",state:paidState}));
    const admin=await L.adminContext();
    const cancelled=await L.adminCancel(admin,checkoutId,paidState.sellerOrders[0].id); assert.equal(cancelled.status,200,JSON.stringify(cancelled.body));
    const cancelledState=await waitStatus(checkoutId,"Cancelled"); assert.equal(cancelledState.sellerOrders[0].cancelledFrom,"Paid");
    await O.protectedDelete(offer); assert.deepEqual(L.orderState(checkoutId),cancelledState);
    console.log(JSON.stringify({id:"D05-cancelled",status:"PASS",state:cancelledState}));
  }finally{
    if(customer){
      // Check ownership via exact generated cart identities; recover a checkout if the response was interrupted.
      const known=new Set(checkoutId?[checkoutId]:[]);
      for(const c of carts){
        F.id(c);
        const ids=F.psql('SELECT checkout_id FROM "order".checkout_processes WHERE cart_id='+F.id(c)+' AND checkout_id IS NOT NULL');
        ids.split("\n").filter(Boolean).forEach(v=>{F.id(v);known.add(v);});
      }
      const cleaned=L.cleanupOwned({cartIds:carts,checkoutIds:known.size?[...known]:[crypto.randomUUID()],userId:customer.userId});
      assert.deepEqual(cleaned,{cartsLeft:0,checkoutsLeft:0,userLeft:0});
    }
    if(offer)O.cleanOwnerRows(offer);
    F.cleanup();
  }
})().catch(e=>{console.error(e);process.exitCode=1});
