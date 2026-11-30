// TB-297 bounded DEV commissioning; real module APIs, no business SQL writes.
// Usage: node marketplace-fixtures.cjs types <private reference JSON>
//        node marketplace-fixtures.cjs draft <sellerPartyId> <freePublishedVariantId>
// Reference JSON: [{code,sortOrder,translations:[{code:"fa",name,description},{code:"en",name,description}]}]
// Use only owner-approved reference meanings, actual live registry IDs, and a verified DEV Marketplace.
const assert = require("node:assert/strict");
const { execFileSync } = require("node:child_process");
const { randomUUID } = require("node:crypto");
const fs = require("node:fs");
const host = "http://127.0.0.1:5088";
const uuid = x => { assert.match(x,/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i); return x; };
function sql(q, db="tooba_marketplace") {
  return execFileSync("docker",["exec","postgres-db","psql","-X","-U","admin","-d",db,"-tA","-v","ON_ERROR_STOP=1","-c",q],{encoding:"utf8",timeout:30000}).trim();
}
let actor;
async function call(route,method="GET",body,expected=200) {
  const res=await fetch(host+route,{method,signal:AbortSignal.timeout(30000),
    headers:{"Accept-Language":"fa",...(actor?{"X-Tooba-Dev-Actor-User-Id":actor}:{}),...(body===undefined?{}:{"Content-Type":"application/json"})},
    body:body===undefined?undefined:JSON.stringify(body)});
  const json=await res.json().catch(()=>null);
  assert.equal(res.status,expected,method+" "+route+" HTTP "+res.status+" code="+(json?.errorCode??"none"));
  return json;
}
async function target() {
  assert.equal(sql("SELECT system_identifier::text FROM pg_control_system()","postgres"),"7644592530349551654");
  assert.equal(sql("SELECT oid::text FROM pg_database WHERE datname='tooba_marketplace'","postgres"),"180368");
  assert.equal(sql("SELECT current_database()"),"tooba_marketplace");
  const p=await call("/__platform-commerce");
  assert.equal(p.edition,"Marketplace");assert.equal(p.deploymentId,"dev-marketplace");assert.equal(p.tenantId??null,null);assert.equal(p.connectionReference,"marketplace");
  assert.equal((await call("/ready")).status,"ready");
}
async function types(path) {
  const wanted=JSON.parse(fs.readFileSync(path,"utf8"));
  assert.ok(Array.isArray(wanted)&&wanted.length>0&&wanted.length<=10);
  const languages=await call("/v1/admin/languages");
  assert.ok(Array.isArray(languages));
  const active=languages.filter(x=>x.active===true||x.isActive===true);
  const defaults=active.filter(x=>x.isDefault);
  assert.equal(defaults.length,1);
  const registry=new Map(active.map(x=>[x.urlPrefix??String(x.code).split("-")[0],uuid(x.languageId)]));
  assert.ok(registry.has("fa")&&registry.has("en"));
  const codes=new Set();
  const plans=wanted.map(row=>{
    assert.match(row.code,/^[a-zA-Z0-9_-]+$/);assert.ok(!codes.has(row.code.toLowerCase()));codes.add(row.code.toLowerCase());
    assert.ok(Number.isInteger(row.sortOrder)&&row.sortOrder>=0);
    assert.ok(Array.isArray(row.translations));
    const tr=row.translations.map(t=>{assert.ok(registry.has(t.code));assert.ok(typeof t.name==="string"&&t.name.trim());return {languageId:registry.get(t.code),name:t.name,description:t.description??null};});
    assert.ok(tr.some(t=>t.languageId===defaults[0].languageId));
    assert.ok(tr.some(t=>t.languageId===registry.get("fa"))&&tr.some(t=>t.languageId===registry.get("en")));
    assert.equal(new Set(tr.map(t=>t.languageId)).size,tr.length);
    return {code:row.code,sortOrder:row.sortOrder,translations:tr};
  });
  const existing=await call("/v1/admin/shipping-types");
  assert.ok(Array.isArray(existing));
  // Do not overwrite any existing business definition, including a partially commissioned inactive row.
  for(const p of plans){
    const match=existing.find(x=>x.code.toLowerCase()===p.code.toLowerCase());
    if(match){
      assert.equal(match.sortOrder,p.sortOrder,"existing reference sort mismatch");
      for(const t of p.translations){
        const old=match.translations.find(x=>x.languageId===t.languageId);
        assert.ok(old&&old.name===t.name&&(old.description??null)===t.description,"existing reference translation mismatch");
      }
    }
  }
  const retained=[];
  for(const p of plans){
    await target();
    let item=existing.find(x=>x.code.toLowerCase()===p.code.toLowerCase());
    if(!item) item=await call("/v1/admin/shipping-types","POST",p,201);
    uuid(item.shippingTypeId);
    if(!item.isActive) item=await call("/v1/admin/shipping-types/"+item.shippingTypeId,"PUT",{sortOrder:item.sortOrder,isActive:true,expectedRevision:item.revision,translations:[]});
    const read=await call("/v1/admin/shipping-types/"+item.shippingTypeId);
    assert.equal(read.isActive,true);
    assert.equal(sql("SELECT count(*) FROM fulfillment.shipping_types WHERE shipping_type_id='"+uuid(item.shippingTypeId)+"'"),"1");
    retained.push({code:read.code,id:read.shippingTypeId,revision:read.revision});
  }
  console.log(JSON.stringify({retainedReferenceTypes:retained}));
}
async function draft(seller,variant) {
  uuid(seller);uuid(variant);
  const contexts=await call("/v1/seller/dev-contexts");
  assert.ok(contexts.actors.some(x=>x.sellerPartyId===seller),"seller must be a linked real Marketplace actor");
  assert.equal(sql("SELECT count(*) FROM catalog.variants WHERE variant_id='"+variant+"' AND status='Published'"),"1");
  assert.equal(sql("SELECT count(*) FROM offer.offers WHERE catalog_variant_id='"+variant+"' AND seller_party_id='"+seller+"'"),"0");
  const sku="TB297-MP-"+randomUUID().slice(0,8),requestId=randomUUID();
  // Print exact run identifiers before the first write, for recovery even on interrupted HTTP response.
  console.log(JSON.stringify({intent:{seller,variant,sku,requestId}}));
  await target();
  const result=await call("/v1/admin/offers","POST",{sellerPartyId:seller,catalogVariantId:variant,channel:"Marketplace",sellerSku:sku,status:"Draft",requestId},201);
  const id=uuid(result.offerId);
  const read=await call("/v1/admin/offers/"+id);
  assert.equal(sql("SELECT count(*) FROM offer.offers WHERE offer_id='"+id+"' AND seller_party_id='"+seller+"' AND catalog_variant_id='"+variant+"' AND seller_sku='"+sku+"'"),"1");
  console.log(JSON.stringify({offerId:id,seller,variant,sku,requestId,revision:read.offerRevision}));
}
(async()=>{
  assert.equal(process.env.TB297_DEV_VERIFIED,"1","verify backups, prepared hash and actual managed process first");
  await target();
  actor=uuid((await call("/v1/admin/dev-context")).actorUserId);
  const [action,a,b]=process.argv.slice(2);
  if(action==="types"&&a&&!b) await types(a);
  else if(action==="draft"&&a&&b) await draft(a,b);
  else throw Error("Use types <private reference JSON> or draft <sellerPartyId> <freePublishedVariantId>");
})().catch(e=>{console.error(e.message);process.exitCode=1;});
