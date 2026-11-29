/**
 * TB-296 — real mounted Offer workspace behavior against a fake adapter.
 * These tests exercise the shared admin/seller seven-tab workspace UI; no HTTP is used.
 */
import "../../../features/order-carrier-execution/install-jsdom-globals.ts";
import assert from "node:assert/strict";
import { createElement } from "react";
import test from "node:test";
import { toast } from "react-toastify";
import {
  ensureDom,
  mount,
  q,
  qq,
  setInputValue,
  waitFor,
} from "../../../features/order-carrier-execution/test-dom-harness.ts";
import { OfferWorkspace } from "../../../lib/offer-workspace/offer-workspace.tsx";
import { normalizeDigits } from "../../../lib/offer-workspace/model.ts";
import { offerWorkspaceMessages } from "../../../lib/offer-workspace/messages.ts";
import type { OfferWorkspaceAdapter } from "../../../lib/offer-workspace/types.ts";
import { baseDetail } from "./offer-workspace.mount.fixtures.ts";

ensureDom();
test.beforeEach(() => {
  window.sessionStorage.clear();
  window.localStorage.setItem("tooba.adminActorUserId", "actor-1");
  window.localStorage.setItem("tooba.sellerActorUserId", "seller-actor-1");
});

import { editAdapter, mountEdit, createAdapter, type Calls } from "./offer-workspace.mount.harness.ts";

test("edit workspace renders the seven tabs in order and only one panel at a time", async () => {
  const tree = await mountEdit();
  const labels = qq(tree.container, "[role=tab]").map((tab) => (tab.textContent ?? "").replace(/[۰-۹]/g, "").trim());
  assert.deepEqual(labels, ["مشخصات آفر", "قیمت‌گذاری", "تخفیفات", "موجودی", "ارسال", "شرایط فروش", "تاریخچه"]);
  assert.ok(tree.container.querySelector("[data-testid=offer-tab-panel-identity]"));
  assert.equal(tree.container.querySelector("[data-testid=offer-tab-panel-pricing]"), null);

  await import("../../../features/order-carrier-execution/test-dom-harness.ts").then(({ click }) =>
    click(q(tree.container, "[data-testid=offer-tab-button-pricing]")),
  );
  assert.ok(tree.container.querySelector("[data-testid=offer-tab-panel-pricing]"));
  assert.equal(tree.container.querySelector("[data-testid=offer-tab-panel-identity]"), null);
  await tree.unmount();
});

test("edit identity is locked but seller SKU stays editable and dirty", async () => {
  const tree = await mountEdit();
  assert.equal(tree.container.querySelector("[data-testid=offer-seller-picker]"), null);
  assert.equal(tree.container.querySelector("[data-testid=offer-variant-picker]"), null);
  assert.match(q(tree.container, "[data-testid=offer-workspace-seller]").textContent ?? "", /نیلوا/);
  await setInputValue(q(tree.container, "[data-testid=offer-seller-sku]"), "SKU-NEW");
  assert.ok(tree.container.querySelector("[data-testid=offer-workspace-dirty]"));
  await tree.unmount();
});

test("IRR price with decimals is invalid and never calls the price writer", async () => {
  const tree = await mountEdit();
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-tab-button-pricing]"));
  await setInputValue(q(tree.container, "[data-testid=offer-price-input]"), "1.5");
  await click(q(tree.container, "[data-testid=admin-offer-save]"));
  assert.equal(tree.calls.price, 0);
  assert.match(q(tree.container, "[data-testid=offer-message-error]").textContent ?? "", /اعشار/);
  assert.equal(tree.container.querySelector("[data-testid=offer-save-error]"), null);
  await tree.unmount();
});

test("valid price save persists and clears the pricing dirty flag", async () => {
  const tree = await mountEdit();
  const { click, setInputValue: set } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-tab-button-pricing]"));
  await set(q(tree.container, "[data-testid=offer-price-input]"), "1500");
  await click(q(tree.container, "[data-testid=admin-offer-save]"));
  assert.equal(tree.calls.price, 1);
  assert.equal(tree.current().amount, 1500);
  await waitFor(() => !tree.container.querySelector("[data-testid=offer-workspace-dirty]"));
  await tree.unmount();
});

