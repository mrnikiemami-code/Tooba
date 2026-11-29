// TB-296 final verification — real authenticated storefront cart/shipping/checkout checks.
// Reuses TB-296-P1-C-INTEGRATION/finalacceptance-d2-lib.cjs for auth/cart/checkout/cleanup.
// Test-only; owned fixtures only; no product change.
process.env.P1C_PSQL = process.env.P1C_PSQL ||
  "D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TB-296-P1-C-INTEGRATION/p1c-psql.exe";
const path = require("node:path");
const crypto = require("node:crypto");
const L = require("D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TB-296-P1-C-INTEGRATION/finalacceptance-d2-lib.cjs");

const { call, check, psql, quote, adminContext } = L;
const STANDARD = "01a16f43-6b4a-7000-8670-4c16e14c6345";
const HEAVY = "01a1785e-01f3-7000-b50d-d6372e756f89";
const POST = "01a16eeb-70b3-7000-87c2-564c82835496";      // service-level post, type standard
const TIPAX = "01a1cd43-b98d-7000-b2a9-a35ab39bd8058";    // wrong on purpose (guard below)
const TIPAX_EXPRESS = "01a1cd43-b98d-7000-b2a9-a35ab39d8058";
const SELLER = process.env.TB296_SELLER || "01a03826-97c0-7000-887d-ccb50e8caafe";
const ledger = [];
const rec = (id, result, facts) => { ledger.push({ testId: id, result, facts }); console.log(id, result, JSON.stringify(facts)); };

async function freeVariant(seller) {
  const v = psql(`select v.variant_id from catalog.variants v join catalog.products p on p.product_id=v.product_id where v.status='Published' and p.quantity_decimal_places=0 and not exists (select 1 from offer.offers o where o.seller_party_id=${quote(seller)} and o.catalog_variant_id=v.variant_id) and not exists (select 1 from offer.offers o2 where o2.catalog_variant_id=v.variant_id and o2.status<>'Archived' and o2.fulfillment_responsibility is not null) order by v.variant_id limit 1`).trim();
  check(/^[0-9a-f-]{36}$/i.test(v), "no free variant");
  return v;
}

async function createBuyableOffer(admin, seller, skuPrefix) {
  const variant = await freeVariant(seller);
  const requestId = "TB296V-" + crypto.randomUUID();
  const created = await call("/v1/admin/offers", "POST", {
    sellerPartyId: seller, catalogVariantId: variant, channel: "Marketplace",
    sellerSku: skuPrefix + "-" + crypto.randomUUID().slice(0, 8), status: "Draft", requestId,
  }, admin.headers);
  check(created.status === 201, "create offer " + created.status + " " + JSON.stringify(created.body));
  const offerId = L.uuid(created.body.offerId);
  let detail = (await call(`/v1/admin/offers/${offerId}`, "GET", undefined, admin.headers)).body;

  const locations = (await call("/v1/admin/offers/inventory-locations", "GET", undefined, admin.headers)).body;
  const locationId = locations[0].locationId;
  const pos = await call(`/v1/admin/offers/${offerId}/inventory/positions`, "POST", { locationId }, admin.headers);
  check(pos.status === 200, "provision " + pos.status + " " + JSON.stringify(pos.body));
  detail = (await call(`/v1/admin/offers/${offerId}`, "GET", undefined, admin.headers)).body;
  const row = detail.inventoryLocations.find(x => x.stockItemId === pos.body.stockItemId);
  const inv = await call(`/v1/admin/offers/${offerId}/inventory`, "PUT", {
    onHand: 5, reason: "TB296 final verification", stockItemId: row.stockItemId, expectedVersion: row.revision,
    operationId: crypto.randomUUID(),
  }, admin.headers);
  check(inv.status === 200, "inventory " + inv.status + " " + JSON.stringify(inv.body));
  detail = (await call(`/v1/admin/offers/${offerId}`, "GET", undefined, admin.headers)).body;
  const price = await call(`/v1/admin/offers/${offerId}/price`, "PUT", {
    amount: 100000, currency: null, market: null, expectedVersion: "absent", operationId: crypto.randomUUID(),
  }, admin.headers);
  check(price.status === 200, "price " + price.status + " " + JSON.stringify(price.body));
  detail = (await call(`/v1/admin/offers/${offerId}`, "GET", undefined, admin.headers)).body;
  const active = await call(`/v1/admin/offers/${offerId}`, "PATCH", { status: "Active", expectedVersion: detail.revisions.offer }, admin.headers);
  check(active.status === 200, "activate " + active.status + " " + JSON.stringify(active.body));
  return { offerId, sellerId: seller, variantId: variant };
}

