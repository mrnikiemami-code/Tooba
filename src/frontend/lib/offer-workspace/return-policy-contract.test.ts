import assert from "node:assert/strict";
import test from "node:test";
import { allowsOfferReturnChoice, parseOfferReturnPolicy } from "./return-policy-contract.ts";

test("policy reads actual limits, not UI defaults", () => {
  const policy = parseOfferReturnPolicy({defaultReturnWindowDays: 14, minReturnWindowDays: 2, maxReturnWindowDays: 45, sellerCanOverrideReturnPolicy: true, allowNonReturnableOffers: false});
  assert.equal(policy?.defaultReturnWindowDays, 14);
  assert.equal(allowsOfferReturnChoice(policy, "Custom", 45), true);
  assert.equal(allowsOfferReturnChoice(policy, "Custom", 46), false);
  assert.equal(allowsOfferReturnChoice(policy, "NonReturnable", null), false);
  assert.equal(allowsOfferReturnChoice(policy, "Unknown", null), false);
});
test("missing or malformed authority never permits custom or nonreturnable choices", () => {
  assert.equal(parseOfferReturnPolicy({defaultReturnWindowDays: 7}), null);
  assert.equal(allowsOfferReturnChoice(null, "Custom", 7), false);
  assert.equal(allowsOfferReturnChoice(null, "NonReturnable", null), false);
});