test("owner UAT: verified edit saves emit one localized success toast per action, no-op and invalid save do not", async () => {
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  const success = toast.success;
  const info = toast.info;
  const notices: { message: unknown; options: unknown }[] = [];
  const infos: unknown[] = [];
  toast.success = (message, options) => { notices.push({ message, options }); return "offer-test-success"; };
  toast.info = (message) => { infos.push(message); return "offer-test-info"; };
  let tree: Awaited<ReturnType<typeof mountEdit>> | undefined;
  try {
    tree = await mountEdit();
    const save = () => click(q(tree!.container, "[data-testid=admin-offer-save]"));
    assert.equal(notices.length, 0, "initial load cannot report success");
    for (const sku of ["SKU-UAT-ONE", "SKU-UAT-TWO"]) {
      await setInputValue(q(tree.container, "[data-testid=offer-seller-sku]"), sku);
      await save();
      await waitFor(() => !tree!.container.querySelector("[data-testid=offer-workspace-dirty]"));
      assert.equal(tree.current().sellerSku, sku);
    }
    assert.deepEqual(notices.map(n => n.message), [offerWorkspaceMessages.fa.saved, offerWorkspaceMessages.fa.saved]);
    assert.deepEqual(notices[0]?.options, { autoClose: 3000, pauseOnHover: false, pauseOnFocusLoss: false, closeOnClick: true });
    await save();
    assert.equal(notices.length, 2);
    assert.equal(infos.at(-1), offerWorkspaceMessages.fa.noChanges);
    await click(q(tree.container, "[data-testid=offer-tab-button-pricing]"));
    await setInputValue(q(tree.container, "[data-testid=offer-price-input]"), "1.5");
    await save();
    assert.equal(notices.length, 2);
    assert.ok(tree.container.querySelector("[data-testid=offer-message-error]"));
  } finally {
    try { await tree?.unmount(); } finally { toast.success = success; toast.info = info; }
  }
});

test("inventory below reserved blocks save; valid adjust requires a reason and then persists", async () => {
  const tree = await mountEdit();
  const { click, setInputValue: set } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-tab-button-inventory]"));
  const input = qq(tree.container, "[data-testid=offer-inventory-input]")[0]!;
  await set(input, "1");
  await click(q(tree.container, "[data-testid=admin-offer-save]"));
  assert.equal(tree.calls.inventory, 0);
  assert.match(q(tree.container, "[data-testid=offer-message-error]").textContent ?? "", /رزرو/);
  await click(q(tree.container, "[data-testid=offer-message-dismiss]"));

  await set(input, "12");
  await click(q(tree.container, "[data-testid=admin-offer-save]"));
  assert.equal(tree.calls.inventory, 0);
  assert.match(q(tree.container, "[data-testid=offer-message-error]").textContent ?? "", /دلیل/);
  await click(q(tree.container, "[data-testid=offer-message-dismiss]"));

  await set(q(tree.container, "[data-testid=offer-inventory-reason]"), "شمارش انبار");
  await click(q(tree.container, "[data-testid=admin-offer-save]"));
  assert.equal(tree.calls.inventory, 1);
  assert.equal(tree.current().inventoryLocations[0]?.onHand, 12);
  await tree.unmount();
});

