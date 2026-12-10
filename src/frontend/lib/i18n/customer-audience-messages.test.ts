import assert from "node:assert/strict";
import test from "node:test";
import { customerAudienceMessagesFor } from "./customer-audience-messages.ts";

test("active registry culture selects complete Russian resources, independent of legacy locale", () => {
  const fa = customerAudienceMessagesFor("fa-IR"), en = customerAudienceMessagesFor("en-US"), ru = customerAudienceMessagesFor("ru-RU");
  assert.deepEqual(Object.keys(ru).sort(), Object.keys(fa).sort());
  assert.deepEqual(Object.keys(ru).sort(), Object.keys(en).sort());
  assert.match(ru.pageTitle, /[А-Яа-я]/);
  assert.notEqual(ru.assignmentDialogTitle, en.assignmentDialogTitle);
  assert.equal(customerAudienceMessagesFor("de-DE"), en);
});
