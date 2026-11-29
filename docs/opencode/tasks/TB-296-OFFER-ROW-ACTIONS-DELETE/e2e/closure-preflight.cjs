// Read-only DEV preflight: checks all linked actors, not just the historical seller.
const assert=require("node:assert/strict");
const {execFileSync}=require("node:child_process");
const HOST="http://127.0.0.1:5088";
const sql=q=>execFileSync("docker",["exec","-e","PGOPTIONS=-c default_transaction_read_only=on","postgres-db","psql","-X","-U","admin","-d","tooba_alpha","-tA","-v","ON_ERROR_STOP=1","-c",q],{encoding:"utf8",timeout:30000}).trim();
const guid=v=>{assert.match(v,/^[0-9a-f-]{36}$/i);return "'"+v+"'";};
const get=async(path,headers={})=>{const r=await fetch(HOST+path,{headers,signal:AbortSignal.timeout(15000)});return {status:r.status,body:await r.json().catch(()=>null)};};
const global=(body,id)=>Array.isArray(body?.permissions)&&body.permissions.some(p=>p.permissionId===id&&!p.deniedByCeiling&&[1,"1","GlobalWithinOwner"].includes(p.scopeKind));
(async()=>{
  assert.equal(sql("SELECT current_database()"),"tooba_alpha");
  assert.equal(sql("SHOW transaction_read_only"),"on");
  const ctx=await get("/__platform-commerce");assert.equal(ctx.status,200);
  assert.ok(["SingleStore","Marketplace"].includes(ctx.body.edition));
  if(ctx.body.edition==="SingleStore")assert.equal(ctx.body.tenantId,"store-alpha");
  else assert.equal(ctx.body.tenantId,null);
  const dev=await get("/v1/admin/dev-context");assert.equal(dev.status,200);guid(dev.body.actorUserId);
  const adminHeaders={"X-Tooba-Dev-Actor-User-Id":dev.body.actorUserId};
  const contexts=await get("/v1/seller/dev-contexts");assert.equal(contexts.status,200);
  const actors=[];
  for(const a of contexts.body.actors??[]){
    const seller=guid(a.sellerPartyId);guid(a.actorUserId);
    const headers={"X-Tooba-Seller-Party-Id":a.sellerPartyId,"X-Tooba-Dev-Actor-User-Id":a.actorUserId};
    const cap=await get("/v1/seller/access-control/me/capabilities",headers);
    const owned=await get("/v1/admin/sellers/"+a.sellerPartyId+"/access-control/users/"+a.actorUserId+"/effective",adminHeaders);
    const free=Number(sql("SELECT count(*) FROM catalog.variants v JOIN catalog.products p ON p.product_id=v.product_id WHERE v.status='Published' AND p.quantity_decimal_places=0 AND NOT EXISTS(SELECT 1 FROM offer.offers o WHERE o.catalog_variant_id=v.variant_id AND o.seller_party_id="+seller+")"));
    actors.push({sellerPartyId:a.sellerPartyId,actorUserId:a.actorUserId,capabilityHttp:cap.status,adminEffectiveHttp:owned.status,identityMatches:cap.body?.userId===a.actorUserId,view:global(cap.body,"product.view"),edit:global(cap.body,"product.edit"),durableEdit:global(owned.body,"product.edit"),freePublishedVariants:free});
  }
  const outbox=[];
  for(const schema of sql("SELECT table_schema FROM information_schema.tables WHERE table_name='outbox_messages' AND table_schema NOT IN ('pg_catalog','information_schema') ORDER BY table_schema").split("\n").filter(Boolean)){
    assert.match(schema,/^[a-zA-Z_][a-zA-Z0-9_]*$/);
    const rows=sql('SELECT coalesce(json_agg(x),\'[]\'::json) FROM (SELECT edition,tenant_id,deployment_id,count(*) FILTER(WHERE processed_at IS NULL AND dead_lettered_at IS NULL) AS pending,count(*) FILTER(WHERE dead_lettered_at IS NOT NULL) AS dead_lettered FROM "'+schema+'".outbox_messages GROUP BY 1,2,3) x');
    outbox.push({schema,groups:JSON.parse(rows)});
  }
  const locations=JSON.parse(sql("SELECT coalesce(json_agg(x),'[]'::json) FROM (SELECT owner_kind,status,count(*) AS count FROM inventory.locations GROUP BY 1,2) x"));
  const stock=JSON.parse(sql("SELECT coalesce(json_agg(x),'[]'::json) FROM (SELECT l.owner_kind,count(*) AS positions,coalesce(sum(s.on_hand),0) AS quantity FROM inventory.stock_positions s JOIN inventory.locations l ON l.location_id=s.location_id GROUP BY 1) x"));
  const eligible=await get("/v1/admin/offers/inventory-locations",adminHeaders);
  const readyActors=actors.filter(a=>a.identityMatches&&a.view&&a.edit&&a.freePublishedVariants>0);
  const report={database:"tooba_alpha",readOnly:true,context:ctx.body,actors,readyActors,locations,stock,eligibleLocationHttp:eligible.status,eligibleLocationCount:Array.isArray(eligible.body)?eligible.body.length:null,outbox,pending:outbox.flatMap(x=>x.groups).reduce((n,x)=>n+Number(x.pending),0),note:"No permission or edition change. This is not runtime acceptance or authorization to switch."};
  console.log(JSON.stringify(report,null,2));
})().catch(e=>{console.error(String(e));process.exitCode=1});