test("empty edit inventory can provision an eligible position without discarding an unsaved price", async () => {
  const { click, setInputValue: set } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  let current = baseDetail({ onHand: 0, reserved: 0, availableUnits: 0, inventoryLocations: [] });
  let provisions = 0;
  const tree = await mountEdit({
    loadDetail: async () => ({ ok: true, detail: current }),
    loadInventoryLocations: async () => [{ locationId: "loc-new", code: "NEW", name: "انبار جدید" }],
    provisionPosition: async locationId => {
      assert.equal(locationId, "loc-new");
      provisions++;
      current = { ...current, inventoryLocations: [{ stockItemId: "stock-new", locationId, locationCode: "NEW", locationName: "انبار جدید", revision: "new-rev", onHand: 0, reserved: 0, available: 0 }] };
      return { stockItemId: "stock-new" };
    },
  }, current);
  await click(q(tree.container, "[data-testid=offer-tab-button-pricing]"));
  await set(q(tree.container, "[data-testid=offer-price-input]"), "1500");
  await click(q(tree.container, "[data-testid=offer-tab-button-inventory]"));
  await waitFor(() => Boolean(tree.container.querySelector("[data-testid=offer-inventory-location-select]")));
  assert.equal(tree.container.querySelector("[data-testid=offer-inventory-location-select-search]"), null);
  await click(q(tree.container, "[data-testid=offer-inventory-location-select]"));
  await set(q(tree.container, "[data-testid=offer-inventory-location-select-search]"), "NEW");
  await click(q(tree.container, "[data-testid=offer-inventory-location-select-option][data-value=loc-new]"));
  assert.equal(tree.container.querySelector("[data-testid=offer-inventory-location-select-search]"), null);
  await click(q(tree.container, "[data-testid=offer-inventory-add-position]"));
  await waitFor(() => Boolean(tree.container.querySelector("[data-stock-item-id=stock-new]")));
  assert.equal(provisions, 1);
  assert.equal(normalizeDigits((q(tree.container, "[data-testid=offer-inventory-input]") as HTMLInputElement).value), "0");
  await click(q(tree.container, "[data-testid=offer-tab-button-pricing]"));
  assert.equal(normalizeDigits((q(tree.container, "[data-testid=offer-price-input]") as HTMLInputElement).value).replace(/[٬,]/g, ""), "1500");
  assert.ok(tree.container.querySelector("[data-testid=offer-workspace-dirty]"));
  await tree.unmount();
});

test("return policy hides the custom window unless Custom is selected", async () => {
  const tree = await mountEdit();
  const { click, setSelectValue: select } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-tab-button-conditions]"));
  assert.equal(tree.container.querySelector("[data-testid=offer-custom-return-days]"), null);
  await select(q(tree.container, "[data-testid=offer-return-policy]"), "Custom");
  assert.ok(tree.container.querySelector("[data-testid=offer-custom-return-days]"));
  await select(q(tree.container, "[data-testid=offer-return-policy]"), "NonReturnable");
  assert.equal(tree.container.querySelector("[data-testid=offer-custom-return-days]"), null);
  await tree.unmount();
});

test("archived lifecycle is locked and buyability is derived", async () => {
  const tree = await mountEdit({}, baseDetail({ status: "Archived" }));
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-tab-button-conditions]"));
  assert.equal((q(tree.container, "[data-testid=offer-lifecycle]") as HTMLSelectElement).disabled, true);
  assert.match(q(tree.container, "[data-testid=offer-tab-conditions]").textContent ?? "", /بایگانی‌شده/);
  await tree.unmount();
});

test("admin shipping gates the type until responsibility is chosen and saves the real contract", async () => {
  const tree = await mountEdit();
  const { click, setSelectValue: select } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-tab-button-shipping]"));
  const type = q(tree.container, "[data-testid=offer-shipping-type]") as HTMLSelectElement;
  assert.equal(type.disabled, true);
  assert.equal(tree.container.querySelector("[data-testid=offer-shipping-service]"), null);
  await select(q(tree.container, "[data-testid=offer-shipping-responsibility]"), "Seller");
  assert.equal(type.disabled, false);
  await select(type, "type-standard");
  await click(q(tree.container, "[data-testid=admin-offer-save]"));
  assert.equal(tree.calls.fulfillment, 1); await waitFor(() => Boolean(tree.container.querySelector("[data-testid=offer-shipping-notice]")));
  await tree.unmount();
});

test("discounts and history stay explicitly gated with no fabricated data", async () => {
  const tree = await mountEdit();
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-tab-button-discounts]"));
  const discounts = q(tree.container, "[data-testid=offer-tab-discounts]").textContent ?? "";
  assert.match(discounts, /تخفیفی برای این آفر ثبت نشده/);
  assert.match(discounts, /هنوز فعال نیست/);
  await click(q(tree.container, "[data-testid=offer-tab-button-history]"));
  const history = q(tree.container, "[data-testid=offer-tab-history]").textContent ?? "";
  assert.match(history, /تاریخچه‌ای برای این آفر در دسترس نیست/);
  assert.equal(tree.container.querySelectorAll("[data-testid=offer-tab-history] li").length, 0);
  await tree.unmount();
});

