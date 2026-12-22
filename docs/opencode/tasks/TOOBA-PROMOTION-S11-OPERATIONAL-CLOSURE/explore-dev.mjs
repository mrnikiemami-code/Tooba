// Read-only exploration of real DEV offers/bundles/sellers for the S11 operational proof.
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
  return { status: response.status, json, text: json ? undefined : text.slice(0, 300) };
}
const out = { at: new Date().toISOString() };
const admin = await call("GET", "/v1/admin/dev-context");
const actor = admin.json?.actorUserId;
const ah = { "X-Tooba-Dev-Actor-User-Id": actor };
out.admin = admin;
out.bundles = await call("GET", "/v1/admin/catalog/bundles/references?page=1&pageSize=5", ah);
out.offerQuery = await call("POST", "/v1/admin/offers/query", ah,
  { page: 1, pageSize: 20, search: null, sort: [], filters: [] });
const sellers = await call("GET", "/v1/seller/dev-contexts");
out.sellers = sellers;
if (Array.isArray(sellers.json?.actors) && sellers.json.actors[0]) {
  const s = sellers.json.actors[0];
  const sh = { "X-Tooba-Seller-Party-Id": s.sellerPartyId, "X-Tooba-Dev-Actor-User-Id": s.actorUserId };
  out.sellerInbox = await call("GET", "/v1/seller/promotion-participation-requests?page=1&pageSize=5", sh);
  out.sellerOffers = await call("POST", "/v1/seller/offers/query", sh,
    { page: 1, pageSize: 10, search: null, sort: [], filters: [] });
}
console.log(JSON.stringify(out, null, 2));
