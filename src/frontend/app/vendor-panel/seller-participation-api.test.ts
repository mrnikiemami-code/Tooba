import assert from "node:assert/strict";
import test from "node:test";
import {
  formatParticipationRole,
  formatParticipationStatus,
  mapSellerParticipationInbox,
  mapSellerParticipationLetter,
} from "./seller-participation-api.ts";

test("participation inbox maps rows, preserves total and paging", () => {
  const page = mapSellerParticipationInbox({
    rows: [
      {
        requestId: "r1",
        campaignId: "c1",
        campaignName: "کمپین نوروز",
        effectiveFrom: "2027-03-01T00:00:00Z",
        effectiveTo: "2027-03-10T00:00:00Z",
        responseDeadline: "2027-02-20T00:00:00Z",
        status: "pending",
        roles: ["selling"],
        createdAt: "2027-02-01T00:00:00Z",
        respondedAt: null,
      },
    ],
    totalCount: 42,
    page: 2,
    pageSize: 20,
  });
  assert.ok(page);
  assert.equal(page?.totalCount, 42);
  assert.equal(page?.page, 2);
  assert.equal(page?.rows.length, 1);
  assert.equal(page?.rows[0].requestId, "r1");
  assert.deepEqual(page?.rows[0].roles, ["selling"]);
  assert.equal(page?.rows[0].respondedAt, null);
});

test("participation inbox drops rows without a request id", () => {
  const page = mapSellerParticipationInbox({ rows: [{ campaignName: "x" }, { requestId: "ok" }], totalCount: 2 });
  assert.equal(page?.rows.length, 1);
  assert.equal(page?.rows[0].requestId, "ok");
});

test("participation letter derives canRespond strictly from server flag", () => {
  const open = mapSellerParticipationLetter({ requestId: "r1", status: "pending", canRespond: true });
  assert.equal(open?.canRespond, true);
  assert.equal(open?.canAccept, false);
  assert.equal(mapSellerParticipationLetter({ requestId: "r1", canRespond: true, canAccept: true })?.canAccept, true);
  assert.equal(mapSellerParticipationLetter({ requestId: "r1", canRespond: false, canAccept: true })?.canAccept, false);
  const closed = mapSellerParticipationLetter({ requestId: "r1", status: "pending", canRespond: false });
  assert.equal(closed?.canRespond, false);
  const missing = mapSellerParticipationLetter({ requestId: "r1" });
  assert.equal(missing?.canRespond, false);
});

test("participation labels localize status and role", () => {
  assert.equal(formatParticipationStatus("pending"), "در انتظار پاسخ شما");
  assert.equal(formatParticipationStatus("accepted"), "پذیرفته‌شده");
  assert.equal(formatParticipationStatus("accepted", "en-US"), "Accepted");
  assert.equal(formatParticipationStatus("accepted", "ru-RU"), "Принято");
  assert.equal(formatParticipationRole("selling"), "فروشندهٔ کالا");
  assert.equal(formatParticipationRole("gift-supplier"), "تأمین‌کنندهٔ هدیه");
});