test("denied detail renders the denied state instead of a fake workspace", async () => {
  const harness = editAdapter({
    loadDetail: async () => ({ ok: false, errorCode: "seller.offer.missing", denied: true }),
  });
  const tree = await mount(createElement(OfferWorkspace, { adapter: harness.adapter }));
  await waitFor(() => /دسترسی مجاز نیست/.test(tree.container.textContent ?? ""));
  assert.match(tree.container.textContent ?? "", /دسترسی مجاز نیست/);
  assert.equal(tree.container.querySelector("[data-testid=offer-workspace]"), null);
  await tree.unmount();
});

test("seller create mode disables dependent tabs, does not auto-select, and creates once", async () => {
  const calls: Calls = { commercial: 0, price: 0, inventory: 0, fulfillment: 0, created: 0, createdId: null, cancelled: 0 };
  const adapter: OfferWorkspaceAdapter = {
    role: "seller",
    mode: "create",
    fixedSeller: { sellerPartyId: "seller-1", displayName: "" },
    loadChannels: async () => ["Marketplace"],
    loadInventoryLocations: async () => [],
    searchProducts: async () => ({
      rows: [{ productId: "product-1", title: "کالای اول", brandName: "برند", primaryMediaAssetId: null, publishedVariantCount: 1 }],
      totalCount: 1,
      page: 1,
      pageSize: 10,
      hasMore: false,
    }),
    loadProductVariants: async () => ([
      { catalogVariantId: "variant-1", productId: "product-1", productTitle: "کالای اول", displayLabel: "رنگ: آبی · سایز: ۳۲", axisLabels: [{ name: "رنگ", value: "آبی" }, { name: "سایز", value: "۳۲" }], catalogCode: "C1", status: "Published" },
    ]),
    createDraft: async (input) => {
      calls.created += 1;
      calls.createdId = input.catalogVariantId;
      return { ok: true, offerId: "offer-new" };
    },
    saveCommercial: async () => ({ ok: false, errorCode: "create" }),
    savePrice: async () => ({ ok: false, errorCode: "create" }),
    saveInventory: async () => ({ ok: false, errorCode: "create" }),
    onCreated: (offerId) => {
      calls.createdId = offerId;
    },
    onCancel: () => {
      calls.cancelled += 1;
    },
  };
  window.sessionStorage.clear();
  const tree = await mount(createElement(OfferWorkspace, { adapter }));
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  const pricingTab = q(tree.container, "[data-testid=offer-tab-button-pricing]") as HTMLButtonElement;
  assert.equal(pricingTab.disabled, true);
  assert.match(q(tree.container, "[data-testid=offer-variant-picker-toggle]").textContent ?? "", /محصول/);

  await click(q(tree.container, "[data-testid=offer-product-picker-toggle]"));
  await waitFor(() => qq(tree.container, "[data-testid=offer-product-dialog-option]").length === 1);
  await click(q(tree.container, "[data-testid=offer-product-dialog-option]"));
  await waitFor(() => /رنگ: آبی/.test(tree.container.textContent ?? ""));
  await click(q(tree.container, "[data-testid=seller-create-submit]"));
  assert.equal(calls.created, 1);
  assert.equal(calls.createdId, "offer-new");
  await tree.unmount();
});

test("tab switches preserve typed draft values (UX-03)", async () => {
  const tree = await mountEdit();
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-tab-button-pricing]"));
  await setInputValue(q(tree.container, "[data-testid=offer-price-input]"), "1500");
  await click(q(tree.container, "[data-testid=offer-tab-button-conditions]"));
  await click(q(tree.container, "[data-testid=offer-tab-button-pricing]"));
  const failedValue = (q(tree.container, "[data-testid=offer-price-input]") as HTMLInputElement).value;
  assert.equal(normalizeDigits(failedValue).replace(/[٬,]/g, ""), "1500");
  assert.ok(tree.container.querySelector("[data-testid=offer-workspace-dirty]"));
  await tree.unmount();
});

