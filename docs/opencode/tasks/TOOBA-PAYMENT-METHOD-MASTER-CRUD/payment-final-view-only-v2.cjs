"use strict";
// Run against the existing managed DEV edition only. Requires an independently
// provisioned real view-only tenant/platform member. Never edits access-control tables.
const assert = require("node:assert/strict");
const { randomUUID } = require("node:crypto");
const { execFileSync } = require("node:child_process");
const fs = require("node:fs");
const path = require("node:path");
const root = execFileSync("git", ["rev-parse", "--show-toplevel"], { encoding: "utf8" }).trim();
const candidate = execFileSync("git", ["rev-parse", "HEAD"], { encoding: "utf8" }).trim();
const db = process.env.TOOBA_DB;
const viewer = process.env.TOOBA_VIEW_ONLY_ACTOR_ID;
const edition = { tooba_alpha: "SingleStore", tooba_marketplace: "Marketplace" }[db];
const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const endpoint = "http://127.0.0.1:5088/v1/admin/payment-methods";
const checks = [];
const run = randomUUID();
const codes = ["aq-view-" + run, "aq-denied-" + run];
let status = "NOT_RUN", admin, mayHaveWritten = false;
function check(id, actual, expected) {
  checks.push({ id, actual, expected });
  assert.deepEqual(actual, expected, id);
}
async function api(actor, method = "GET", suffix = "", body) {
  const response = await fetch(endpoint + suffix, {
    method, headers: { "X-Tooba-Dev-Actor-User-Id": actor, Accept: "application/json",
      "Content-Type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
    signal: AbortSignal.timeout(15000)
  });
  const raw = await response.text();
  let data;
  try { data = JSON.parse(raw); } catch { data = null; }
  return { status: response.status, data };
}
function persisted(code) {
  assert(codes.includes(code));
  const q = "select coalesce(json_agg(row_to_json(m) order by m.payment_method_id), '[]'::json) from payment.payment_methods m where m.code='" + code + "'";
  return JSON.parse(execFileSync("docker", ["exec", "postgres-db", "psql", "-X", "-v", "ON_ERROR_STOP=1", "-U", "admin", "-d", db, "-At", "-c", q], { encoding: "utf8", timeout: 15000 }));
}
const payload = code => ({ code, name: "AQ disposable " + code, accountingCode: null, methodType: "Manual", isActive: true, sortOrder: 80, translations: [] });
async function cleanup(code) {
  for (const row of persisted(code)) {
    const current = await api(admin, "GET", "/" + row.payment_method_id);
    assert.equal(current.status, 200);
    const response = await api(admin, "DELETE", "/" + row.payment_method_id + "?expectedUpdatedAt=" + encodeURIComponent(current.data.updatedAt));
    assert.equal(response.status, 204, "fixture cleanup");
  }
  check("cleanup-" + code, persisted(code).length, 0);
}
(async () => {
  try {
    if (!edition || !viewer || !uuid.test(viewer)) {
      checks.push({ id: "real-viewer-required", reason: "Set TOOBA_DB to existing edition DB and TOOBA_VIEW_ONLY_ACTOR_ID to an independently provisioned member." });
      return;
    }
    const context = await fetch("http://127.0.0.1:5088/v1/admin/dev-context", { signal: AbortSignal.timeout(15000) });
    assert.equal(context.status, 200);
    admin = (await context.json()).actorUserId;
    assert(uuid.test(admin) && admin.toLowerCase() !== viewer.toLowerCase(), "distinct real actor required");
    check("admin-list", (await api(admin)).status, 200);
    check("viewer-list", (await api(viewer)).status, 200);
    check("admin-manage-probe", (await api(admin, "GET", "/manage-capability")).status, 204);
    check("viewer-manage-probe", (await api(viewer, "GET", "/manage-capability")).status, 403);
    check("preflight-fixture-absent", codes.flatMap(persisted).length, 0);
    mayHaveWritten = true;
    const created = await api(admin, "POST", "", payload(codes[0]));
    check("admin-create", created.status, 201);
    const row = created.data;
    assert(uuid.test(row.id) && typeof row.updatedAt === "string");
    const before = persisted(codes[0]);
    check("fixture-db-exists", before.length, 1);
    check("fixture-db-identity", before[0].payment_method_id, row.id);
    check("viewer-detail", (await api(viewer, "GET", "/" + row.id)).status, 200);
    check("viewer-post-forbidden", (await api(viewer, "POST", "", payload(codes[1]))).status, 403);
    check("denied-post-no-db-row", persisted(codes[1]).length, 0);
    const update = { ...payload(codes[0]), name: "UNAUTHORIZED mutation", expectedUpdatedAt: row.updatedAt };
    check("viewer-put-forbidden", (await api(viewer, "PUT", "/" + row.id, update)).status, 403);
    check("denied-put-db-unchanged", persisted(codes[0]), before);
    check("viewer-delete-forbidden", (await api(viewer, "DELETE", "/" + row.id + "?expectedUpdatedAt=" + encodeURIComponent(row.updatedAt))).status, 403);
    check("denied-delete-db-unchanged", persisted(codes[0]), before);
    check("admin-detail-after-denials", (await api(admin, "GET", "/" + row.id)).status, 200);
    status = "PASS";
  } catch (error) {
    status = "FAIL";
    checks.push({ id: "failure", reason: String(error) });
  } finally {
    if (mayHaveWritten) {
      for (const code of codes) {
        try { await cleanup(code); } catch (error) {
          status = "FAIL";
          checks.push({ id: "cleanup-failure", code, reason: String(error) });
        }
      }
    }
    const result = { candidate, edition: edition || null, db: edition ? db : null, status, checks };
    const file = path.join(root, "docs/opencode/tasks/TOOBA-PAYMENT-METHOD-MASTER-CRUD", "payment-view-only-v2-" + run + ".json");
    fs.writeFileSync(file, JSON.stringify(result, null, 2) + "\n", { flag: "wx" });
    console.log(JSON.stringify(result, null, 2));
    if (status !== "PASS") process.exitCode = 1;
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
