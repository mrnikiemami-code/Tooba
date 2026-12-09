// One-shot, real owner API seed for the existing DEV Host. No database writes, grant fabrication,
// mock responses, new services, or embedded credentials. Requires Node 18+.
const http = require("node:http");
const fs = require("node:fs");
const path = require("node:path");
const crypto = require("node:crypto");
const assert = require("node:assert/strict");

const [mode, manifestPath] = process.argv.slice(2);
assert(["prepare", "retire", "cleanup"].includes(mode) && manifestPath,
  "Usage: node SEED-REAL-REFERENCES.cjs prepare|retire|cleanup <new-or-existing-manifest.json>");
assert.equal(process.env.TOOBA_S08_REFERENCE_OPT_IN, "CONFIRMED_DEV");
const actor = process.env.TOOBA_S08_REFERENCE_ACTOR;
const host = process.env.TOOBA_S08_REFERENCE_HOST;
const edition = process.env.TOOBA_S08_REFERENCE_EDITION;
assert(/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(actor || "")
  && actor !== "00000000-0000-0000-0000-000000000000", "Existing authorized DEV actor required");
assert(host && /^[a-zA-Z0-9.:-]+$/.test(host), "Verified existing Host header required");
assert(["tooba_alpha", "tooba_marketplace"].includes(edition), "Verified existing DEV database identity required");
const base = "/v1/admin/customer-audience/references/";
const file = path.resolve(manifestPath);
let manifest;
function persist() {
  const temp = file + ".tmp";
  fs.writeFileSync(temp, JSON.stringify(manifest, null, 2) + "\n", { flag: "wx" });
  fs.renameSync(temp, file);
}
function request(method, url, body, authenticated = true) {
  return new Promise((resolve, reject) => {
    const bytes = body === undefined ? null : Buffer.from(JSON.stringify(body));
    const headers = { Host: host, Accept: "application/json" };
    if (authenticated) headers["X-Tooba-Dev-Actor-User-Id"] = actor;
    if (bytes) Object.assign(headers, { "Content-Type": "application/json", "Content-Length": bytes.length });
    const req = http.request({ hostname: "127.0.0.1", port: 5088, path: url, method, headers }, res => {
      const chunks = [];
      res.on("data", chunk => chunks.push(chunk));
      res.on("end", () => {
        const raw = Buffer.concat(chunks).toString("utf8");
        let data;
        try { data = raw ? JSON.parse(raw) : null; } catch { data = null; }
        console.log(method, url, res.statusCode, data?.errorCode || "");
        resolve({ status: res.statusCode, data });
      });
      res.on("error", reject);
    });
    req.on("error", reject);
    if (bytes) req.write(bytes);
    req.end();
  });
}
async function ok(method, url, body) {
  const r = await request(method, url, body);
  assert(r.status >= 200 && r.status < 300, method + " " + url + ": HTTP " + r.status + " " + (r.data?.errorCode || ""));
  return r.data;
}
const list = (kind, page = 1, search = "", activeOnly = true) => ok("GET", base + kind + "?" +
  new URLSearchParams({ activeOnly: String(activeOnly), page: String(page), pageSize: "20", search }));
