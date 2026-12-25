import assert from "node:assert/strict";
import { test } from "node:test";
import { readGiftCommitments } from "./campaign-gift-commitment-api.ts";
const id = (n: number) => "10000000-0000-0000-0000-" + String(n).padStart(12, "0");
const committed = {
  commitmentId: id(1), revisionId: id(2), benefitId: id(3), giftItemId: id(4), tierGiftId: null,
  rowKind: "offer", referenceOfferId: id(5), bundleId: null, bundleRevision: null, quantity: 1,
  supplierPartyId: id(6), authority: "marketplace", planId: id(7), market: "IR", currency: "IRR", currencyDecimalPlaces: 0,
  salesChannel: 1, priceId: id(8), unitPriceMinor: "9007199254740993", totalMinor: "9007199254740993",
  customerChargeMinor: "0", committedAt: "2026-12-25T00:00:00Z",
  shares: [{ allocationId: id(9), partyType: "platform", partyId: null, shareBps: 10000, shareAmountMinor: "9007199254740993" }],
};
test("F04-06 immutable commitment preserves exact 64-bit minor values and reconciliation", () => {
  assert.equal(readGiftCommitments([committed], id(2))[0]?.totalMinor, "9007199254740993");
  assert.equal(readGiftCommitments([{ ...committed, currency: "KWD", currencyDecimalPlaces: 3 }], id(2))[0]?.currencyDecimalPlaces, 3);
  assert.throws(() => readGiftCommitments([{ ...committed, currencyDecimalPlaces: undefined }], id(2)));
  assert.throws(() => readGiftCommitments([{ ...committed, currencyDecimalPlaces: 5 }], id(2)));
  assert.throws(() => readGiftCommitments([committed], id(99)));
  assert.throws(() => readGiftCommitments([{ ...committed, customerChargeMinor: "1" }], id(2)));
  assert.throws(() => readGiftCommitments([{ ...committed, shares: [{ ...committed.shares[0], shareAmountMinor: "9007199254740992" }] }], id(2)));
});
