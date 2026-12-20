import test from "node:test";
import assert from "node:assert/strict";
import { formatSellerParticipationDate, sellerParticipationMessagesFor, sellerParticipationRoleLabel, sellerParticipationStatusLabel } from "./seller-participation-messages.ts";
test("registry resource languages keep identical keys and localized status/role", () => {
  const fa = sellerParticipationMessagesFor("fa-IR");
  for (const culture of ["en-US", "ru-RU"]) assert.deepEqual(Object.keys(sellerParticipationMessagesFor(culture)).sort(), Object.keys(fa).sort());
  assert.equal(sellerParticipationStatusLabel("pending", "ru-RU"), "Ожидает вашего ответа");
  assert.equal(sellerParticipationRoleLabel("gift-supplier", "en-US"), "Gift supplier");
  assert.equal(sellerParticipationStatusLabel("technical-unknown", "fa-IR"), "—");
});
test("the response deadline has a time of day, not just a calendar date", () => {
  for (const locale of [{ culture: "fa-IR", calendar: "jalali" as const }, { culture: "en-US", calendar: "gregorian" as const }, { culture: "ru-RU", calendar: "gregorian" as const }]) {
    const date = "2026-12-20T17:30:00Z";
    const dateOnly = formatSellerParticipationDate(date, locale);
    const deadline = formatSellerParticipationDate(date, locale, true);
    assert.ok(deadline.length > dateOnly.length);
    assert.notEqual(deadline, formatSellerParticipationDate("2026-12-20T18:30:00Z", locale, true));
    assert.equal(formatSellerParticipationDate(null, locale), "—");
  }
});