async function setSpecific(admin, offerId, methodIds) {
  const d = (await call(`/v1/admin/offers/${offerId}`, "GET", undefined, admin.headers)).body;
  const r = await call(`/v1/admin/offers/${offerId}/fulfillment`, "PUT", {
    responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Specific", shippingMethodIds: methodIds,
    expectedVersion: d.revisions.offer,
  }, admin.headers);
  check(r.status === 200, "setSpecific " + r.status + " " + JSON.stringify(r.body));
}
async function setAutomatic(admin, offerId) {
  const d = (await call(`/v1/admin/offers/${offerId}`, "GET", undefined, admin.headers)).body;
  const r = await call(`/v1/admin/offers/${offerId}/fulfillment`, "PUT", {
    responsibility: "Platform", shippingTypeId: STANDARD, shippingMode: "Automatic",
    expectedVersion: d.revisions.offer,
  }, admin.headers);
  check(r.status === 200, "setAutomatic " + r.status + " " + JSON.stringify(r.body));
}

function cleanupOffer(offerId) {
  const list = quote(offerId);
  const S = [];
  S.push(`DELETE FROM inventory.reservations WHERE stock_item_id IN (SELECT stock_item_id FROM inventory.stock_positions WHERE offer_id IN (${list}))`);
  S.push(`DELETE FROM inventory.offer_inventory_changes WHERE offer_id IN (${list})`);
  S.push(`DELETE FROM inventory.offer_allocations WHERE offer_id IN (${list})`);
  S.push(`DELETE FROM inventory.stock_positions WHERE offer_id IN (${list})`);
  S.push(`DELETE FROM pricing.offer_price_changes WHERE offer_id IN (${list})`);
  S.push(`DELETE FROM pricing.prices WHERE offer_id IN (${list})`);
  S.push(`DELETE FROM offer.offer_shipping_methods WHERE offer_id IN (${list})`);
  S.push(`DELETE FROM offer.offer_history WHERE offer_id IN (${list})`);
  S.push(`DELETE FROM offer.outbox_messages WHERE payload::text LIKE ${quote("%" + offerId + "%")}`);
  S.push(`DELETE FROM offer.offers WHERE offer_id IN (${list})`);
  psql("BEGIN;" + S.map(s => s + ";").join("") + "COMMIT;");
  return psql(`select (select count(*) from offer.offers where offer_id=${list})||'|'||(select count(*) from offer.offer_shipping_methods where offer_id=${list})||'|'||(select count(*) from offer.offer_history where offer_id=${list})`);
}

function fulfillableCustomers() { return 1; }

async function createGuestCart(customer, offerId) {
  const cart = await call("/v1/storefront/cart", "POST", null, { ...customer.auth });
  check(cart.status === 200, "cart create " + cart.status + " " + JSON.stringify(cart.body));
  const cartId = L.uuid(cart.body.cartId);
  const merge = await call("/v1/storefront/cart/merge", "POST", { cartId }, { ...customer.auth, "X-Tooba-Guest-Secret": cart.body.guestSecret });
  check(merge.status === 200, "cart merge " + merge.status + " " + JSON.stringify(merge.body).slice(0, 300));
  const mergedId = L.uuid(merge.body.cartId ?? cartId);
  const version = merge.body.version ?? cart.body.version;
  const add = await call(`/v1/storefront/cart/${mergedId}/lines`, "POST", { offerId, quantity: 1 },
    { ...customer.auth, "X-Tooba-Cart-Version": String(version) });
  check(add.status === 200, "add line " + add.status + " " + JSON.stringify(add.body));
  return { cartId: mergedId, originalCartId: cartId, secret: null, cartVersion: add.body.version, offerId, quantity: 1 };
}

