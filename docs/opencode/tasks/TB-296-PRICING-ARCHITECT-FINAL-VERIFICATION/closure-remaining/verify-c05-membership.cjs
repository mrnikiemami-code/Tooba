// TB-296 R2 — C05 positive two-line/two-method persisted membership. Test-only, owned fixtures.
process.env.P1C_PSQL = process.env.P1C_PSQL || "D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TB-296-P1-C-INTEGRATION/p1c-psql.exe";
const L = require("D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TB-296-P1-C-INTEGRATION/finalacceptance-d2-lib.cjs");
const { call, psql, quote, adminContext } = L;
const crypto = require("node:crypto");
const fs = require("node:fs");
const path = require("node:path");
const STANDARD = "01a16f43-6b4a-7000-8670-4c16e14c6345";
const ledger = [];
const rec = (id, result, facts) => { ledger.push({ testId: id, result, facts }); console.log(id, result, JSON.stringify(facts)); };
async function auto(admin, id) {
  const d = (await call(`/v1/admin/offers/${id}`, "GET", undefined, admin.headers)).body;
  const r = await call(`/v1/admin/offers/${id}/fulfillment`, "PUT", { responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Automatic", expectedVersion: d.revisions.offer }, admin.headers);
  if (r.status !== 200) throw new Error("auto " + id + " " + r.status);
}
async function cart(customer, offerId, extra) {
  const c = await call("/v1/storefront/cart", "POST", null, { ...customer.auth });
  const id = L.uuid(c.body.cartId);
  const m = await call("/v1/storefront/cart/merge", "POST", { cartId: id }, { ...customer.auth, "X-Tooba-Guest-Secret": c.body.guestSecret });
  const cid = L.uuid(m.body.cartId ?? id); let version = m.body.version ?? c.body.version;
  const a1 = await call(`/v1/storefront/cart/${cid}/lines`, "POST", { offerId, quantity: 1 }, { ...customer.auth, "X-Tooba-Cart-Version": String(version) });
  version = a1.body.version;
  const a2 = await call(`/v1/storefront/cart/${cid}/lines`, "POST", { offerId: extra, quantity: 1 }, { ...customer.auth, "X-Tooba-Cart-Version": String(version) });
  return { cartId: cid, originalCartId: id, cartVersion: a2.body.version };
}
(async () => {
  const admin = await adminContext();
  const first = L.pickCleanOffers(1)[0];
  const seller = psql(`select seller_party_id from offer.offers where offer_id=${quote(first)}`);
  const second = psql(`select o.offer_id from offer.offers o join pricing.prices p on p.offer_id=o.offer_id and p.status='Active' join inventory.stock_positions s on s.offer_id=o.offer_id where o.seller_party_id=${quote(seller)} and o.offer_id<>${quote(first)} and o.status='Active' and o.channel='Marketplace' and o.fulfillment_responsibility is null and s.on_hand>1 and not exists(select 1 from "order".order_lines l where l.offer_id=o.offer_id) order by o.offer_id limit 1`).trim();
  if (!/^[0-9a-f-]{36}$/i.test(second)) { rec("C05-membership", "NOT_RUN", { reason: "no second clean same-seller offer" }); return; }
  const initA = JSON.parse(psql(`select json_build_object('updatedAt',updated_at) from offer.offers where offer_id=${quote(first)}`));
  const initB = JSON.parse(psql(`select json_build_object('updatedAt',updated_at) from offer.offers where offer_id=${quote(second)}`));
  const started = new Date().toISOString();
  const customer = await L.registerCustomer("tb296-r2-c05-" + crypto.randomUUID().slice(0, 8));
  const owned = { checkoutIds: [crypto.randomUUID()], cartIds: [], userId: customer.userId };
  try {
    await auto(admin, first); await auto(admin, second);
    const c = await cart(customer, first, second); owned.cartIds.push(c.cartId, c.originalCartId);
    const lines = JSON.parse(psql(`select json_agg(json_build_object('id',line_id,'offer',offer_id)) from cart.cart_lines where cart_id=${quote(c.cartId)}`));
    const lineA = lines.find(l => l.offer === first).id, lineB = lines.find(l => l.offer === second).id;
    const pPost = await call("/v1/storefront/shipping/projection", "POST", { cartId: c.cartId, provinceName: "تهران", cityName: "تهران", language: "fa", methodCode: "post" }, { ...customer.auth });
    const pTipax = await call("/v1/storefront/shipping/projection", "POST", { cartId: c.cartId, provinceName: "تهران", cityName: "تهران", language: "fa", methodCode: "tipax:express" }, { ...customer.auth });
    const body = {
      cartId: c.cartId, expectedCartVersion: c.cartVersion, recipientName: "TB296 R2", contactMobile: "09120000000",
      provinceName: "تهران", cityName: "تهران", postalAddress: "TB296 R2 address", postalCode: "1234567890", savedAddressId: null,
      firstName: "TB296", lastName: "R2", shippingMethodCode: "post",
      shippingGroups: [
        { shippingMethodCode: "post", cartLineIds: [lineA], selectedDeliveryDate: pPost.body?.deliveryDates?.[0]?.value ?? pPost.body?.minimumDeliveryDate, selectedDeliveryTimeWindow: pPost.body?.deliveryTimeWindows?.[0]?.value ?? "9-12" },
        { shippingMethodCode: "tipax:express", cartLineIds: [lineB], selectedDeliveryDate: pTipax.body?.deliveryDates?.[0]?.value ?? pTipax.body?.minimumDeliveryDate, selectedDeliveryTimeWindow: pTipax.body?.deliveryTimeWindows?.[0]?.value ?? "9-12" },
      ], customerNote: null,
    };
    const sel = await call("/v1/storefront/shipping/selection", "PUT", body, { ...customer.auth });
    const draft = JSON.parse(psql(`select json_build_object('groups',(select json_agg(json_build_object('id',shipping_group_id,'code',method_code) order by method_code) from "order".cart_shipping_groups where cart_id=${quote(c.cartId)}),'lines',(select json_agg(json_build_object('group',shipping_group_id,'line',cart_line_id) order by cart_line_id) from "order".cart_shipping_group_lines where shipping_group_id in (select shipping_group_id from "order".cart_shipping_groups where cart_id=${quote(c.cartId)})))`));
    const commit = await call("/v1/storefront/shipping/commit", "POST", { cartId: c.cartId, expectedCartVersion: c.cartVersion, idempotencyKey: "TB296-r2-" + crypto.randomUUID() }, { ...customer.auth });
    if (commit.status === 200 && commit.body?.checkoutId) owned.checkoutIds.push(L.uuid(commit.body.checkoutId));
    const order = commit.status === 200 ? JSON.parse(psql(`select json_build_object('groups',(select json_agg(json_build_object('id',shipping_group_id,'code',method_code) order by method_code) from "order".order_shipping_groups where checkout_id=${quote(commit.body.checkoutId)}),'lines',(select json_agg(json_build_object('group',shipping_group_id,'line',order_line_id) order by order_line_id) from "order".order_shipping_group_lines where shipping_group_id in (select shipping_group_id from "order".order_shipping_groups where checkout_id=${quote(commit.body.checkoutId)})))`)) : null;
    const groupOf = (lines, line) => lines.find(l => l.line === line)?.group;
    const distinct = order && new Set(order.groups.map(g => g.code)).size === 2 && new Set(order.lines.map(l => l.group)).size === 2;
    rec("C05-membership", sel.status === 200 && draft.groups.length === 2 && draft.lines.length === 2 && commit.status === 200 && order.groups.length === 2 && distinct
      && groupOf(draft.lines, lineA) === draft.groups.find(g => g.code === "post").id && groupOf(draft.lines, lineB) === draft.groups.find(g => g.code === "tipax:express").id ? "PASS" : "FAIL",
      { offerA: first, offerB: second, lineA, lineB, selectionStatus: sel.status, draft, commitStatus: commit.status, order });
  } finally {
    for (const [id, init] of [[first, initA], [second, initB]]) {
      const cur = (await call(`/v1/admin/offers/${id}`, "GET", undefined, admin.headers)).body;
      if (cur?.revisions?.offer) await call(`/v1/admin/offers/${id}/fulfillment`, "PUT", { responsibility: null, shippingTypeId: null, shippingMode: "Automatic", expectedVersion: cur.revisions.offer }, admin.headers);
      psql(`delete from offer.offer_shipping_methods where offer_id=${quote(id)}; delete from offer.offer_history where offer_id=${quote(id)} and occurred_at >= ${quote(started)}; update offer.offers set shipping_selection_mode=null, updated_at=${quote(init.updatedAt)} where offer_id=${quote(id)};`);
    }
    const cleaned = L.cleanupOwned(owned);
    const residual = psql(`select (select count(*) from offer.offer_shipping_methods where offer_id in (${quote(first)},${quote(second)}))||'|'||(select count(*) from offer.offer_history where offer_id in (${quote(first)},${quote(second)}) and occurred_at >= ${quote(started)})`);
    rec("C05-membership-cleanup", cleaned.cartsLeft === 0 && cleaned.checkoutsLeft === 0 && residual === "0|0" ? "PASS" : "FAIL", { ...cleaned, residual });
    fs.writeFileSync(path.join(__dirname, "c05-membership-ledger.json"), JSON.stringify({ ledger }, null, 2));
  }
})().catch(e => { console.error("FATAL", e); process.exitCode = 1; });
