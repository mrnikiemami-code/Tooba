// TB-296 remaining-only readiness; no writes, no build, no migrations.
// Run from the existing DEV machine with Node 20+, Docker and the existing Host.
const {execFileSync} = require("node:child_process");
const fs = require("node:fs");
const path = require("node:path");
const net = require("node:net");
const base = "http://127.0.0.1:5088";
const result = {generatedAt:new Date().toISOString(), productCandidate:"2ee402e0a5ce963503d3929dee1412bdbab9024d", checks:{}};
const check = (id,status,facts) => {result.checks[id]={status,...facts}; console.log(id,status,JSON.stringify(facts));};
const uuid = s => /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(String(s));
const quote = s => "'" + String(s).replaceAll("'","''") + "'";
const prop = (x,k) => x?.[k] ?? x?.[k[0].toUpperCase()+k.slice(1)];
function db(q) {
  return execFileSync("docker",["exec","postgres-db","psql","-U","admin","-d","tooba_alpha","-tA","-v","ON_ERROR_STOP=1","-c","BEGIN READ ONLY; "+q+"; COMMIT;"],{encoding:"utf8",timeout:20000}).split(/\r?\n/).filter(x=>x!=="BEGIN"&&x!=="COMMIT"&&x.trim()).join("\n").trim();
}
let admin;
async function get(route, headers={}) {
  const r=await fetch(base+route,{headers:{Accept:"application/json",...headers},signal:AbortSignal.timeout(10000)});
  const raw=await r.text();
  let body=null;try {body=JSON.parse(raw)}catch{}
  return {status:r.status,body};
}
const adm = route=>get(route,{"X-Tooba-Dev-Actor-User-Id":admin});
function portOpen(port) {
  return new Promise(resolve=>{
    const socket=net.connect({host:"127.0.0.1",port});
    const done=x=>{socket.destroy();resolve(x)};
    socket.setTimeout(1000);socket.once("connect",()=>done(true));socket.once("error",()=>done(false));socket.once("timeout",()=>done(false));
  });
}
async function main(){
  const h=await get("/health");
  const next=await fetch("http://127.0.0.1:3000/fa/admin/offers/new",{signal:AbortSignal.timeout(10000)});
  const ctx=await get("/v1/admin/dev-context");
  admin=prop(ctx.body,"actorUserId");
  const database=db("select current_database()");
  if(h.status!==200 || next.status!==200 || !uuid(admin) || database!=="tooba_alpha") throw Error("Existing DEV identity unavailable; no changes made.");
  check("DEV","READY",{host:h.status,next:next.status,database});
  const sellers=await adm("/v1/admin/sellers");
  const channels=await adm("/v1/admin/offers/allowed-channels");
  if(sellers.status!==200||channels.status!==200||!Array.isArray(sellers.body)||!Array.isArray(channels.body)) throw Error("Official seller/channel reference unavailable.");
  const active=sellers.body.filter(s=>String(prop(s,"status")).toLowerCase()==="active"&&uuid(prop(s,"sellerPartyId")));
  const channel=channels.body.includes("Marketplace")?"Marketplace":channels.body[0];
  const candidates=[];
  // A free published catalog variant across ANY existing status is safer than
  // relying on the duplicate modal or picking the first search result.
  // Use only a bounded number of known active seller rows.
  for(const seller of active.slice(0,4)){
    if(!channel||candidates.length>=3)break;
    const sellerId=prop(seller,"sellerPartyId");
    const rows=JSON.parse(db("select coalesce(json_agg(x),'[]'::json) from (select v.variant_id as \"variantId\",v.product_id as \"productId\" from catalog.variants v join catalog.products p on p.product_id=v.product_id where v.status='Published' and p.quantity_decimal_places=0 and not exists(select 1 from offer.offers o where o.seller_party_id="+quote(sellerId)+" and o.catalog_variant_id=v.variant_id) order by v.variant_id limit 6) x"));
    for(const row of rows){
      if(candidates.length>=3)break;
      if(!uuid(row.variantId)||!uuid(row.productId))continue;
      const params=new URLSearchParams({sellerPartyId:sellerId,catalogVariantId:row.variantId,channel});
      const duplicate=await adm("/v1/admin/offers/active-listing?"+params);
      if(!(duplicate.status===204||(duplicate.status===200&&duplicate.body===null)))continue;
      const vr=await adm("/v1/admin/catalog/products/"+row.productId+"/variants?locale=fa");
      const variant=Array.isArray(vr.body)&&vr.body.find(v=>prop(v,"catalogVariantId")===row.variantId);
      if(vr.status!==200||!variant)continue;
      candidates.push({sellerPartyId:sellerId,sellerName:prop(seller,"displayName"),channel,productId:row.productId,variantId:row.variantId,variantLabel:prop(variant,"displayLabel"),catalogCode:prop(variant,"catalogCode")});
    }
  }
  check("C01-C02",candidates.length>=2?"CANDIDATES":"BLOCKED",{candidates,note:"Choose exact picker identities, recheck uniqueness and verify POST payload. This is not a test PASS."});
  const sellerCtx=await get("/v1/seller/dev-contexts");
  check("C03-C07-seller","VERIFY_AUTHORITY",{status:sellerCtx.status,contextCount:Array.isArray(sellerCtx.body)?sellerCtx.body.length:null,note:"Use only already authorized synthetic seller context. No grants or actor substitution."});
  const caps=await adm("/v1/admin/offers/creation-capabilities");
  check("C06",prop(caps.body,"canStagePlatformOfferedQuantity")===true?"CAPABILITY_PRESENT":"BLOCKED",{status:caps.status,capability:prop(caps.body,"canStagePlatformOfferedQuantity")??null,note:"Never toggle shared edition."});
  const targetPort=await portOpen(15433);
  check("C05-rollback",targetPort&&process.env.TOOBA_TB231_ORDER_POSTGRES?"VERIFY_TARGET":"BLOCKED",{targetPort,variablePresent:Boolean(process.env.TOOBA_TB231_ORDER_POSTGRES),note:"Never print connection string; existing target guard must validate exact identity before test execution. Never point at shared DEV."});
  check("C04-C07-publication","REQUIRES_AUTHORIZED_FIXTURES",{note:"101+ exact owner/type publications, controlled future publication/withdrawal and paid-history fixture; no direct catalog/auth/edition writes."});
}
main().catch(e=>{check("FATAL","BLOCKED",{reason:e.message});process.exitCode=1;}).finally(()=>{
  const output=path.join(__dirname,"remaining-preflight-result.json");
  fs.writeFileSync(output,JSON.stringify(result,null,2));
  console.log("Read-only readiness receipt:",output);
});