// Read-only probe of the admin bundle reference endpoint.
const base = process.env.TOOBA_HOST || "http://127.0.0.1:5088";
async function call(method, path, headers = {}) {
  const response = await fetch(base + path, {
    method,
    headers: { Accept: "application/json", ...headers },
  });
  const text = await response.text();
  let json = null;
  try { json = text ? JSON.parse(text) : null; } catch { /* non-json */ }
  return { status: response.status, json, text: json ? undefined : text.slice(0, 400) };
}
const admin = await call("GET", "/v1/admin/dev-context");
const actor = admin.json?.actorUserId;
const ah = { "X-Tooba-Dev-Actor-User-Id": actor };
const out = { at: new Date().toISOString(), admin: admin.json };
out.page = await call("GET", "/v1/admin/catalog/bundles/references?page=1&pageSize=5", ah);
out.search = await call("GET", "/v1/admin/catalog/bundles/references?page=1&pageSize=5&search=rev", ah);
out.bad = await call("GET", "/v1/admin/catalog/bundles/references?page=0&pageSize=5", ah);
console.log(JSON.stringify(out, null, 2));
