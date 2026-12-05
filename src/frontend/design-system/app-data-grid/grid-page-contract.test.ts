import assert from "node:assert/strict";
import test from "node:test";
import { assertGridServerPage } from "./grid-page-contract.ts";

type CustomerRow = { id: string; displayName: string };

test("accepts an empty server page and a page with stable customer IDs", () => {
  assert.deepEqual(assertGridServerPage<CustomerRow>({ rows: [], total: 0 }), {
    rows: [],
    total: 0,
  });

  const page = {
    rows: [{ id: "customer-1", displayName: "Customer One" }],
    total: 1,
  };
  assert.deepEqual(assertGridServerPage<CustomerRow>(page), page);
});

test("rejects an undefined row before it can reach AG Grid", () => {
  assert.throws(
    () => assertGridServerPage<CustomerRow>({
      rows: [{ id: "customer-1", displayName: "Customer One" }, undefined],
      total: 2,
    }),
    /app-data-grid-row-id-invalid:1/,
  );
});

test("rejects null, missing, non-string and blank row identities", () => {
  for (const row of [
    null,
    {},
    { id: 42 },
    { id: "" },
    { id: "   " },
  ]) {
    assert.throws(
      () => assertGridServerPage<CustomerRow>({ rows: [row], total: 1 }),
      /app-data-grid-row-id-invalid:0/,
    );
  }
});

test("rejects invalid page and total contracts", () => {
  assert.throws(
    () => assertGridServerPage<CustomerRow>(undefined),
    /app-data-grid-page-invalid/,
  );
  assert.throws(
    () => assertGridServerPage<CustomerRow>({ rows: {}, total: 0 }),
    /app-data-grid-rows-invalid/,
  );
  assert.throws(
    () => assertGridServerPage<CustomerRow>({ rows: [], total: -1 }),
    /app-data-grid-total-invalid/,
  );
  assert.throws(
    () => assertGridServerPage<CustomerRow>({ rows: [], total: 1.5 }),
    /app-data-grid-total-invalid/,
  );
});
