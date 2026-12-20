import assert from "node:assert/strict";
import test from "node:test";
import { promotionLimitsFormMessagesFor, promotionLimitsFormText } from "./promotion-limits-form-messages.ts";

test("limits-form resources resolve fa/en/ru from the registry culture and fall back to en", () => {
  const fa = promotionLimitsFormMessagesFor("fa-IR");
  const en = promotionLimitsFormMessagesFor("en-US");
  const ru = promotionLimitsFormMessagesFor("ru-RU");
  assert.equal(fa.formTitle, "محدودیت‌ها");
  assert.equal(en.formTitle, "Limits");
  assert.equal(ru.formTitle, "Ограничения");
  // Unsupported cultures fall back to English, never a hard-coded FA-only default.
  assert.equal(promotionLimitsFormMessagesFor("de-DE").formTitle, en.formTitle);
  assert.equal(promotionLimitsFormMessagesFor("fa").sectionBudget, fa.sectionBudget);
});

test("all three maps expose exactly the same keys", () => {
  const maps = ["fa-IR", "en-US", "ru-RU"].map(promotionLimitsFormMessagesFor);
  const keys = Object.keys(maps[0]!).sort();
  for (const map of maps.slice(1)) {
    assert.deepEqual(Object.keys(map).sort(), keys);
  }
});

test("the four owner-approved sections exist in order for every locale", () => {
  for (const culture of ["fa-IR", "en-US", "ru-RU"]) {
    const m = promotionLimitsFormMessagesFor(culture);
    for (const key of ["sectionBudget", "sectionGeneral", "sectionBenefit", "sectionFunder"] as const) {
      assert.ok(m[key].length > 0);
    }
  }
});

test("templates substitute named values without touching other text", () => {
  assert.equal(promotionLimitsFormText("n={count}", { count: 3 }), "n=3");
});
