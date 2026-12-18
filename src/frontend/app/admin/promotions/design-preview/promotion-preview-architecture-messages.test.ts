import assert from "node:assert/strict";
import test from "node:test";
import { previewMessagesFa, previewMessagesEn, previewMessagesRu, promotionPreviewLegacyMessagesFor } from "../../../../lib/i18n/promotion-preview-legacy-messages.ts";
import { promotionPreviewOwnerText } from "../../../../lib/i18n/promotion-preview-owner-messages.ts";
import { ownerConditionLabel, OWNER_CONDITIONS, ownerNewCondition, ownerConditionSummary } from "./preview-owner-conditions.ts";
import { previewMessages, formatPreviewNumber, formatPreviewDate } from "./preview-i18n.ts";

const keys = Object.keys(previewMessagesFa).sort();
const placeholders = (value: string) => [...value.matchAll(/\{[^{}]+\}/g)].map(m => m[0]).sort();
test("legacy preview resource catalogs have exact key and placeholder parity across FA/EN/RU", () => {
  assert.deepEqual(Object.keys(previewMessagesEn).sort(), keys);
  assert.deepEqual(Object.keys(previewMessagesRu).sort(), keys);
  for (const key of keys as (keyof typeof previewMessagesFa)[]) {
    assert.ok(previewMessagesRu[key].trim(), key);
    assert.deepEqual(placeholders(previewMessagesRu[key]), placeholders(previewMessagesEn[key]), key);
    assert.deepEqual(placeholders(previewMessagesFa[key]), placeholders(previewMessagesEn[key]), key);
  }
});
test("legacy resource resolution uses actual culture, preserves historical FA/EN aliases, and has explicit fallback", () => {
  assert.equal(promotionPreviewLegacyMessagesFor("ru-RU"), previewMessagesRu);
  assert.equal(previewMessages("ru"), previewMessagesRu);
  assert.equal(previewMessages("fa"), previewMessagesFa);
  assert.equal(previewMessages("en-US"), previewMessagesEn);
  assert.equal(previewMessages("de-DE"), previewMessagesEn);
  assert.equal(formatPreviewNumber(1234, "ru-RU"), new Intl.NumberFormat("ru-RU").format(1234));
  assert.equal(formatPreviewDate("2026-12-18T00:00:00Z", "en-US"), formatPreviewDate("2026-12-18T00:00:00Z", "en"));
});
test("old condition labels remain exact and all 19 Russian labels are localized", () => {
  for (const [type, , fa, en] of OWNER_CONDITIONS) {
    assert.equal(ownerConditionLabel(type, "fa-IR"), fa);
    assert.equal(ownerConditionLabel(type, "en-US"), en);
    assert.match(ownerConditionLabel(type, "ru-RU"), /[\u0400-\u04ff]/);
  }
  assert.match(ownerConditionSummary(ownerNewCondition("firstPurchase"), "ru-RU"), /Первая покупка/);
  assert.equal(promotionPreviewOwnerText("ru-RU", "conditionType"), "Тип условия");
  assert.equal(promotionPreviewOwnerText("en-US", "conditionType"), "Condition type");
});