(async () => {
  const admin = await adminContext();
  const owned = { checkoutIds: [], cartIds: [], offerIds: [], userId: null };
  let c05Customer = null;
  const customer = await L.registerCustomer("tb296-final");
  owned.userId = customer.userId;
  const offerId = L.pickCleanOffers(1)[0];
  const offerA = { offerId };
  const initial = JSON.parse(psql(`select json_build_object('responsibility',fulfillment_responsibility,'type',fulfillment_shipping_type_id,'mode',shipping_selection_mode,'updatedAt',updated_at) from offer.offers where offer_id=${quote(offerId)}`));
  const startedAt = new Date().toISOString();

  try {
    // SHIP-15: Specific [tipax:express] -> projection shows only that method.
    await setSpecific(admin, offerA.offerId, [TIPAX_EXPRESS]);
    const base = await createGuestCart(customer, offerA.offerId);
    owned.cartIds.push(base.cartId, base.originalCartId);
    const proj15 = await call("/v1/storefront/shipping/projection", "POST",
      { cartId: base.cartId, provinceName: "تهران", cityName: "تهران", language: "fa", methodCode: "tipax:express" },
      { ...customer.auth });
    const methods15 = (proj15.body?.methods ?? []).map(m => m.methodCode);
    const onlyAllowed = methods15.length > 0 && methods15.every(code => code === "tipax:express");
    rec("SHIP-15", proj15.status === 200 && onlyAllowed ? "PASS" : "FAIL",
      { status: proj15.status, methods: methods15, allowed: "tipax:express" });

    // SHIP-17: forged unselected method is rejected by the real selection writer.
    const dates = proj15.body?.deliveryDates ?? [];
    const windows = proj15.body?.deliveryTimeWindows ?? [];
    const anyDate = (dates[0] && dates[0].value) || proj15.body?.minimumDeliveryDate;
    const anyWindow = (windows[0] && windows[0].value) || "9-12";
    const selectionBody = (methodCode) => ({
      cartId: base.cartId, expectedCartVersion: base.cartVersion,
      recipientName: "TB296 Final", contactMobile: "09120000000", provinceName: "تهران", cityName: "تهران",
      postalAddress: "TB296 final address", postalCode: "1234567890", savedAddressId: null,
      firstName: "TB296", lastName: "Final",
      shippingMethodCode: methodCode, selectedDeliveryDate: anyDate || "", selectedDeliveryTimeWindow: anyWindow,
      customerNote: null,
    });
    const forged = await call("/v1/storefront/shipping/selection", "PUT", selectionBody("post:standard"),
      { ...customer.auth });
    rec("SHIP-17", forged.status === 400 && forged.body?.errorCode === "shipping.method.unavailable" ? "PASS" : "FAIL",
      { status: forged.status, errorCode: forged.body?.errorCode, tried: "post:standard while specific tipax:express", date: anyDate || null, window: anyWindow });

    const valid = await call("/v1/storefront/shipping/selection", "PUT", selectionBody("tipax:express"),
      { ...customer.auth });
    let checkout = null;
    if (valid.status === 200) {
      checkout = await call("/v1/storefront/shipping/commit", "POST", {
        cartId: base.cartId, expectedCartVersion: base.cartVersion,
        idempotencyKey: "TB296-sub-" + crypto.randomUUID(),
      }, { ...customer.auth });
      if (checkout.status === 200 && checkout.body?.checkoutId) owned.checkoutIds.push(L.uuid(checkout.body.checkoutId));
    }
    const draftDebug = psql(`select coalesce(shipping_method_code,'NULL')||'|'||coalesce((select string_agg(distinct method_code,',') from "order".cart_shipping_groups where cart_id=${quote(base.cartId)}),'NULL') from "order".cart_shipping_drafts where cart_id=${quote(base.cartId)}`);
    const assignmentDebug = (await call(`/v1/admin/offers/${offerId}`, "GET", undefined, admin.headers)).body;
    rec("SHIP-15-checkout", valid.status === 200 && checkout && checkout.status === 200 ? "PASS" : "FAIL",
      { selectionStatus: valid.status, selectionError: valid.body?.errorCode, checkoutStatus: checkout?.status, checkoutError: checkout?.body?.errorCode, date: anyDate || null, window: anyWindow, draft: draftDebug, mode: assignmentDebug?.fulfillmentShippingMode, ids: assignmentDebug?.fulfillmentShippingMethodIds });

    // SHIP-19: a saved draft is revalidated at final checkout after the offer allowlist changes.
    const base19 = await createGuestCart(customer, offerA.offerId);
    owned.cartIds.push(base19.cartId, base19.originalCartId);
    const proj19 = await call("/v1/storefront/shipping/projection", "POST",
      { cartId: base19.cartId, provinceName: "تهران", cityName: "تهران", language: "fa", methodCode: "tipax:express" },
      { ...customer.auth });
    const d19 = proj19.body?.deliveryDates ?? []; const w19 = proj19.body?.deliveryTimeWindows ?? [];
    const sel19 = await call("/v1/storefront/shipping/selection", "PUT", {
      cartId: base19.cartId, expectedCartVersion: base19.cartVersion,
      recipientName: "TB296 Final", contactMobile: "09120000000", provinceName: "تهران", cityName: "تهران",
      postalAddress: "TB296 final address", postalCode: "1234567890", savedAddressId: null, firstName: "TB296", lastName: "Final",
      shippingMethodCode: "tipax:express", selectedDeliveryDate: (d19[0] && d19[0].value) || "", selectedDeliveryTimeWindow: (w19[0] && w19[0].value) || "9-12",
      customerNote: null,
    }, { ...customer.auth });
    await setSpecific(admin, offerA.offerId, [POST]); // stale: draft still tipax:express
    const staleCheckout = await call("/v1/storefront/shipping/commit", "POST", {
      cartId: base19.cartId, expectedCartVersion: base19.cartVersion,
      idempotencyKey: "TB296-stale-" + crypto.randomUUID(),
    }, { ...customer.auth });
    if (staleCheckout.status === 200 && staleCheckout.body?.checkoutId) owned.checkoutIds.push(L.uuid(staleCheckout.body.checkoutId));
    const staleOrders = staleCheckout.status === 200 ? psql(`select count(*) from "order".order_lines where offer_id=${quote(offerA.offerId)}`) : "0";
    rec("SHIP-19", sel19.status === 200 && staleCheckout.status >= 400 && staleOrders === "0" ? "PASS" : "FAIL",
      { selectionStatus: sel19.status, staleCheckoutStatus: staleCheckout.status, staleError: staleCheckout.body?.errorCode, ordersForOffer: staleOrders });

    // SHIP-16: Automatic has no allowlist; the served projection exposes the published owner/type methods.
    await setAutomatic(admin, offerA.offerId);
    const base16 = await createGuestCart(customer, offerA.offerId);
    owned.cartIds.push(base16.cartId, base16.originalCartId);
    const proj16 = await call("/v1/storefront/shipping/projection", "POST",
      { cartId: base16.cartId, provinceName: "تهران", cityName: "تهران", language: "fa" },
      { ...customer.auth });
    const automaticMethods = (proj16.body?.methods ?? []).map(m => m.methodCode).sort();
    const adminCandidates = (await call(`/v1/admin/offers/${offerA.offerId}/shipping-methods?language=fa`, "GET", undefined, admin.headers)).body?.methods ?? [];
    const expectedCodes16 = [...new Set(adminCandidates.map(m => m.optionCode ? `${m.serviceCode}:${m.optionCode}` : m.serviceCode))].sort();
    rec("SHIP-16", proj16.status === 200 && expectedCodes16.includes("post") && expectedCodes16.includes("tipax:express") && JSON.stringify(automaticMethods) === JSON.stringify(expectedCodes16) ? "PASS" : "FAIL",
      { status: proj16.status, projectionMethods: automaticMethods, expectedCodes: expectedCodes16, adminCandidates: adminCandidates.map(m => m.methodId), note: "exact published bindings, including service-level post; no invented option aliases; future-publication subcase still required" });    // SHIP-16-heavy: after Automatic, selecting the heavy type exposes its exact published option method.
    const cur16h = (await call(`/v1/admin/offers/${offerId}`, "GET", undefined, admin.headers)).body;
    const heavySet = await call(`/v1/admin/offers/${offerId}/fulfillment`, "PUT",
      { responsibility: "Platform", shippingTypeId: HEAVY, shippingMode: "Automatic", expectedVersion: cur16h.revisions.offer }, admin.headers);
    const baseH = await createGuestCart(customer, offerId);
    owned.cartIds.push(baseH.cartId, baseH.originalCartId);
    const projH = await call("/v1/storefront/shipping/projection", "POST",
      { cartId: baseH.cartId, provinceName: "تهران", cityName: "تهران", language: "fa" },
      { ...customer.auth });
    const heavyMethods = (projH.body?.methods ?? []).map(m => m.methodCode).sort();
    const heavyCandidates = (await call(`/v1/admin/offers/${offerId}/shipping-methods?language=fa`, "GET", undefined, admin.headers)).body?.methods ?? [];
    const heavyExpected = [...new Set(heavyCandidates.map(m => m.optionCode ? `${m.serviceCode}:${m.optionCode}` : m.serviceCode))].sort();
    rec("SHIP-16-heavy", heavySet.status === 200 && projH.status === 200 && heavyMethods.includes("post:standard")
      && JSON.stringify(heavyMethods) === JSON.stringify(heavyExpected) ? "PASS" : "FAIL",
      { typeSetStatus: heavySet.status, projectionMethods: heavyMethods, expectedCodes: heavyExpected });    // SHIP-18: two offers in the same seller group with disjoint allowlists -> group unavailable.
    const sellerOfA = psql(`select seller_party_id from offer.offers where offer_id=${quote(offerId)}`);
    const offerBId = psql(`select o.offer_id from offer.offers o join pricing.prices p on p.offer_id=o.offer_id and p.status='Active' join inventory.stock_positions s on s.offer_id=o.offer_id where o.seller_party_id=${quote(sellerOfA)} and o.offer_id<>${quote(offerId)} and o.status='Active' and o.channel='Marketplace' and o.fulfillment_responsibility is null and s.on_hand>1 and not exists(select 1 from "order".order_lines l where l.offer_id=o.offer_id) order by o.offer_id limit 1`).trim();
    if (/^[0-9a-f-]{36}$/i.test(offerBId)) {
      const initialB = JSON.parse(psql(`select json_build_object('updatedAt',updated_at) from offer.offers where offer_id=${quote(offerBId)}`));
      const startedB = new Date().toISOString();
      try {
        await setSpecific(admin, offerId, [TIPAX_EXPRESS]);
        await setSpecific(admin, offerBId, [POST]);
        const base18 = await createGuestCart(customer, offerId);
        owned.cartIds.push(base18.cartId, base18.originalCartId);
        const addB = await call(`/v1/storefront/cart/${base18.cartId}/lines`, "POST", { offerId: offerBId, quantity: 1 },
          { ...customer.auth, "X-Tooba-Cart-Version": String(base18.cartVersion) });
        const ver18 = addB.body?.version ?? base18.cartVersion;
        const proj18 = await call("/v1/storefront/shipping/projection", "POST",
          { cartId: base18.cartId, provinceName: "تهران", cityName: "تهران", language: "fa" },
          { ...customer.auth });
        const methods18 = (proj18.body?.methods ?? []).map(m => m.methodCode).sort();
        const sel18 = await call("/v1/storefront/shipping/selection", "PUT", {
          cartId: base18.cartId, expectedCartVersion: ver18,
          recipientName: "TB296 Final", contactMobile: "09120000000", provinceName: "تهران", cityName: "تهران",
          postalAddress: "TB296 final address", postalCode: "1234567890", savedAddressId: null, firstName: "TB296", lastName: "Final",
          shippingMethodCode: "tipax:express", selectedDeliveryDate: (proj18.body?.deliveryDates?.[0]?.value) || "", selectedDeliveryTimeWindow: (proj18.body?.deliveryTimeWindows?.[0]?.value) || "9-12",
          customerNote: null,
        }, { ...customer.auth });
        rec("SHIP-18", sel18.status === 400 && sel18.body?.errorCode === "shipping.method.unavailable" && methods18.length === 0 ? "PASS" : "FAIL",
          { offerA: offerId, offerB: offerBId, projectionMethods: methods18, selectionStatus: sel18.status, selectionError: sel18.body?.errorCode, expected: "disjoint group unavailable, no union" });
        // C05: one seller, two lines, two distinct chosen methods -> two independent groups.
    const sellerC05 = psql(`select seller_party_id from offer.offers where offer_id=${quote(offerId)}`);
    const c05Offer = psql(`select o.offer_id from offer.offers o join pricing.prices p on p.offer_id=o.offer_id and p.status='Active' join inventory.stock_positions s on s.offer_id=o.offer_id where o.seller_party_id=${quote(sellerC05)} and o.offer_id<>${quote(offerId)} and o.status='Active' and o.channel='Marketplace' and o.fulfillment_responsibility is null and s.on_hand>1 and not exists(select 1 from "order".order_lines l where l.offer_id=o.offer_id) order by o.offer_id limit 1`).trim();
    if (/^[0-9a-f-]{36}$/i.test(c05Offer)) {
      const initialC = JSON.parse(psql(`select json_build_object('updatedAt',updated_at) from offer.offers where offer_id=${quote(c05Offer)}`));
      const startedC = new Date().toISOString();
      try {
        await setAutomatic(admin, offerId);
        await setAutomatic(admin, c05Offer);
        c05Customer = await L.registerCustomer("tb296-r1-c05-" + crypto.randomUUID().slice(0, 8));
        const baseC = await createGuestCart(c05Customer, offerId);
        owned.cartIds.push(baseC.cartId, baseC.originalCartId);
        const addC = await call(`/v1/storefront/cart/${baseC.cartId}/lines`, "POST", { offerId: c05Offer, quantity: 1 },
          { ...c05Customer.auth, "X-Tooba-Cart-Version": String(baseC.cartVersion) });
        const verC = addC.body?.version ?? baseC.cartVersion;
        const linesC = JSON.parse(psql(`select json_agg(json_build_object('id',line_id,'offer',offer_id)) from cart.cart_lines where cart_id=${quote(baseC.cartId)}`));
        const lineA = linesC.find((l) => l.offer === offerId)?.id;
        const lineB = linesC.find((l) => l.offer === c05Offer)?.id;
        const projPost = await call("/v1/storefront/shipping/projection", "POST",
          { cartId: baseC.cartId, provinceName: "تهران", cityName: "تهران", language: "fa", methodCode: "post" },
          { ...c05Customer.auth });
        const projTipax = await call("/v1/storefront/shipping/projection", "POST",
          { cartId: baseC.cartId, provinceName: "تهران", cityName: "تهران", language: "fa", methodCode: "tipax:express" },
          { ...c05Customer.auth });
        const datePost = projPost.body?.deliveryDates?.[0]?.value ?? projPost.body?.minimumDeliveryDate;
        const dateTipax = projTipax.body?.deliveryDates?.[0]?.value ?? projTipax.body?.minimumDeliveryDate;
        const winPost = projPost.body?.deliveryTimeWindows?.[0]?.value ?? "9-12";
        const winTipax = projTipax.body?.deliveryTimeWindows?.[0]?.value ?? "9-12";
        // Capture the full durable graph, not merely the presence of an old group.
        // The authenticated cart may have been merged with an earlier cart in this runner.
        const snapshotC = () => JSON.parse(psql(`select json_build_object(
          'root',(select to_jsonb(d) from "order".cart_shipping_drafts d where d.cart_id=${quote(baseC.cartId)}),
          'groups',(select coalesce(jsonb_agg(to_jsonb(g) order by g.shipping_group_id),'[]'::jsonb) from "order".cart_shipping_groups g where g.cart_id=${quote(baseC.cartId)}),
          'lines',(select coalesce(jsonb_agg(to_jsonb(l) order by l.shipping_group_id,l.cart_line_id),'[]'::jsonb) from "order".cart_shipping_group_lines l join "order".cart_shipping_groups g on g.shipping_group_id=l.shipping_group_id where g.cart_id=${quote(baseC.cartId)}))`));
        check(addC.status === 200 && lineA && lineB && linesC.length === 2 && lineA !== lineB, "C05 requires exactly two isolated cart lines");
        const beforeC = snapshotC();
        const selC = await call("/v1/storefront/shipping/selection", "PUT", {
          cartId: baseC.cartId, expectedCartVersion: verC,
          recipientName: "TB296 Closure", contactMobile: "09120000000", provinceName: "تهران", cityName: "تهران",
          postalAddress: "TB296 closure address", postalCode: "1234567890", savedAddressId: null,
          firstName: "TB296", lastName: "Closure",
          shippingMethodCode: "post",
          shippingGroups: [
            { shippingMethodCode: "post", cartLineIds: [lineA], selectedDeliveryDate: datePost, selectedDeliveryTimeWindow: winPost },
            { shippingMethodCode: "tipax:express", cartLineIds: [lineB], selectedDeliveryDate: dateTipax, selectedDeliveryTimeWindow: winTipax },
          ],
          customerNote: null,
        }, { ...c05Customer.auth });
        const draftGroups = JSON.parse(psql(`select coalesce(json_agg(json_build_object('code',method_code,'seller',seller_party_id) order by method_code),'[]'::json) from "order".cart_shipping_groups where cart_id=${quote(baseC.cartId)}`));
        const afterC = snapshotC();
        if (selC.status !== 200) {
          rec("C05-rejected-selection-graph", JSON.stringify(beforeC) === JSON.stringify(afterC) ? "PASS" : "FAIL",
            { selectionStatus: selC.status, selectionError: selC.body?.errorCode,
              unchanged: JSON.stringify(beforeC) === JSON.stringify(afterC), before: beforeC, after: afterC });
        }
        const commitC = selC.status === 200
          ? await call("/v1/storefront/shipping/commit", "POST",
              { cartId: baseC.cartId, expectedCartVersion: verC, idempotencyKey: "TB296-c05-" + crypto.randomUUID() },
              { ...c05Customer.auth })
          : { status: null, body: null };
        if (commitC.status === 200 && commitC.body?.checkoutId) owned.checkoutIds.push(L.uuid(commitC.body.checkoutId));
        const orderGroups = commitC.status === 200
          ? JSON.parse(psql(`select coalesce(json_agg(json_build_object('code',method_code) order by method_code),'[]'::json) from "order".order_shipping_groups where checkout_id=${quote(commitC.body.checkoutId)}`))
          : [];
        rec("C05", selC.status === 200 && draftGroups.length === 2 && new Set(draftGroups.map((g) => g.code)).size === 2
          && commitC.status === 200 && orderGroups.length === 2 ? "PASS" : "FAIL",
          { offerA: offerId, offerB: c05Offer, selectionStatus: selC.status, selectionError: selC.body?.errorCode, draftGroups, commitStatus: commitC.status, commitError: commitC.body?.errorCode, orderGroups, linesC, lineA, lineB });
      } finally {
        const curC = (await call(`/v1/admin/offers/${c05Offer}`, "GET", undefined, admin.headers)).body;
        if (curC?.revisions?.offer) await call(`/v1/admin/offers/${c05Offer}/fulfillment`, "PUT", { responsibility: null, shippingTypeId: null, shippingMode: "Automatic", expectedVersion: curC.revisions.offer }, admin.headers);
        psql(`delete from offer.offer_shipping_methods where offer_id=${quote(c05Offer)}; delete from offer.offer_history where offer_id=${quote(c05Offer)} and occurred_at >= ${quote(startedC)}; update offer.offers set shipping_selection_mode=null, updated_at=${quote(initialC.updatedAt)} where offer_id=${quote(c05Offer)};`);
      }
    } else {
      rec("C05", "NOT_RUN", { reason: "no second clean offer for the same seller" });
    }  } finally {
        const curB = (await call(`/v1/admin/offers/${offerBId}`, "GET", undefined, admin.headers)).body;
        if (curB?.revisions?.offer) await call(`/v1/admin/offers/${offerBId}/fulfillment`, "PUT", { responsibility: null, shippingTypeId: null, shippingMode: "Automatic", expectedVersion: curB.revisions.offer }, admin.headers);
        psql(`delete from offer.offer_shipping_methods where offer_id=${quote(offerBId)}; delete from offer.offer_history where offer_id=${quote(offerBId)} and occurred_at >= ${quote(startedB)}; update offer.offers set shipping_selection_mode=null, updated_at=${quote(initialB.updatedAt)} where offer_id=${quote(offerBId)};`);
      }
    } else {
      rec("SHIP-18", "NOT_RUN", { reason: "no second clean offer for the same seller" });
    }  } finally {
    // Exact owned cleanup: carts/checkouts/customer + restore the reused demo offer.
    const cleaned = L.cleanupOwned({ ...owned, checkoutIds: owned.checkoutIds.length ? owned.checkoutIds : [crypto.randomUUID()] });
    const cleanedC05 = c05Customer ? L.cleanupOwned({ cartIds: [], checkoutIds: [crypto.randomUUID()], userId: c05Customer.userId }) : { cartsLeft: 0, checkoutsLeft: 0, userLeft: 0 };
    const current = (await call(`/v1/admin/offers/${offerId}`, "GET", undefined, admin.headers)).body;
    if (current?.revisions?.offer) {
      await call(`/v1/admin/offers/${offerId}/fulfillment`, "PUT",
        { responsibility: null, shippingTypeId: null, shippingMode: "Automatic", expectedVersion: current.revisions.offer }, admin.headers);
    }
    psql(`delete from offer.offer_shipping_methods where offer_id=${quote(offerId)}; delete from offer.offer_history where offer_id=${quote(offerId)} and occurred_at >= ${quote(startedAt)}; update offer.offers set shipping_selection_mode=null, updated_at=${quote(initial.updatedAt)} where offer_id=${quote(offerId)};`);
    const residual = psql(`select (select coalesce(shipping_selection_mode,'NULL') from offer.offers where offer_id=${quote(offerId)})||'|'||(select count(*) from offer.offer_shipping_methods where offer_id=${quote(offerId)})||'|'||(select count(*) from offer.offer_history where offer_id=${quote(offerId)} and occurred_at >= ${quote(startedAt)})||'|'||(select (updated_at)::text from offer.offers where offer_id=${quote(offerId)})`);
    rec("SHIP-25-storefront-cleanup", cleaned.cartsLeft === 0 && cleaned.checkoutsLeft === 0 && cleanedC05.userLeft === 0 && (residual.startsWith("|0|0|") || residual.startsWith("NULL|0|0|")) ? "PASS" : "FAIL",
      { ...cleaned, residual, initial: initial.updatedAt });
    const fs = require("node:fs");
    fs.writeFileSync(path.join(__dirname, "shipping-ledger-storefront.json"), JSON.stringify({ ledger }, null, 2));
    console.log("LEDGER", path.join(__dirname, "shipping-ledger-storefront.json"));
  }
})().catch((e) => { console.error("FATAL", e); process.exitCode = 1; });
