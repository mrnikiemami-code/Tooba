import assert from "node:assert/strict";
import test from "node:test";
import {
  formatMoneyInput,
  moneyCaretDigitCount,
  moneyCaretForDigitCount,
  parseMoneyInput,
} from "./money-input.ts";

test("UAT-03 U03: registry grouping and native digits for FA/EN/RU", () => {
  assert.equal(formatMoneyInput("1200000", "fa-IR"), "۱٬۲۰۰٬۰۰۰");
  assert.equal(formatMoneyInput("1200000", "en-US"), "1,200,000");
  const ru = formatMoneyInput("1200000", "ru-RU");
  assert.ok(/1[\s  ]200[\s  ]000/.test(ru), "ru groups thousands: " + JSON.stringify(ru));
  assert.equal(formatMoneyInput("", "fa-IR"), "");
  assert.equal(formatMoneyInput("0", "en-US"), "0");
  assert.equal(formatMoneyInput("1200.50", "en-US"), "1,200.50");
  assert.equal(formatMoneyInput("1200.5", "fa-IR"), "۱٬۲۰۰٫۵");
});

test("UAT-03 U03: paste normalization across scripts and separators into canonical tokens", () => {
  assert.deepEqual(parseMoneyInput("۱٬۲۰۰٬۰۰۰", "fa-IR", 0), { valid: true, canonical: "1200000" });
  assert.deepEqual(parseMoneyInput("1,200,000", "en-US", 0), { valid: true, canonical: "1200000" });
  assert.deepEqual(parseMoneyInput("١٬٢٠٠٬٠٠٠", "fa-IR", 0), { valid: true, canonical: "1200000" });
  assert.deepEqual(parseMoneyInput("  1200000  ", "en-US", 0), { valid: true, canonical: "1200000" });
  assert.deepEqual(parseMoneyInput("1 200 000", "ru-RU", 0), { valid: true, canonical: "1200000" });
  assert.deepEqual(parseMoneyInput("", "en-US", 0), { valid: true, canonical: "" });
  assert.deepEqual(parseMoneyInput("   ", "en-US", 0), { valid: true, canonical: "" });
  assert.deepEqual(parseMoneyInput("0", "fa-IR", 0), { valid: true, canonical: "0" });
  assert.deepEqual(parseMoneyInput("1,200.50", "en-US", 2), { valid: true, canonical: "1200.5" });
  assert.deepEqual(parseMoneyInput("۱۲۰۰٫۵۰", "fa-IR", 2), { valid: true, canonical: "1200.5" });
  assert.deepEqual(parseMoneyInput("1200,50", "ru-RU", 2), { valid: true, canonical: "1200.5" });
  assert.deepEqual(parseMoneyInput(".5", "en-US", 2), { valid: true, canonical: "0.5" });
});

test("UAT-03 U03: invalid and over-precision input is refused without healing or rounding", () => {
  for (const text of ["12,34", "12.3.4", "abc", "1e3", "-100", "1 2", "12,3456", "."]) {
    assert.equal(parseMoneyInput(text, "en-US", 2).valid, false, text);
  }
  assert.equal(parseMoneyInput("1200.5", "en-US", 0).valid, false, "IRR refuses fractional rials");
  assert.equal(parseMoneyInput("1200.123", "en-US", 2).valid, false, "finer than currency precision");
  assert.equal(parseMoneyInput("1200.500", "en-US", 2).valid, true, "trailing zeros beyond precision are harmless");
  assert.equal(parseMoneyInput("999999999999999999999999", "en-US", 0).valid, false, "overflow guard");
  const zeroPrecision = parseMoneyInput("0.0", "en-US", 0);
  assert.equal(zeroPrecision.valid, true);
  assert.equal(zeroPrecision.canonical, "0");
});

test("UAT-03 U03: caret anchor counts digits, not group separators", () => {
  assert.equal(moneyCaretDigitCount("۱٬۲۰۰٬۰۰۰", 5), 4);
  assert.equal(moneyCaretDigitCount("1,200,000", 5), 4);
  assert.equal(moneyCaretForDigitCount("1,200,000", 3), 4);
  assert.equal(moneyCaretForDigitCount("۱٬۲۰۰٬۰۰۰", 3), 4);
  // Typing inside a grouped display keeps the caret after the same number of digits after re-grouping.
  const typed = "1,200000";
  const digits = moneyCaretDigitCount(typed, 5);
  assert.equal(digits, 4);
  const parsed = parseMoneyInput(typed, "en-US", 0, { trustedGrouping: true });
  assert.equal(parseMoneyInput(typed, "en-US", 0).valid, false);
  assert.equal(parsed.valid, true);
  assert.equal(parsed.canonical, "1200000");
  assert.equal(moneyCaretForDigitCount(formatMoneyInput(parsed.canonical, "en-US"), digits), 5);
});


test("registry culture with non-Latin digits and secondary grouping round-trips without changing precision", () => {
  const culture = "hi-IN-u-nu-deva";
  const displayed = formatMoneyInput("1234567.50", culture);
  assert.equal(displayed, "१२,३४,५६७.५०");
  assert.deepEqual(parseMoneyInput(displayed, culture, 2), { valid: true, canonical: "1234567.5" });
  assert.equal(parseMoneyInput("१,२३४,५६७", culture, 2).valid, false);
  assert.equal(parseMoneyInput(displayed, culture, 0).valid, false);
  const astral = formatMoneyInput("1234", "en-US-u-nu-mathbold");
  assert.equal(moneyCaretForDigitCount(astral, 1), 2);
  assert.equal(moneyCaretDigitCount(astral, 2), 1);
  assert.deepEqual(parseMoneyInput(astral, "en-US-u-nu-mathbold", 0), { valid: true, canonical: "1234" });
});
