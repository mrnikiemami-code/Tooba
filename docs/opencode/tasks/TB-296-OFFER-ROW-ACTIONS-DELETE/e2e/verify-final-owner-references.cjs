// D06 independent owner facts. Each test owns a new epoch-2 offer; continue independent failures.
const assert=require("node:assert/strict");
const F=require("./final-fixtures.cjs");
const crypto=require("node:crypto");
const O=require("./final-owner-fixtures.cjs");
const counts=offer=>JSON.parse(F.psql("SELECT json_build_object('price',(SELECT count(*) FROM pricing.prices WHERE offer_id="+F.id(offer.offerId)+"),'positions',(SELECT count(*) FROM inventory.stock_positions WHERE offer_id="+F.id(offer.offerId)+"),'tax',(SELECT count(*) FROM tax.offer_classifications WHERE offer_id="+F.id(offer.offerId)+"),'promotion',(SELECT count(*) FROM promotion.promotions WHERE offer_id="+F.id(offer.offerId)+"),'member',(SELECT count(*) FROM promotion.merchandising_campaign_offers WHERE seller_offer_id="+F.id(offer.offerId)+"),'cart',(SELECT count(*) FROM cart.cart_lines WHERE offer_id="+F.id(offer.offerId)+"),'order',(SELECT count(*) FROM \"order\".order_lines WHERE offer_id="+F.id(offer.offerId)+"))"));
(async()=>{
  await F.start();
  const cases=[
    ["tax",async offer=>{console.log(O.owner("tax",offer)); assert.deepEqual(counts(offer),{price:0,positions:0,tax:1,promotion:0,member:0,cart:0,order:0});}],
    ["promotion",async offer=>{console.log(O.owner("promotion",offer)); assert.deepEqual(counts(offer),{price:0,positions:0,tax:0,promotion:1,member:0,cart:0,order:0});}],
    ["membership",async offer=>{
      const types=await F.call("/v1/admin/merchandising-campaigns/types"); assert.equal(types.status,200);
      const type=types.json.items?.[0]?.promotionTypeId; F.id(type);
      const created=await F.call("/v1/admin/merchandising-campaigns","POST",{promotionTypeId:type,startAt:new Date().toISOString(),endAt:new Date(Date.now()+3600000).toISOString(),priority:100,translations:[{locale:"fa-IR",title:offer.sku+"-campaign",subtitle:null,badgeText:null}]});
      assert.ok([200,201].includes(created.status),JSON.stringify(created.json));
      const campaignId=created.json.campaignId; F.id(campaignId);
      try{
        console.log(O.owner("member",offer,campaignId));
        assert.deepEqual(counts(offer),{price:0,positions:0,tax:0,promotion:0,member:1,cart:0,order:0});
        await O.protectedDelete(offer);
      }finally{
        const c=F.id(campaignId);
        assert.equal(F.psql("SELECT count(*) FROM promotion.merchandising_campaign_translations WHERE campaign_id="+c+" AND title='"+offer.sku+"-campaign'"),"1");
        assert.equal(F.psql("SELECT count(*) FROM promotion.merchandising_campaign_offers WHERE campaign_id="+c+" AND seller_offer_id<>"+F.id(offer.offerId)),"0");
        F.psql("BEGIN; DELETE FROM promotion.merchandising_campaign_offers WHERE campaign_id="+c+" AND seller_offer_id="+F.id(offer.offerId)+"; DELETE FROM promotion.merchandising_campaign_translations WHERE campaign_id="+c+"; DELETE FROM promotion.merchandising_campaigns WHERE id="+c+"; DELETE FROM promotion.outbox_messages WHERE payload::text LIKE '%"+campaignId+"%'; COMMIT;");
      }
    }],
    ["reservation-consumption",async offer=>{
      await O.auto(offer);
      const stock=await O.stock(offer);
      const output=O.owner("reserve",offer,stock); const id=output.match(/RESERVATION_FIXTURE ([0-9a-f-]{36})/i)?.[1]; F.id(id);
      const held=F.psql("SELECT status FROM inventory.reservations WHERE reservation_id="+F.id(id)); assert.equal(held,"Held");
      assert.deepEqual(counts(offer),{price:0,positions:1,tax:0,promotion:0,member:0,cart:0,order:0});
      await O.protectedDelete(offer);
      console.log(O.owner("consume",offer,id));
      assert.equal(F.psql("SELECT status FROM inventory.reservations WHERE reservation_id="+F.id(id)),"Consumed");
      assert.equal(F.psql("SELECT count(*) FROM inventory.reservation_consumptions WHERE reservation_id="+F.id(id)),"1");
    }],
  ];
  let failed=false;
  for(const [name,run] of cases){
    let offer;
    try{
      offer=await F.create(name==="reservation-consumption"?"Active":"Draft","d06-"+name);
      await run(offer);
      await O.protectedDelete(offer);
      console.log(JSON.stringify({id:"D06-"+name,status:"PASS",counts:counts(offer)}));
    }catch(e){failed=true;console.error(JSON.stringify({id:"D06-"+name,status:"FAIL",reason:String(e)}));}
    finally{if(offer)O.cleanOwnerRows(offer);}
  }
  let allocation;
  try {
    allocation=await F.create("Draft","d06-allocation-edition");
    await O.auto(allocation);
    const key=F.id(allocation.offerId);
    assert.equal(F.psql("SELECT count(*) FROM inventory.offer_allocations WHERE offer_id="+key),"0");
    const before=F.state(allocation);
    const write=await F.call("/v1/admin/offers/"+allocation.offerId+"/offered-quantity","PUT",{quantity:0,expectedVersion:"absent",operationId:crypto.randomUUID()});
    assert.ok(write.status>=400&&write.status<500,JSON.stringify(write));
    assert.equal(F.psql("SELECT count(*) FROM inventory.offer_allocations WHERE offer_id="+key),"0");
    assert.deepEqual(F.state(allocation),before);
    console.log(JSON.stringify({id:"D06-allocation-SingleStore-denial",status:"PASS",http:write.status,error:write.json?.errorCode}));
  }catch(e){failed=true;console.error(JSON.stringify({id:"D06-allocation-SingleStore-denial",status:"FAIL",reason:String(e)}));}
  finally{if(allocation)O.cleanOwnerRows(allocation);}
  F.cleanup();
  // A true platform allocation is Marketplace-only. Never spoof the edition of SingleStore DEV.
  console.log(JSON.stringify({id:"D06-allocation-positive",status:"NOT_RUN",reason:"Actual SingleStore DEV; Inventory.SetAllocationAsync explicitly requires Marketplace and Tenant=null."}));
  if(failed)process.exitCode=1;
})().catch(e=>{console.error(e);process.exitCode=1});
