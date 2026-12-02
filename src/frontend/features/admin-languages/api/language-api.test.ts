import assert from "node:assert/strict";
import test from "node:test";
import { loadAdminLanguages } from "./language-api.ts";

test("admin registry reads real prefixes and fails closed on malformed or duplicate records", async () => {
  const original = globalThis.fetch;
  let payload: unknown = [];
  const row = { languageId: "00000000-0000-4000-8000-000000000001", code: "ar-SA", urlPrefix: "ar",
    direction: "rtl", culture: "ar-SA", active: true, sortOrder: 1 };
  globalThis.fetch = async (input, init) => {
    assert.equal(input, "/v1/admin/languages");
    assert.equal(init?.cache, "no-store");
    return new Response(JSON.stringify(payload), { status: 200 });
  };
  try {
    payload = [row];
    const loaded = await loadAdminLanguages();
    assert.equal(loaded.state, "ok");
    assert.equal(loaded.data?.[0].urlPrefix, "ar");
    for (const bad of [{}, [row, row], [{ ...row, active: undefined }], [{ ...row, languageId: "" }], [{ ...row, urlPrefix: "/ar" }]]) {
      payload = bad;
      const result = await loadAdminLanguages();
      assert.equal(result.state, "error");
      assert.equal(result.data, null);
    }
  } finally {
    globalThis.fetch = original;
  }
});
