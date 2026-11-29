const assert=require("node:assert/strict");
const F=require("./final-fixtures.cjs");
const crypto=require("node:crypto");
(async()=>{
  await F.start();
  try {
    const first=await F.create("Draft","price-first");
    assert.equal((await F.price(first)).status,200);
    const refused=await F.del(first);
    assert.equal(refused.status,409); assert.equal(refused.json.errorCode,"offer.delete.protected");
    assert.equal(F.state(first).offer,1); assert.equal(F.state(first).fence.protected,true);
    const second=await F.create("Draft","delete-first");
    const operation=crypto.randomUUID(), before=F.state(second);
    assert.ok(before.history>0); assert.equal(before.price,0);
    const removed=await F.del(second,operation); assert.equal(removed.status,200); assert.equal(removed.json.status,"deleted");
    assert.equal((await F.del(second,operation)).json.status,"replayed");
    const after=F.state(second); assert.equal(after.offer,0); assert.equal(after.history,before.history); assert.equal(after.fence.deleted,true);
    const late=await F.price(second); assert.ok(late.status>=400&&late.status<500,JSON.stringify(late));
    assert.equal(F.state(second).price,0);
    const replay=await F.call("/v1/admin/offers","POST",{sellerPartyId:F.SELLER,catalogVariantId:second.variant,channel:"Marketplace",sellerSku:second.sku,status:second.status,requestId:second.requestId});
    assert.equal(replay.status,409); assert.equal(F.state(second).offer,0);
    const concurrent=await F.create("Draft","simultaneous");
    const empty=F.state(concurrent); assert.equal(empty.price,0); assert.equal(empty.fence.protected,false);
    const [write,remove]=await Promise.all([F.price(concurrent),F.del(concurrent)]);
    const final=F.state(concurrent);
    const priceWon=write.status===200&&remove.status===409&&final.offer===1&&final.price>0&&final.fence.protected;
    const deleteWon=remove.status===200&&write.status>=400&&write.status<500&&final.offer===0&&final.price===0&&final.fence.deleted;
    assert.ok(priceWon||deleteWon,JSON.stringify({write,remove,final}));
    console.log(JSON.stringify({test:"D07-isolated-price-delete",status:"PASS",priceFirst:F.state(first),deleteFirst:after,concurrent:{write:write.status,delete:remove.status,final}},null,2));
  } finally { F.cleanup(); }
})().catch(e=>{console.error(e);process.exitCode=1});