test("picker selection survives paging in both directions (UX-29)", async () => {
  const adapter: OfferWorkspaceAdapter = {
    role: "admin",
    mode: "create",
    loadChannels: async () => ["Marketplace"],
    loadInventoryLocations: async () => [],
    searchSellers: async (_search, page) => ({
      rows: page === 1
        ? [{ sellerPartyId: "seller-a", displayName: "فروشنده الف" }]
        : [{ sellerPartyId: "seller-b", displayName: "فروشنده ب" }],
      totalCount: 2,
      page,
      pageSize: 1,
      hasMore: page === 1,
    }),
    searchProducts: async () => ({ rows: [], totalCount: 0, page: 1, pageSize: 10, hasMore: false }),
    loadProductVariants: async () => [],
    createDraft: async () => ({ ok: false, errorCode: "unused" }),
    saveCommercial: async () => ({ ok: false, errorCode: "create" }),
    savePrice: async () => ({ ok: false, errorCode: "create" }),
    saveInventory: async () => ({ ok: false, errorCode: "create" }),
    onCreated: () => undefined,
    onCancel: () => undefined,
  };
  const tree = await mount(createElement(OfferWorkspace, { adapter }));
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-seller-picker-toggle]"));
  await waitFor(() => qq(tree.container, "[data-testid=offer-seller-dialog-option]").length === 1);
  await click(qq(tree.container, "[data-testid=offer-seller-dialog-option]")[0]!); await click(q(tree.container, "[data-testid=offer-seller-picker-toggle]")); await waitFor(() => qq(tree.container, "[data-testid=offer-seller-dialog-option]").length === 1); await click(q(tree.container, "[data-testid=offer-seller-dialog-next]"));
  await waitFor(() => (qq(tree.container, "[data-testid=offer-seller-dialog-option]")[0]?.textContent ?? "").includes("ب"));
  await click(q(tree.container, "[data-testid=offer-seller-dialog-prev]"));
  await waitFor(() => (qq(tree.container, "[data-testid=offer-seller-dialog-option]")[0]?.textContent ?? "").includes("الف"));
  assert.equal(qq(tree.container, "[data-testid=offer-seller-dialog-option]")[0]?.getAttribute("aria-pressed"), "true");
  await tree.unmount();
});

test("a failed save keeps the typed data and surfaces the error (UX-22)", async () => {
  const tree = await mountEdit({
    savePrice: async () => ({ ok: false, errorCode: "platform.unexpected" }),
  });
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-tab-button-pricing]"));
  await setInputValue(q(tree.container, "[data-testid=offer-price-input]"), "1500");
  await click(q(tree.container, "[data-testid=admin-offer-save]"));
  assert.ok(tree.container.querySelector("[data-testid=offer-message-error]"));
  const failedValue = (q(tree.container, "[data-testid=offer-price-input]") as HTMLInputElement).value;
  assert.equal(normalizeDigits(failedValue).replace(/[٬,]/g, ""), "1500");
  assert.ok(tree.container.querySelector("[data-testid=offer-workspace]"));
  await tree.unmount();
});

