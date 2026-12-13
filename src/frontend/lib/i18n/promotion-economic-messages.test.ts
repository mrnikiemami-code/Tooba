import assert from "node:assert/strict";
import test from "node:test";
import { promotionEconomicMessagesFor, promotionEconomicText } from "./promotion-economic-messages.ts";

test("economic resources resolve fa/en/ru from the registry culture and fall back to en", () => {
  const fa = promotionEconomicMessagesFor("fa-IR");
  const en = promotionEconomicMessagesFor("en-US");
  const ru = promotionEconomicMessagesFor("ru-RU");
  assert.equal(fa.benefitsTitle, "مزایا و بستهٔ اقتصادی");
  assert.equal(en.benefitsTitle, "Benefits and economic bundle");
  assert.equal(ru.benefitsTitle, "Выгоды и экономический набор");
  // Unknown or unsupported cultures fall back to English, never to a hard-coded FA-only default.
  assert.equal(promotionEconomicMessagesFor("de-DE").benefitsTitle, en.benefitsTitle);
  assert.equal(promotionEconomicMessagesFor("fa").bundleTitle, fa.bundleTitle);
});

test("all three resource maps expose exactly the same keys", () => {
  const maps = ["fa-IR", "en-US", "ru-RU"].map(promotionEconomicMessagesFor);
  const keys = Object.keys(maps[0]!).sort();
  for (const map of maps.slice(1)) {
    assert.deepEqual(Object.keys(map).sort(), keys);
  }
});

test("templates substitute named values without touching other text", () => {
  assert.equal(promotionEconomicText(promotionEconomicMessagesFor("en-US").validationIssues, { count: 3 }), "3 incomplete or undecided item(s)");
  assert.equal(promotionEconomicText(promotionEconomicMessagesFor("en-US").currencyLabel, { currency: "IRR" }), "Registered currency: IRR");
});