async function resolve(kind, ids) { return ok("POST", base + kind + "/resolve", { ids }); }
function checkRow(row, item) {
  assert.equal(row.code, item.code);
  assert.equal(row.id, item.id);
  assert.equal(row.isActive, item.active);
  assert.equal(row.revision, item.revision);
  const labels = new Map(row.labels.map(label => [label.languageId, label.text]));
  assert.equal(labels.size, item.labels.length);
  for (const label of item.labels) assert.equal(labels.get(label.languageId), label.text);
}
async function prepare() {
  assert(!fs.existsSync(file), "Manifest already exists. Do not repeat writes; inspect exact recorded codes/IDs.");
  // The existing AccessControl bootstrap reconciles only an already assigned system administrator.
  // It cannot self-enroll a caller. Invoke only when the existing authorized admin lacks current catalog grants.
  const capabilityPath = "/v1/admin/access-control/me/capabilities";
  const required = ["customeraudience.view", "customeraudience.manage"];
  const allowed = caps => required.every(id => caps.permissions.some(p =>
    p.permissionId === id && p.deniedByCeiling === false && p.scopeResourceId == null
    && (p.scopeKind === 1 || String(p.scopeKind).toLowerCase() === "globalwithinowner")));
  let caps = await ok("GET", capabilityPath);
  assert.equal(caps.userId.toLowerCase(), actor.toLowerCase(), "Unexpected resolved actor");
  let first = await request("GET", base + "MembershipLevel?activeOnly=true&page=1&pageSize=20");
  if (!allowed(caps) || first.status === 403) {
    assert(caps.roleCodes.includes("platform-admin"), "Not an existing system administrator; no bootstrap performed");
    await ok("POST", "/v1/admin/access-control/bootstrap");
    caps = await ok("GET", capabilityPath);
    first = await request("GET", base + "MembershipLevel?activeOnly=true&page=1&pageSize=20");
  }
  assert(allowed(caps), "Required whole-owner view/manage permissions unavailable; no seed mutation performed");
  assert.equal(first.status, 200, "Reference authority unavailable; no seed mutation performed");
  assert.equal(first.data.totalCount, 0, "Expected the previously verified empty active level scope; no unrelated modifications");
  const groups = await list("CustomerGroup");
  assert.equal(groups.totalCount, 0, "Expected the previously verified empty active group scope; no unrelated modifications");
  const anonymous = await request("GET", base + "MembershipLevel", undefined, false);
  assert([401, 403].includes(anonymous.status), "Headerless authority must fail");
  const registry = await ok("GET", "/v1/languages");
  assert(Array.isArray(registry));
  const languages = registry.filter(l => l.isActive);
  assert.equal(languages.filter(l => l.isDefault).length, 1);
  assert(languages.length > 0 && languages.length <= 200);
  const tag = "S08A-" + crypto.randomBytes(6).toString("hex").toUpperCase();
  const entries = [{ kind: "MembershipLevel", suffix: "L01", n: 1 }];
  for (let i = 1; i <= 21; i++) entries.push({ kind: "CustomerGroup", suffix: "G" + String(i).padStart(2, "0"), n: i });
  const titles = {
    fa: { MembershipLevel: "سطح عضویت آزمایشی", CustomerGroup: "گروه آزمایشی" },
    en: { MembershipLevel: "DEV membership level", CustomerGroup: "DEV customer group" },
    ru: { MembershipLevel: "Тестовый уровень", CustomerGroup: "Тестовая группа" },
  };
  manifest = { version: 1, edition, host, actor, tag, startedAt: new Date().toISOString(), items: entries.map(e => ({
    kind: e.kind, code: tag + "-" + e.suffix,
    labels: languages.map(l => ({ languageId: l.languageId, text: (titles[l.urlPrefix]?.[e.kind] || e.kind + " " + l.culture) + " " + e.n + " " + tag })),
    id: null, revision: null, active: null
  })) };
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, JSON.stringify(manifest, null, 2) + "\n", { flag: "wx" });
  for (const item of manifest.items) {
    const row = await ok("POST", base + item.kind, { code: item.code, labels: item.labels });
    item.id = row.id; item.revision = row.revision; item.active = row.isActive;
    persist();
    assert(item.id && item.active && item.revision === 1);
    checkRow(row, item);
  }
  const levels = await list("MembershipLevel");
  const page1 = await list("CustomerGroup");
  const page2 = await list("CustomerGroup", 2);
  assert.equal(levels.totalCount, 1); assert.equal(levels.rows.length, 1);
  assert.equal(page1.totalCount, 21); assert.equal(page1.rows.length, 20);
  assert.equal(page2.totalCount, 21); assert.equal(page2.rows.length, 1);
  const expected = manifest.items.filter(x => x.kind === "CustomerGroup");
  assert.deepEqual([...page1.rows, ...page2.rows].map(x => x.id).sort(), expected.map(x => x.id).sort());
  for (const kind of ["MembershipLevel", "CustomerGroup"]) {
    const items = manifest.items.filter(x => x.kind === kind);
    const result = await resolve(kind, items.map(x => x.id));
    assert.equal(result.length, items.length);
    for (const row of result) checkRow(row, items.find(x => x.id === row.id));
  }
  const one = await list("CustomerGroup", 1, expected[20].code);
  assert.equal(one.totalCount, 1);
  assert.equal(one.rows[0].id, expected[20].id);
  manifest.preparedAt = new Date().toISOString();
  manifest.counts = { membershipLevels: 1, customerGroups: 21, groupPageLengths: [20, 1] };
  persist();
}
async function retireItem(item) {
  // Recover an ambiguous create by exact unique code only, never by prefix or broad deletion.
  if (!item.id) {
    const matches = (await list(item.kind, 1, item.code, false)).rows.filter(r => r.code === item.code);
    assert(matches.length <= 1);
    if (!matches.length) return;
    item.id = matches[0].id;
    item.revision = matches[0].revision;
    item.active = matches[0].isActive;
    checkRow(matches[0], item);
    persist();
  }
  const row = (await resolve(item.kind, [item.id]))[0];
  checkRow(row, item);
  if (!row.isActive) return;
  const updated = await ok("POST", base + item.kind + "/" + item.id + "/retire", { expectedRevision: row.revision });
  assert.equal(updated.id, item.id); assert.equal(updated.isActive, false); assert.equal(updated.revision, row.revision + 1);
  item.active = false; item.revision = updated.revision; persist();
  checkRow((await resolve(item.kind, [item.id]))[0], item);
  const stale = await request("POST", base + item.kind + "/" + item.id + "/retire", { expectedRevision: row.revision });
  assert.equal(stale.status, 409);
  assert.equal((await list(item.kind, 1, item.code)).totalCount, 0);
}
async function finish() {
  manifest = JSON.parse(fs.readFileSync(file, "utf8"));
  assert.equal(manifest.version, 1); assert.equal(manifest.edition, edition);
  assert.equal(manifest.host, host); assert.equal(manifest.actor, actor);
  assert(/^S08A-[0-9A-F]{12}$/.test(manifest.tag));
  assert.equal(manifest.items.length, 22);
  assert(manifest.items.every(i => ["MembershipLevel", "CustomerGroup"].includes(i.kind) && i.code.startsWith(manifest.tag + "-")));
  if (mode === "retire") {
    assert(manifest.preparedAt, "Prepare must have completed");
    await retireItem(manifest.items.find(i => i.kind === "MembershipLevel"));
  } else {
    for (const item of manifest.items) await retireItem(item);
  }
  manifest.lastAction = mode; manifest.updatedAt = new Date().toISOString(); persist();
}
(mode === "prepare" ? prepare() : finish()).catch(error => { console.error(error.message); process.exitCode = 1; });
