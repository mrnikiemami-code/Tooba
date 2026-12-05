import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import test from "node:test";
import { fileURLToPath } from "node:url";
import { mapAdminCustomers, loadAdminCustomers, queryAdminCustomersGrid } from "./api/customers-api.ts";
import { DEFAULT_GRID_QUERY } from "../../design-system/app-data-grid/grid-query-mapper.ts";

const feRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../..");
const featureRoot = path.join(feRoot, "features/admin-customers");

test("admin-customers public boundary exports screen and API", () => {
  const index = fs.readFileSync(path.join(featureRoot, "index.ts"), "utf8");
  assert.match(index, /AdminCustomersScreen/);
  assert.match(index, /loadAdminCustomers/);
  assert.match(index, /queryAdminCustomersGrid/);
  assert.match(index, /mapAdminCustomers/);
});

test("customers route stays thin composition through public boundary", () => {
  const page = fs.readFileSync(path.join(feRoot, "app/admin/customers/page.tsx"), "utf8");
  assert.match(page, /features\/admin-customers/);
  assert.doesNotMatch(page, /admin-screens/);
  assert.ok(!page.includes("use client"));
});

test("customers API maps Host payload without CRM invention", () => {
  const api = fs.readFileSync(path.join(featureRoot, "api/customers-api.ts"), "utf8");
  assert.match(api, /lib\/admin\/admin-result/);
  assert.match(api, /\/v1\/admin\/customers/);
  assert.doesNotMatch(api, /from ["'].*admin-api/);
  const rows = mapAdminCustomers([{ ActorUserId: "u1", DisplayName: "مینا", OrderCount: 4, LastOrderAt: "2026-08-25T00:00:00Z" }]);
  assert.equal(rows[0]?.orderCount, 4);
  assert.equal(rows[0]?.displayName, "مینا");
});

test("customers screen keeps grid markers and query wiring", () => {
  const screen = fs.readFileSync(path.join(featureRoot, "components/customers-screen.tsx"), "utf8");
  assert.match(screen, /testId=["']admin-customers["']/);
  assert.match(screen, /queryAdminCustomersGrid/);
  assert.match(screen, /["']use client["']/);
});

test("admin-api no longer owns customers list capability exports", () => {
  const api = fs.readFileSync(path.join(feRoot, "app/admin/admin-api.ts"), "utf8");
  assert.doesNotMatch(api, /export interface AdminCustomerRow/);
  assert.doesNotMatch(api, /export function loadAdminCustomers/);
  assert.doesNotMatch(api, /export function mapAdminCustomers/);
  assert.doesNotMatch(api, /export function queryAdminCustomersGrid/);
});

test("customers list exposes server denied", async () => {
  const originalFetch = globalThis.fetch;
  globalThis.fetch = (async () => new Response(null, { status: 403 })) as typeof fetch;
  try {
    assert.equal((await loadAdminCustomers()).state, "denied");
  } finally {
    globalThis.fetch = originalFetch;
  }
});


test("customer row mapper rejects missing stable IDs and ignores malformed entries", () => {
  const rows = mapAdminCustomers([
    null,
    undefined,
    { DisplayName: "No identity" },
    { CustomerUserId: "customer-1", DisplayName: "Valid customer" },
  ]);
  assert.equal(rows.length, 1);
  assert.equal(rows[0]?.id, "customer-1");
});

test("customer grid query maps the backend CustomerUserId into a stable row ID", async () => {
  const originalFetch = globalThis.fetch;
  globalThis.fetch = (async () => new Response(JSON.stringify({
    items: [{ customerUserId: "customer-1", displayName: "Customer One", orderCount: 2, lastOrderAt: "2026-12-01T00:00:00Z", status: "Active" }],
    page: 1,
    pageSize: 20,
    totalCount: 1,
  }), { status: 200 })) as typeof fetch;
  try {
    const result = await queryAdminCustomersGrid(DEFAULT_GRID_QUERY);
    assert.equal(result.source, "host");
    assert.equal(result.page.rows.length, 1);
    assert.equal(result.page.rows[0]?.id, "customer-1");
  } finally {
    globalThis.fetch = originalFetch;
  }
});

test("customer grid query preserves malformed-row diagnostics instead of returning undefined rows", async () => {
  const originalFetch = globalThis.fetch;
  globalThis.fetch = (async () => new Response(JSON.stringify({
    items: [{ displayName: "Missing identity" }],
    page: 1,
    pageSize: 20,
    totalCount: 1,
  }), { status: 200 })) as typeof fetch;
  try {
    const result = await queryAdminCustomersGrid(DEFAULT_GRID_QUERY);
    assert.equal(result.source, "error");
    assert.deepEqual(result.page.rows, []);
    assert.equal(result.message, "admin-grid-row-map-failed:0");
  } finally {
    globalThis.fetch = originalFetch;
  }
});

test("customer grid query keeps a legitimate empty result distinct from an error", async () => {
  const originalFetch = globalThis.fetch;
  globalThis.fetch = (async () => new Response(JSON.stringify({
    items: [],
    page: 1,
    pageSize: 20,
    totalCount: 0,
  }), { status: 200 })) as typeof fetch;
  try {
    const result = await queryAdminCustomersGrid(DEFAULT_GRID_QUERY);
    assert.equal(result.source, "host");
    assert.deepEqual(result.page.rows, []);
    assert.equal(result.page.total, 0);
  } finally {
    globalThis.fetch = originalFetch;
  }
});
