import assert from "node:assert/strict";
import test from "node:test";
import { readFileSync } from "node:fs";
import { resolveSettingsVisibility } from "./settings-visibility.ts";

test("ordinary operator settings retain the existing profile path", async () => {
  assert.equal(await resolveSettingsVisibility(true, async () => { throw new Error("unnecessary payment request"); }), "all");
});

test("independent successful Payment read permits the Payment tab only", async () => {
  assert.equal(await resolveSettingsVisibility(false, async () => ({ ok: true })), "paymentOnly");
});

test("denial, outage or failed Payment read never unlocks the settings fallback", async () => {
  assert.equal(await resolveSettingsVisibility(false, async () => ({ ok: false })), "none");
  assert.equal(await resolveSettingsVisibility(false, async () => { throw new Error("offline"); }), "none");
});

test("settings route restricts fallback to Payment and delegates its actions to the existing feature", () => {
  const page = readFileSync(new URL("./page.tsx", import.meta.url), "utf8");
  assert.match(page, /resolveSettingsVisibility\(profileResult.state === "ok" && !!profileResult.data, loadPaymentMethods\)/);
  assert.match(page, /if \(denied && !paymentOnly\)/);
  assert.match(page, /if \(!profile && !paymentOnly\)/);
  assert.match(page, /paymentOnly \? "paymentMethods" : activeTab/);
  assert.match(page, /filter\(\(tab\) => !paymentOnly \|\| tab.id === "paymentMethods"\)/);
  assert.match(page, /visibleTab === "paymentMethods" \? <AdminPaymentMethodsSettings \/>/);
});
