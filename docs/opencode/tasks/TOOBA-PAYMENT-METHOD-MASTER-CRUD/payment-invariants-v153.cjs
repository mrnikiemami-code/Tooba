"use strict";
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const { execFileSync } = require("node:child_process");
const ROOT = execFileSync("git", ["rev-parse", "--show-toplevel"], { encoding: "utf8" }).trim();
const API = "http://127.0.0.1:5088";
const checks = [];
const verify = (id, observed, expected) => { checks.push({ id, observed, expected }); assert.deepEqual(observed, expected, id); };
(async () => {
  const dev = await fetch(API + "/v1/admin/dev-context").then(r => r.json());
  const headers = { "X-Tooba-Dev-Actor-User-Id": dev.actorUserId, "Content-Type": "application/json", Accept: "application/json" };
  const languages = await fetch(API + "/v1/admin/languages", { headers }).then(r => r.json());
  const fa = languages.find(row => row.code === "fa-IR").languageId;
  const code = "inv-" + Date.now();
  let created;
  let status = "FAIL";
  try {
    const create = await fetch(API + "/v1/admin/payment-methods", { method: "POST", headers, body: JSON.stringify({ code, name: "Invariant", accountingCode: null, methodType: "Manual", isActive: true, sortOrder: 60, translations: [{ languageId: fa, name: "ثابت" }] }) });
    created = await create.json();
    verify("create", create.status, 201);
    verify("accounting-optional", created.accountingCode ?? null, null);
    const listed = await fetch(API + "/v1/admin/payment-methods/" + created.id, { headers }).then(r => r.json());
    created = listed;
    const firstToken = created.updatedAt;
    const updateBody = expected => ({ name: "Invariant 2", accountingCode: null, methodType: "Manual", isActive: true, sortOrder: 61, translations: [{ languageId: fa, name: "ثابت ۲" }], expectedUpdatedAt: expected });
    const okUpdate = await fetch(API + "/v1/admin/payment-methods/" + created.id, { method: "PUT", headers, body: JSON.stringify(updateBody(firstToken)) });
    const updated = await okUpdate.json();
    verify("update", okUpdate.status, 200);
    const stale = await fetch(API + "/v1/admin/payment-methods/" + created.id, { method: "PUT", headers, body: JSON.stringify(updateBody(firstToken)) });
    const staleBody = await stale.json();
    verify("stale-write-rejected", stale.status, 409);
    verify("stale-write-code", staleBody.errorCode, "payment.method.concurrency_conflict");
    const afterUpdate = await fetch(API + "/v1/admin/payment-methods/" + created.id, { headers }).then(r => r.json());
    const typeChange = await fetch(API + "/v1/admin/payment-methods/" + created.id, { method: "PUT", headers, body: JSON.stringify({ ...updateBody(afterUpdate.updatedAt), methodType: "Gateway" }) });
    const typeBody = await typeChange.json();
    verify("execution-type-immutable", typeChange.status, 400);
    verify("execution-type-code", typeBody.errorCode, "payment.method.type_invalid");
    const badLanguage = await fetch(API + "/v1/admin/payment-methods/" + created.id, { method: "PUT", headers, body: JSON.stringify({ ...updateBody(afterUpdate.updatedAt), translations: [{ languageId: "00000000-0000-0000-0000-000000000000", name: "bad" }] }) });
    verify("unknown-language-rejected", badLanguage.status, 400);

    const manual = await fetch(API + "/v1/admin/payment-methods/01900000-0000-7000-8000-000000000002", { headers }).then(r => r.json());
    const manualBody = expected => ({ name: manual.name, accountingCode: manual.accountingCode ?? null, methodType: "Manual", isActive: false, sortOrder: manual.sortOrder, translations: manual.translations, expectedUpdatedAt: expected });
    const off = await fetch(API + "/v1/admin/payment-methods/" + manual.id, { method: "PUT", headers, body: JSON.stringify(manualBody(manual.updatedAt)) });
    verify("manual-deactivate", off.status, 200);
    const storeOff = await fetch(API + "/v1/storefront/payment-methods", { headers }).then(r => r.json());
    verify("inactive-not-selectable", storeOff.methods.some(row => row.code === "manual"), false);
    const offRow = await fetch(API + "/v1/admin/payment-methods/" + manual.id, { headers }).then(r => r.json());
    const on = await fetch(API + "/v1/admin/payment-methods/" + manual.id, { method: "PUT", headers, body: JSON.stringify({ ...manualBody(offRow.updatedAt), isActive: true }) });
    verify("manual-restore", on.status, 200);
    const storeOn = await fetch(API + "/v1/storefront/payment-methods", { headers }).then(r => r.json());
    verify("active-restored", storeOn.methods.some(row => row.code === "manual"), true);

    const systemDelete = await fetch(API + "/v1/admin/payment-methods/01900000-0000-7000-8000-000000000001?expectedUpdatedAt=" + encodeURIComponent(new Date().toISOString()), { method: "DELETE", headers });
    verify("system-delete-rejected", systemDelete.status, 409);
    const fresh = await fetch(API + "/v1/admin/payment-methods/" + created.id, { headers }).then(r => r.json());
    const staleDelete = await fetch(API + "/v1/admin/payment-methods/" + created.id + "?expectedUpdatedAt=" + encodeURIComponent(firstToken), { method: "DELETE", headers });
    verify("stale-delete-rejected", staleDelete.status, 409);
    const deleteOk = await fetch(API + "/v1/admin/payment-methods/" + created.id + "?expectedUpdatedAt=" + encodeURIComponent(fresh.updatedAt), { method: "DELETE", headers });
    verify("delete", deleteOk.status, 204);
    created = null;
    status = "PASS";
  } catch (e) {
    checks.push({ id: "fatal", observed: String(e), expected: null });
  } finally {
    if (created?.id) {
      try {
        const current = await fetch(API + "/v1/admin/payment-methods/" + created.id, { headers });
        if (current.ok) {
          const row = await current.json();
          await fetch(API + "/v1/admin/payment-methods/" + created.id + "?expectedUpdatedAt=" + encodeURIComponent(row.updatedAt), { method: "DELETE", headers });
        }
      } catch { /* evidence identifies cleanup failure */ }
    }
    const result = { candidate: execFileSync("git", ["rev-parse", "HEAD"], { encoding: "utf8" }).trim(), status, checks };
    fs.writeFileSync(path.join(ROOT, "docs/opencode/tasks/TOOBA-PAYMENT-METHOD-MASTER-CRUD/payment-invariants-v153-result.json"), JSON.stringify(result, null, 2) + "\n");
    console.log(JSON.stringify(result, null, 2));
    if (status !== "PASS") process.exitCode = 1;
  }
})();



