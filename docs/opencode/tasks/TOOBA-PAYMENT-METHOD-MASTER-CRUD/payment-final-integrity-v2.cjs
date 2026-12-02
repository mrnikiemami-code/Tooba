"use strict";
// Architect verifier for the physical FK invariant. Run only after canonical DEV
// preflight, verified backup and migration of the SAME selected edition.
const assert = require("node:assert/strict");
const { randomUUID } = require("node:crypto");
const { execFileSync, spawn } = require("node:child_process");
const fs = require("node:fs");
const path = require("node:path");
const root = execFileSync("git", ["rev-parse", "--show-toplevel"], { encoding: "utf8" }).trim();
const candidate = execFileSync("git", ["rev-parse", "HEAD"], { encoding: "utf8" }).trim();
const db = process.env.TOOBA_DB;
const edition = { tooba_alpha: "SingleStore", tooba_marketplace: "Marketplace" }[db];
const run = randomUUID();
const endpoint = "http://127.0.0.1:5088/v1/admin/payment-methods";
const checks = [];
const fixtures = [];
const sessions = [];
let status = "NOT_RUN", actor;
const args = () => ["exec", "-i", "postgres-db", "psql", "-X", "-Aqt", "-v", "ON_ERROR_STOP=1", "-v", "VERBOSITY=verbose", "-U", "admin", "-d", db];
const delay = ms => new Promise(resolve => setTimeout(resolve, ms));
function check(id, actual, expected) {
  checks.push({ id, actual, expected });
  assert.deepEqual(actual, expected, id);
}
function sql(q) {
  return execFileSync("docker", [...args(), "-c", q], { encoding: "utf8", timeout: 15000 }).trim();
}
async function api(method, suffix = "", body) {
  const response = await fetch(endpoint + suffix, {
    method, headers: { "X-Tooba-Dev-Actor-User-Id": actor, Accept: "application/json", "Content-Type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
    signal: AbortSignal.timeout(25000)
  });
  const raw = await response.text();
  let data = null;
  try { data = JSON.parse(raw); } catch { /* 204/no body */ }
  return { status: response.status, data };
}
async function until(pred, message) {
  for (let i = 0; i < 80; i++) {
    if (pred()) return;
    await delay(100);
  }
  throw Error(message);
}
function openSession() {
  const child = spawn("docker", args(), { stdio: ["pipe", "pipe", "pipe"] });
  const session = { child, stdout: "", stderr: "", exited: false, result: null };
  child.stdout.on("data", data => session.stdout += data.toString());
  child.stderr.on("data", data => session.stderr += data.toString());
  session.done = new Promise(resolve => {
    child.on("error", error => { session.exited = true; session.result = { code: -1, error: String(error), stderr: session.stderr }; resolve(session.result); });
    child.on("close", code => { session.exited = true; session.result = { code, stderr: session.stderr, stdout: session.stdout }; resolve(session.result); });
  });
  // A failed child may close stdin while a rollback/cleanup is being sent.
  child.stdin.on("error", error => { session.stderr += String(error); });
  session.send = command => child.stdin.write(command + "\n");
  session.finish = command => {
    if (!session.exited) child.stdin.end(command + "\n");
    return session.done;
  };
  sessions.push(session);
  return session;
}
async function startTransaction(statement) {
  const tx = openSession();
  const marker = "AQ_READY_" + randomUUID();
  tx.send("SET statement_timeout = '20s'; BEGIN; SELECT pg_backend_pid(); " + statement + ";");
  tx.send("\\echo " + marker);
  await until(() => tx.stdout.includes(marker) || tx.exited, "transaction did not become ready");
  assert(!tx.exited && tx.stdout.includes(marker), tx.stderr);
  const pid = tx.stdout.split(/\r?\n/).map(x => x.trim()).find(x => /^\d+$/.test(x));
  assert(pid, "missing backend PID");
  tx.pid = Number(pid);
  return tx;
}
async function waitForBlocker(tx) {
  await until(() => Number(sql("select count(*) from pg_stat_activity where " + tx.pid + " = ANY(pg_blocking_pids(pid))")) > 0, "no observed PostgreSQL lock waiter");
}
async function createFixture(label) {
  const code = "aq-" + label + "-" + randomUUID();
  const payment = randomUUID();
  const f = { code, payment, attempt: randomUUID(), checkout: randomUUID(), id: null, updatedAt: null };
  fixtures.push(f);
  const created = await api("POST", "", { code, name: "AQ " + label, accountingCode: null, methodType: "Manual", isActive: true, sortOrder: 80, translations: [] });
  check(label + "-create", created.status, 201);
  assert(/^[0-9a-f-]{36}$/i.test(created.data.id));
  f.id = created.data.id;
  f.updatedAt = created.data.updatedAt;
  check(label + "-fixture", methodCount(f), 1);
  return f;
}
function methodCount(f) {
  return Number(sql("select count(*) from payment.payment_methods where code='" + f.code + "'"));
}
function paymentCount(f) {
  return Number(sql("select count(*) from payment.payments where payment_id='" + f.payment + "'"));
}
function insertPayment(f, explicit = null) {
  const columns = "payment_id,checkout_id,amount,currency,status,provider_code,idempotency_key,created_at,updated_at";
  const values = "'" + f.payment + "','" + f.checkout + "',1000,'IRR','Pending','" + f.code + "','" + f.code + "',now(),now()";
  return "insert into payment.payments(" + columns + (explicit ? ",payment_method_id" : "") + ") values (" + values + (explicit ? ",'" + explicit + "'" : "") + ")";
}
function deleteApi(f) {
  return api("DELETE", "/" + f.id + "?expectedUpdatedAt=" + encodeURIComponent(f.updatedAt));
}
async function insertFirst(commit) {
  const id = commit ? "insert-commit-first" : "insert-rollback-first";
  const f = await createFixture(id);
  const tx = await startTransaction(insertPayment(f));
  // Catch early rejection immediately; no unhandled promise or missed process exit.
  const pendingDelete = deleteApi(f).then(response => ({ response }), error => ({ error }));
  try {
    await waitForBlocker(tx);
    check(id + "-block-observed", true, true);
    check(id + "-transaction-exit", (await tx.finish(commit ? "COMMIT;" : "ROLLBACK;")).code, 0);
    const result = await pendingDelete;
    if (result.error) throw result.error;
    check(id + "-http", result.response.status, commit ? 409 : 204);
    if (commit) check(id + "-semantic", result.response.data?.errorCode, "payment.method.has_dependencies");
    check(id + "-payment", paymentCount(f), commit ? 1 : 0);
    check(id + "-method", methodCount(f), commit ? 1 : 0);
    if (commit) check(id + "-fk-identity", sql("select payment_method_id from payment.payments where payment_id='" + f.payment + "'"), f.id);
  } finally {
    if (!tx.exited) await tx.finish("ROLLBACK;");
    await pendingDelete;
  }
}
async function deleteFirst(commit) {
  const id = commit ? "delete-commit-first" : "delete-rollback-first";
  const f = await createFixture(id);
  const tx = await startTransaction("delete from payment.payment_methods where payment_method_id='" + f.id + "'");
  const insert = openSession();
  const pending = insert.finish("SET statement_timeout = '20s'; " + insertPayment(f, f.id) + ";");
  try {
    await waitForBlocker(tx);
    check(id + "-block-observed", true, true);
    check(id + "-transaction-exit", (await tx.finish(commit ? "COMMIT;" : "ROLLBACK;")).code, 0);
    const outcome = await pending;
    if (commit) {
      check(id + "-insert-rejected", outcome.code !== 0, true);
      check(id + "-sqlstate", /23503/.test(outcome.stderr), true);
    } else check(id + "-insert-committed", outcome.code, 0);
    check(id + "-payment", paymentCount(f), commit ? 0 : 1);
    check(id + "-method", methodCount(f), commit ? 0 : 1);
  } finally {
    if (!tx.exited) await tx.finish("ROLLBACK;");
    await pending;
  }
}
async function dependencyKinds() {
  const f = await createFixture("dependencies");
  sql("insert into payment.payment_method_hold_overrides(provider_code,online_payment_hold_hours,updated_at) values ('" + f.code + "',24,now())");
  check("hold-fk-identity", sql("select payment_method_id from payment.payment_method_hold_overrides where provider_code='" + f.code + "'"), f.id);
  check("hold-can-delete", (await api("GET", "/" + f.id)).data?.canDelete, false);
  const holdDelete = await deleteApi(f);
  check("hold-delete-status", holdDelete.status, 409);
  check("hold-delete-code", holdDelete.data?.errorCode, "payment.method.has_dependencies");
  sql("delete from payment.payment_method_hold_overrides where provider_code='" + f.code + "'");
  sql(insertPayment(f));
  sql("insert into payment.attempts(attempt_id,payment_id,provider_code,provider_request_reference,status,created_at) values ('" + f.attempt + "','" + f.payment + "','" + f.code + "','" + f.code + "-attempt','Pending',now())");
  check("attempt-inherits-method", sql("select payment_method_id from payment.attempts where attempt_id='" + f.attempt + "'"), f.id);
  check("payment-can-delete", (await api("GET", "/" + f.id)).data?.canDelete, false);
  const paymentDelete = await deleteApi(f);
  check("payment-delete-status", paymentDelete.status, 409);
  check("payment-delete-code", paymentDelete.data?.errorCode, "payment.method.has_dependencies");
  check("dependency-payment-preserved", paymentCount(f), 1);
  check("dependency-method-preserved", methodCount(f), 1);
}
async function rejectedIdentity() {
  const f = await createFixture("bad-identity");
  const other = await createFixture("other-identity");
  const tx = openSession();
  const outcome = await tx.finish(insertPayment(f, other.id) + ";");
  check("wrong-id-rejected", outcome.code !== 0 && /23514/.test(outcome.stderr), true);
  check("wrong-id-no-payment", paymentCount(f), 0);
}
async function cleanup(f) {
  sql("delete from payment.attempts where attempt_id='" + f.attempt + "'; delete from payment.payment_method_hold_overrides where provider_code='" + f.code + "'; delete from payment.payments where payment_id='" + f.payment + "'");
  if (methodCount(f)) {
    const current = await api("GET", "/" + f.id);
    assert.equal(current.status, 200);
    f.updatedAt = current.data.updatedAt;
    check("cleanup-delete-" + f.code, (await deleteApi(f)).status, 204);
  }
  check("cleanup-method-" + f.code, methodCount(f), 0);
  check("cleanup-payment-" + f.code, paymentCount(f), 0);
}
(async () => {
  try {
    if (!edition) { checks.push({ id: "approved-db-required", reason: "Set TOOBA_DB after verified DEV preflight." }); return; }
    check("db-name", sql("select current_database()"), db);
    check("restrictive-fks", Number(sql("select count(*) from pg_constraint where connamespace='payment'::regnamespace and contype='f' and confdeltype='r' and convalidated and conname in ('fk_payments_method_reference','fk_attempts_method_reference','fk_payment_method_hold_overrides_method_reference')")), 3);
    const context = await fetch("http://127.0.0.1:5088/v1/admin/dev-context", { signal: AbortSignal.timeout(15000) });
    check("dev-context", context.status, 200);
    actor = (await context.json()).actorUserId;
    assert(/^[0-9a-f-]{36}$/i.test(actor), "valid DEV actor required");
    await dependencyKinds();
    await insertFirst(true);
    await insertFirst(false);
    await deleteFirst(true);
    await deleteFirst(false);
    await rejectedIdentity();
    status = "PASS";
  } catch (error) {
    status = "FAIL";
    checks.push({ id: "fatal", reason: String(error) });
  } finally {
    for (const tx of sessions) {
      if (!tx.exited) {
        tx.child.kill();
        await tx.done;
      }
    }
    for (const f of fixtures) {
      try { await cleanup(f); } catch (error) { status = "FAIL"; checks.push({ id: "cleanup-failure", code: f.code, reason: String(error) }); }
    }
    const result = { candidate, edition: edition || null, db: edition ? db : null, status, checks };
    fs.writeFileSync(path.join(root, "docs/opencode/tasks/TOOBA-PAYMENT-METHOD-MASTER-CRUD", "payment-integrity-v2-" + run + ".json"), JSON.stringify(result, null, 2) + "\n", { flag: "wx" });
    console.log(JSON.stringify(result, null, 2));
    if (status !== "PASS") process.exitCode = 1;
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
