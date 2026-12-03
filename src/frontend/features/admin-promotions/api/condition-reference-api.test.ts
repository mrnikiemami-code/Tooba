import { test } from "node:test";
import assert from "node:assert/strict";
import { mapPromotionReferencePage } from "./condition-reference-api.ts";

test("bounded reference payload rejects duplicates, overflow and invalid totals", () => {
  const row = { id: "a", label: "Name" };
  assert.throws(() => mapPromotionReferencePage({ items: [row, row], totalCount: 2 }));
  assert.throws(() => mapPromotionReferencePage({ items: Array.from({length: 21}, (_,i) => ({id:String(i),label:"x"})), totalCount:21 }));
  assert.throws(() => mapPromotionReferencePage({ items: [row], totalCount:0 }));
});
test("missing reference label stays unavailable, not a raw id", () => {
  assert.deepEqual(mapPromotionReferencePage({ items: [{id:"a",label:""}], totalCount:1 }).rows,
    [{id:"a",label:"",source:"unavailable"}]);
});
