import assert from "node:assert/strict";
import test from "node:test";
import { formatPromotionMinor } from "./storefront-money.ts";

test("owner-issued minor units keep exact precision and locale-specific separators", () => {
  assert.equal(formatPromotionMinor("9007199254740993", "IRR", 0, "en"), "9,007,199,254,740,993 IRR");
  assert.equal(formatPromotionMinor("9007199254740993", "USD", 2, "en"), "90,071,992,547,409.93 USD");
  assert.equal(formatPromotionMinor("9007199254740993", "IRR", 0, "fa"), "۹٬۰۰۷٬۱۹۹٬۲۵۴٬۷۴۰٬۹۹۳ ریال");
  assert.equal(formatPromotionMinor("7", "USD", 2, "fa"), "۰٫۰۷ USD");
  assert.equal(formatPromotionMinor("bad", "IRR", 0, "en"), "—");
});
