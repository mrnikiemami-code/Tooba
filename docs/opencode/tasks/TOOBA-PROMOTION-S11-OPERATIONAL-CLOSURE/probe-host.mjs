// Read-only probe of the running local DEV Host before S11 operational closure proof.
const base = process.env.TOOBA_HOST || "http://127.0.0.1:5088";

async function call(method, path, headers = {}, body) {
  const response = await fetch(base + path, {
    method,
    headers: { Accept: "application/json", "Content-Type": "application/json", ...headers },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await response.text();
  let json = null;
  try { json = text ? JSON.parse(text) : null; } catch { /* non-json */ }
  return { status: response.status, json, text: json ? undefined : text.slice(0, 400) };
}

const out = { at: new Date().toISOString(), base };
out.health = await call("GET", "/health");
out.provenance = await call("GET", "/__platform-commerce");
const adminCtx = await call("GET", "/v1/admin/dev-context");
out.adminDevContext = adminCtx;
const actor = adminCtx.json?.actorUserId || adminCtx.json?.actor?.userId || adminCtx.json?.value?.actorUserId;
if (actor) {
  out.campaigns = await call("GET", "/v1/admin/promotion-campaigns?page=1&pageSize=5", { "X-Tooba-Dev-Actor-User-Id": actor });
  out.bundleReferences = await call("GET", "/v1/admin/catalog/bundles/references?page=1&pageSize=5", { "X-Tooba-Dev-Actor-User-Id": actor });
}
const sellerCtx = await call("GET", "/v1/seller/dev-contexts");
out.sellerDevContexts = sellerCtx;
if (Array.isArray(sellerCtx.json?.actors) && sellerCtx.json.actors[0]) {
  const first = sellerCtx.json.actors[0];
  const headers = {};
  if (first.partyId || first.sellerPartyId) headers["X-Tooba-Seller-Party-Id"] = first.partyId || first.sellerPartyId;
  if (actor) headers["X-Tooba-Dev-Actor-User-Id"] = actor;
  out.sellerInbox = await call("GET", "/v1/seller/promotion-participation-requests?page=1&pageSize=5", headers);
}
console.log(JSON.stringify(out, null, 2));