test("unsaved changes arm the beforeunload guard (UX-23)", async () => {
  const tree = await mountEdit();
  await setInputValue(q(tree.container, "[data-testid=offer-seller-sku]"), "SKU-UNSAVED");
  const event = new window.Event("beforeunload", { cancelable: true });
  window.dispatchEvent(event);
  assert.equal(event.defaultPrevented, true);
  await tree.unmount();
});
test("product and variant are independent: product change clears the old variant", async () => {
  window.sessionStorage.clear();
  const tree = await mount(createElement(OfferWorkspace, { adapter: createAdapter() }));
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-product-picker-toggle]"));
  await waitFor(() => qq(tree.container, "[data-testid=offer-product-dialog-option]").length === 3);
  await click(qq(tree.container, "[data-testid=offer-product-dialog-option]")[0]!);
  await waitFor(() => /محصول چندتنوع/.test(tree.container.textContent ?? ""));
  await click(q(tree.container, "[data-testid=offer-variant-picker-toggle]"));
  await waitFor(() => qq(tree.container, "[data-testid=offer-variant-option]").length === 2);
  assert.match(q(tree.container, "[data-testid=offer-variant-dialog]").textContent ?? "", /رنگ: آبی/);
  assert.match(q(tree.container, "[data-testid=offer-variant-dialog]").textContent ?? "", /سایز: ۳۲/);
  await click(qq(tree.container, "[data-testid=offer-variant-option]")[0]!);
  await waitFor(() => /رنگ: آبی/.test(tree.container.textContent ?? ""));

  await click(q(tree.container, "[data-testid=offer-product-picker-toggle]"));
  await waitFor(() => qq(tree.container, "[data-testid=offer-product-dialog-option]").length === 3);
  await click(qq(tree.container, "[data-testid=offer-product-dialog-option]")[1]!);
  await waitFor(() => /ظرفیت: ۱ لیتر/.test(tree.container.textContent ?? ""));
  assert.match(tree.container.textContent ?? "", /یک تنوع قابل عرضه دارد/);
  assert.doesNotMatch(q(tree.container, "[data-testid=offer-variant-picker-toggle]").textContent ?? "", /آبی/);
  await tree.unmount();
});

test("a product without sellable variants shows a clear message", async () => {
  window.sessionStorage.clear();
  const tree = await mount(createElement(OfferWorkspace, { adapter: createAdapter() }));
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-product-picker-toggle]"));
  await waitFor(() => qq(tree.container, "[data-testid=offer-product-dialog-option]").length === 3);
  await click(qq(tree.container, "[data-testid=offer-product-dialog-option]")[2]!);
  await waitFor(() => /این محصول تنوع قابل عرضه ندارد/.test(tree.container.textContent ?? ""));
  await click(q(tree.container, "[data-testid=offer-variant-picker-toggle]"));
  await waitFor(() => /این محصول تنوع قابل عرضه ندارد/.test(q(tree.container, "[data-testid=offer-variant-dialog]").textContent ?? ""));
  await tree.unmount();
});

test("existing active listing is explained and linked before create", async () => {
  window.sessionStorage.clear();
  let navigated = ""; let creates = 0;
  const adapter = createAdapter({ findActiveOffer: async () => ({ offerId: "existing-offer" }), onCreated: id => { navigated = id; }, createDraft: async () => { creates++; return { ok: false, errorCode: "unexpected" }; } });
  const tree = await mount(createElement(OfferWorkspace, { adapter }));
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-seller-picker-toggle]"));
  await waitFor(() => qq(tree.container, "[data-testid=offer-seller-dialog-option]").length === 1);
  await click(q(tree.container, "[data-testid=offer-seller-dialog-option]"));
  await click(q(tree.container, "[data-testid=offer-product-picker-toggle]"));
  await waitFor(() => qq(tree.container, "[data-testid=offer-product-dialog-option]").length === 3);
  await click(qq(tree.container, "[data-testid=offer-product-dialog-option]")[1]!);
  await waitFor(() => Boolean(tree.container.querySelector("[data-testid=offer-message-duplicate]")));
  assert.equal(navigated, "");
  await click(q(tree.container, "[data-testid=offer-message-dismiss]"));
  assert.equal(tree.container.querySelector("[data-testid=offer-message-duplicate]"), null);
  const submit = q(tree.container, "[data-testid=admin-offer-submit]") as HTMLButtonElement;
  assert.equal(submit.disabled, false);
  assert.match(submit.textContent ?? "", /مشاهده آفر موجود/);
  await click(submit);
  await waitFor(() => Boolean(tree.container.querySelector("[data-testid=offer-message-duplicate]")));
  await click(q(tree.container, "[data-testid=offer-message-open-existing]"));
  assert.equal(navigated, "existing-offer");
  assert.equal(creates, 0);
  await tree.unmount();
});

