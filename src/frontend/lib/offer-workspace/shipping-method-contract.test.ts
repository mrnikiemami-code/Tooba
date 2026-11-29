import assert from "node:assert/strict";
import test from "node:test";
import { mapShippingMethodsPage } from "./shipping-method-contract.ts";

const row = (methodId: string) => ({ methodId, serviceCode: "service", optionCode: null, label: "روش ارسال" });
const payload = { responsibility: "Platform", shippingTypeId: "type", mode: "Specific", selectedMethodIds: ["chosen"],
  methods: [row("next")], selectedMethods: [row("chosen")], page: 2, pageSize: 100, totalCount: 101 };

test("paged candidates and selected identities outside the page remain separate", () => {
  const parsed = mapShippingMethodsPage(payload);
  assert.equal(parsed?.page, 2);
  assert.deepEqual(parsed?.methods.map(x => x.methodId), ["next"]);
  assert.deepEqual(parsed?.selectedMethods?.map(x => x.methodId), ["chosen"]);
});
test("duplicate identities, oversized pages and malformed responses fail closed", () => {
  assert.equal(mapShippingMethodsPage({ ...payload, methods: [row("next"), row("next")] }), null);
  assert.equal(mapShippingMethodsPage({ ...payload, pageSize: 101 }), null);
  assert.equal(mapShippingMethodsPage({ ...payload, selectedMethods: undefined }), null);
});
