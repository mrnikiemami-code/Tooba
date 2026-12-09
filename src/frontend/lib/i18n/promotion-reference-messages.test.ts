import assert from "node:assert/strict";
import test from "node:test";
import { promotionReferenceMessagesFor } from "./messages.ts";
import { legacyResourceLocaleForCulture } from "./locale.ts";
import { parseRegistryLanguages } from "./registry-locale-model.ts";

test("promotion picker resources resolve registry cultures with explicit text fallback", () => {
  assert.equal(promotionReferenceMessagesFor("fa-AF").refColumn, "نام / کد");
  assert.equal(promotionReferenceMessagesFor("en-GB").refColumn, "Name / code");
  assert.deepEqual(promotionReferenceMessagesFor("ar-SA"), promotionReferenceMessagesFor("en-US"));
  assert.deepEqual(Object.keys(promotionReferenceMessagesFor("fa-IR")).sort(), Object.keys(promotionReferenceMessagesFor("en-US")).sort());
});

test("resource fallback does not replace configured culture or direction", () => {
  const [row] = parseRegistryLanguages([{code:"ar-SA",urlPrefix:"ar",culture:"ar-SA",direction:"rtl",calendarDisplay:"gregorian",isActive:true,isDefault:true}]);
  assert.equal(row?.culture, "ar-SA");
  assert.equal(legacyResourceLocaleForCulture(row!.culture), "en");
  assert.equal(legacyResourceLocaleForCulture("fa-AF"), "fa");
  assert.equal(row?.direction, "rtl");
  assert.equal(promotionReferenceMessagesFor(row!.culture).refColumn, "Name / code");
  assert.equal(new Intl.NumberFormat(row!.culture).format(1234), "١٬٢٣٤");
});