test("formatted amount input normalizes Persian digits and never turns empty into zero", async () => {
  const tree = await mountEdit();
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-tab-button-pricing]"));
  const input = q(tree.container, "[data-testid=offer-price-input]") as HTMLInputElement;
  await setInputValue(input, "۱۲۳۴۵۶۷");
  assert.equal(normalizeDigits(input.value).replace(/[٬,]/g, ""), "1234567");
  await click(q(tree.container, "[data-testid=admin-offer-save]"));
  assert.equal(tree.calls.price, 1);
  assert.equal(tree.current().amount, 1234567);

  await setInputValue(input, "");
  await click(q(tree.container, "[data-testid=admin-offer-save]"));
  assert.equal(tree.calls.price, 1);
  assert.match(q(tree.container, "[data-testid=offer-message-retire]").textContent ?? "", /حذف قیمت/);
  await click(q(tree.container, "[data-testid=offer-message-dismiss]"));
  assert.equal(tree.calls.price, 1);
  assert.equal(tree.current().amount, 1234567);
  await tree.unmount();
});

test("partial inventory save keeps the failed location draft and retries only the remainder", async () => {
  const harness = editAdapter();
  let failSecond = true;
  const calls: string[] = [];
  const original = harness.adapter.saveInventory;
  harness.adapter.saveInventory = async (input) => {
    calls.push(input.stockItemId);
    if (input.stockItemId === "stock-b" && failSecond) {
      failSecond = false;
      return { ok: false, errorCode: "platform.unexpected" };
    }
    const result = await original(input);
    return result;
  };
  window.sessionStorage.clear();
  const tree = await mount(createElement(OfferWorkspace, { adapter: harness.adapter }));
  await waitFor(() => Boolean(tree.container.querySelector("[data-testid=offer-workspace]")));
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-tab-button-inventory]"));
  const rows = qq(tree.container, "[data-testid=offer-inventory-row]");
  const inputA = q(rows[0]!, "[data-testid=offer-inventory-input]");
  const inputB = q(rows[1]!, "[data-testid=offer-inventory-input]");
  await setInputValue(inputA, "12");
  await setInputValue(inputB, "9");
  await setInputValue(q(tree.container, "[data-testid=offer-inventory-reason]"), "شمارش");
  await click(q(tree.container, "[data-testid=admin-offer-save]"));
  assert.deepEqual(calls, ["stock-a", "stock-b"]);
  assert.match(tree.container.textContent ?? "", /بخشی از تغییرات ذخیره شد/);
  const freshRows = qq(tree.container, "[data-testid=offer-inventory-row]");
  assert.equal(normalizeDigits((q(freshRows[1]!, "[data-testid=offer-inventory-input]") as HTMLInputElement).value), "9");
  assert.equal((q(tree.container, "[data-testid=offer-inventory-reason]") as HTMLTextAreaElement).value, "شمارش");
  await click(q(tree.container, "[data-testid=admin-offer-save]"));
  assert.deepEqual(calls, ["stock-a", "stock-b", "stock-b"]);
  assert.equal(harness.current().inventoryLocations.find((row) => row.stockItemId === "stock-b")?.onHand, 9);
  await tree.unmount();
});

test("a network save is uncertain: draft kept, no retry button, reload action offered", async () => {
  const tree = await mountEdit({ savePrice: async () => ({ ok: false, errorCode: "host-unreachable" }) });
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-tab-button-pricing]"));
  await setInputValue(q(tree.container, "[data-testid=offer-price-input]"), "1500");
  await click(q(tree.container, "[data-testid=admin-offer-save]"));
  assert.match(q(tree.container, "[data-testid=offer-message-reload]").textContent ?? "", /نتیجه ذخیره قطعی نیست/);
  assert.equal(tree.container.querySelector("[data-testid=offer-save-retry]"), null);
  assert.ok(tree.container.querySelector("[data-testid=offer-message-reload]"));
  assert.equal(normalizeDigits((q(tree.container, "[data-testid=offer-price-input]") as HTMLInputElement).value).replace(/[٬,]/g, ""), "1500");
  await tree.unmount();
});

