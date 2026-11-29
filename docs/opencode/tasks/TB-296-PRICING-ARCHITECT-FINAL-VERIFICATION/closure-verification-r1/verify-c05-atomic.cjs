// TB-296 R1 — C05 atomic replacement/stale/concurrent checks on the existing DEV. Test-only, owned fixtures.
process.env.P1C_PSQL = process.env.P1C_PSQL ||
  "D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TB-296-P1-C-INTEGRATION/p1c-psql.exe";
const crypto = require("node:crypto");
const fs = require("node:fs");
const path = require("node:path");
const L = require("D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TB-296-P1-C-INTEGRATION/finalacceptance-d2-lib.cjs");
const { call, psql, quote, adminContext } = L;
const STANDARD = "01a16f43-6b4a-7000-8670-4c16e14c6345";
const TIPAX = "01a1cd43-b98d-7000-b2a9-a35ab39d8058";
const ledger = [];
const rec = (id, result, facts) => { ledger.push({ testId: id, result, facts }); console.log(id, result, JSON.stringify(facts)); };

async function setSpecific(admin, offerId) {
  const d = (await call(`/v1/admin/offers/${offerId}`, "GET", undefined, admin.headers)).body;
  const r = await call(`/v1/admin/offers/${offerId}/fulfillment`, "PUT", {
    responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: [TIPAX],
    expectedVersion: d.revisions.offer,
  }, admin.headers);
  if (r.status !== 200) throw new Error("setSpecific " + r.status + " " + JSON.stringify(r.body));
}
async function createCart(customer, offerId) {
  const cart = await call("/v1/storefront/cart", "POST", null, { ...customer.auth });
  const cartId = L.uuid(cart.body.cartId);
  const merge = await call("/v1/storefront/cart/merge", "POST", { cartId }, { ...customer.auth, "X-Tooba-Guest-Secret": cart.body.guestSecret });
  const mergedId = L.uuid(merge.body.cartId ?? cartId);
  const version = merge.body.version ?? cart.body.version;
  const add = await call(`/v1/storefront/cart/${mergedId}/lines`, "POST", { offerId, quantity: 1 }, { ...customer.auth, "X-Tooba-Cart-Version": String(version) });
  if (add.status !== 200) throw new Error("add line " + add.status + " " + JSON.stringify(add.body));
  return { cartId: mergedId, originalCartId: cartId, cartVersion: add.body.version };
}
function snapshot(cartId) {
  const root = JSON.parse(psql(`select json_build_object('revision',selection_revision,'amount',shipping_amount,'method',shipping_method_code,'cartVersion',cart_version) from "order".cart_shipping_drafts where cart_id=${quote(cartId)}`));
  const groups = JSON.parse(psql(`select coalesce(json_agg(json_build_object('id',shipping_group_id,'code',method_code) order by shipping_group_id),'[]'::json) from "order".cart_shipping_groups where cart_id=${quote(cartId)}`));
  const lines = JSON.parse(psql(`select coalesce(json_agg(json_build_object('group',shipping_group_id,'line',cart_line_id) order by cart_line_id),'[]'::json) from "order".cart_shipping_group_lines where shipping_group_id in (select shipping_group_id from "order".cart_shipping_groups where cart_id=${quote(cartId)})`));
  return { root, groups, lines };
}
function selectionBody(cartId, cartVersion, methodCode, date, window, firstName = "TB296", lastName = "R1") {
  return {
    cartId, expectedCartVersion: cartVersion, recipientName: "TB296 R1", contactMobile: "09120000000",
    provinceName: "تهران", cityName: "تهران", postalAddress: "TB296 R1 address", postalCode: "1234567890",
    savedAddressId: null, firstName, lastName, shippingMethodCode: methodCode,
    selectedDeliveryDate: date, selectedDeliveryTimeWindow: window, customerNote: null,
  };
}
(async () => {
  const admin = await adminContext();
  const offerId = L.pickCleanOffers(1)[0];
  const initial = JSON.parse(psql(`select json_build_object('updatedAt',updated_at) from offer.offers where offer_id=${quote(offerId)}`));
  const startedAt = new Date().toISOString();
  const customer = await L.registerCustomer("tb296-r1");
  const owned = { checkoutIds: [crypto.randomUUID()], cartIds: [], userId: customer.userId };
  try {
    await setSpecific(admin, offerId);
    const cart = await createCart(customer, offerId);
    owned.cartIds.push(cart.cartId, cart.originalCartId);
    const proj = await call("/v1/storefront/shipping/projection", "POST",
      { cartId: cart.cartId, provinceName: "تهران", cityName: "تهران", language: "fa", methodCode: "tipax:express" }, { ...customer.auth });
    const date = proj.body?.deliveryDates?.[0]?.value ?? proj.body?.minimumDeliveryDate;
    const win = proj.body?.deliveryTimeWindows?.[0]?.value ?? "9-12";

    const valid = await call("/v1/storefront/shipping/selection", "PUT",
      selectionBody(cart.cartId, cart.cartVersion, "tipax:express", date, win), { ...customer.auth });
    const before = snapshot(cart.cartId);
    const rejected = await call("/v1/storefront/shipping/selection", "PUT",
      selectionBody(cart.cartId, cart.cartVersion, "post:standard", date, win), { ...customer.auth });
    const afterReject = snapshot(cart.cartId);
    rec("C05-reject-atomic", valid.status === 200 && rejected.status === 400
      && JSON.stringify(before) === JSON.stringify(afterReject) ? "PASS" : "FAIL",
      { validStatus: valid.status, rejectedStatus: rejected.status, rejectedError: rejected.body?.errorCode, before, afterReject });

    const [c1, c2] = await Promise.all([
      call("/v1/storefront/shipping/selection", "PUT", selectionBody(cart.cartId, cart.cartVersion, "tipax:express", date, win), { ...customer.auth }),
      call("/v1/storefront/shipping/selection", "PUT", selectionBody(cart.cartId, cart.cartVersion, "tipax:express", date, win), { ...customer.auth }),
    ]);
    const afterConcurrent = snapshot(cart.cartId);
    rec("C05-stale-concurrent", [c1.status, c2.status].filter((s) => s === 200).length === 1
      && [c1, c2].some((r) => r.status === 409 || (r.status === 400 && String(r.body?.errorCode || "").includes("stale")))
      && afterConcurrent.groups.length === 1 ? "PASS" : "FAIL",
      { statuses: [c1.status, c2.status], errors: [c1.body?.errorCode, c2.body?.errorCode], groups: afterConcurrent.groups });
  } finally {
    const cur = (await call(`/v1/admin/offers/${offerId}`, "GET", undefined, admin.headers)).body;
    if (cur?.revisions?.offer) await call(`/v1/admin/offers/${offerId}/fulfillment`, "PUT", { responsibility: null, shippingTypeId: null, shippingMode: "Automatic", expectedVersion: cur.revisions.offer }, admin.headers);
    psql(`delete from offer.offer_shipping_methods where offer_id=${quote(offerId)}; delete from offer.offer_history where offer_id=${quote(offerId)} and occurred_at >= ${quote(startedAt)}; update offer.offers set shipping_selection_mode=null, updated_at=${quote(initial.updatedAt)} where offer_id=${quote(offerId)};`);
    const cleaned = L.cleanupOwned(owned);
    const residual = psql(`select (select coalesce(shipping_selection_mode,'NULL') from offer.offers where offer_id=${quote(offerId)})||'|'||(select count(*) from offer.offer_shipping_methods where offer_id=${quote(offerId)})||'|'||(select count(*) from offer.offer_history where offer_id=${quote(offerId)} and occurred_at >= ${quote(startedAt)})`);
    rec("C05-cleanup", cleaned.cartsLeft === 0 && cleaned.checkoutsLeft === 0 && (residual === "NULL|0|0" || residual.startsWith("NULL|0|0|")) ? "PASS" : "FAIL", { ...cleaned, residual });
    fs.writeFileSync(path.join(__dirname, "c05-atomic-ledger.json"), JSON.stringify({ offerId, ledger }, null, 2));
    console.log("LEDGER", path.join(__dirname, "c05-atomic-ledger.json"));
  }
})().catch((e) => { console.error("FATAL", e); process.exitCode = 1; });
