import assert from "node:assert/strict";
import test from "node:test";
import { readFileSync } from "node:fs";
import { mapSupportedLocale } from "../../../lib/i18n/supported-locales.ts";
import { activePaymentMethodLanguages } from "./payment-method-languages.ts";

test("language tabs use active registry identities, ordering and per-language direction", () => {
  const rows = [
    { languageId: "00000000-0000-4000-8000-000000000001", code: "en-US", urlPrefix: "en", direction: "ltr", culture: "en-US", active: true, sortOrder: 30 },
    { languageId: "00000000-0000-4000-8000-000000000002", code: "ar-SA", urlPrefix: "ar", direction: "rtl", culture: "ar-SA", active: true, sortOrder: 20 },
    { languageId: "00000000-0000-4000-8000-000000000003", code: "fa-IR", urlPrefix: "fa", direction: "rtl", culture: "fa-IR", active: true, sortOrder: 10 },
    { languageId: "00000000-0000-4000-8000-000000000004", code: "de-DE", urlPrefix: "de", direction: "ltr", active: false, sortOrder: 0 },
    { code: "tr-TR", urlPrefix: "tr", direction: "ltr", active: true, sortOrder: 0 },
  ].map(row => {
    const mapped = mapSupportedLocale(row);
    assert.ok(mapped);
    return mapped;
  });
  assert.deepEqual(activePaymentMethodLanguages(rows).map(row => [row.code, row.languageId, row.direction, row.culture]), [
    ["fa-IR", rows[2].languageId, "rtl", "fa-IR"],
    ["ar-SA", rows[1].languageId, "rtl", "ar-SA"],
    ["en-US", rows[0].languageId, "ltr", "en-US"],
  ]);
  assert.equal(rows[0].code, "en-US");
  assert.deepEqual(activePaymentMethodLanguages([]), []);
});

test("settings use shared Tabs and parent draft keyed by real language ID", () => {
  const source = readFileSync(new URL("../components/payment-methods-settings.tsx", import.meta.url), "utf8");
  assert.match(source, /loadAdminLanguages\(\)/);
  assert.match(source, /<Tabs/);
  assert.match(source, /id: language\.languageId/);
  assert.match(source, /dir=\{language\.direction\}/);
  assert.match(source, /lang=\{language\.culture\}/);
  assert.match(source, /draft\.translations\[language\.languageId\]/);
  assert.match(source, /\.\.\.current\.translations, \[language\.languageId\]/);
  assert.match(source, /Object\.entries\(draft\.translations\)/);
});
