import assert from "node:assert/strict";
import { test } from "node:test";
import { parsePreviewGiftQuantity, parsePreviewTierInteger, parsePreviewTierPercentageBps } from "./preview-numeric-input.ts";

test("F09: gift quantity and tier percentage accept the actual culture's formatted ungrouped values", () => {
  for (const culture of ["fa-IR", "en-US", "ru-RU", "hi-IN-u-nu-deva"]) {
    const format = new Intl.NumberFormat(culture, { useGrouping: false, maximumFractionDigits: 2 });
    assert.equal(parsePreviewGiftQuantity(format.format(12.25), culture), 12.25);
    assert.equal(parsePreviewTierPercentageBps(format.format(12.25), culture), 1225);
    assert.equal(parsePreviewTierInteger(format.format(12)), 12);
    assert.equal(parsePreviewGiftQuantity("12.25", culture), 12.25);
  }
});

test("F09: an English grouping comma is not silently accepted as a decimal", () => {
  assert.equal(parsePreviewGiftQuantity("1,234", "en-US"), null);
  assert.equal(parsePreviewTierPercentageBps("1,23", "en-US"), undefined);
  assert.equal(parsePreviewGiftQuantity("1,25", "ru-RU"), 1.25);
  assert.equal(parsePreviewGiftQuantity("۱٫۲۵", "fa-IR"), 1.25);
  assert.equal(parsePreviewGiftQuantity("۱٬۲۳۴", "fa-IR"), null);
  for (const raw of ["1..5", "1.2,3", "-1", "2e3", "1 000", ""]) {
    assert.equal(parsePreviewGiftQuantity(raw, "en-US"), null);
  }
});

test("F09: tier parsing preserves empty, editable decimal, precision and safe integer semantics", () => {
  assert.equal(parsePreviewTierInteger(""), null);
  assert.equal(parsePreviewTierInteger("12.0"), undefined);
  assert.equal(parsePreviewTierInteger("9007199254740992"), undefined);
  assert.equal(parsePreviewTierPercentageBps("", "ru-RU"), null);
  assert.equal(parsePreviewTierPercentageBps("23,", "ru-RU"), 2300);
  assert.equal(parsePreviewTierPercentageBps("23.123", "en-US"), undefined);
  assert.equal(parsePreviewTierPercentageBps("9007199254740992", "en-US"), undefined);
});
