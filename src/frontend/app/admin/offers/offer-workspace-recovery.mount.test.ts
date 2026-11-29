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
import { ReservationPolicyReadOnly } from "../reservation-policy-editor.tsx";
import type { ReservationPolicyEditorView } from "../reservation-policy-api.ts";

ensureDom();
test.beforeEach(() => {
  window.sessionStorage.clear();
  window.localStorage.setItem("tooba.adminActorUserId", "actor-1");
  window.localStorage.setItem("tooba.sellerActorUserId", "seller-actor-1");
});

import { editAdapter, mountEdit, createAdapter, type Calls } from "./offer-workspace.mount.harness.ts";

test("read-only view loads server values, preserves an existing edit draft, and exposes no save action", async () => {
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  const first = await mountEdit();
  const originalSku = first.current().sellerSku ?? "";
  await setInputValue(q(first.container, "[data-testid=offer-seller-sku]"), "SKU-UNSAVED-VIEW");
  await first.unmount();
  const saved = Array.from({ length: window.sessionStorage.length }, (_, index) => {
    const key = window.sessionStorage.key(index)!;
    return [key, window.sessionStorage.getItem(key)];
  });
  const view = await mount(createElement(OfferWorkspace, { adapter: first.adapter, readOnly: true }));
  try {
    await waitFor(() => Boolean(view.container.querySelector("[data-testid=offer-workspace]")));
    assert.equal(q(view.container, "[data-testid=offer-seller-sku]").textContent, originalSku || "—");
    assert.equal(view.container.querySelector("[data-offer-save]"), null);
    assert.equal(view.container.querySelector("[data-testid=offer-workspace-dirty]"), null);
    for (const tab of ["identity", "pricing", "discounts", "inventory", "shipping", "conditions"]) {
      await click(q(view.container, `[data-testid=offer-tab-button-${tab}]`));
      const pane = q(view.container, "[data-testid=offer-view-fields]");
      assert.equal(pane.querySelector("input, select, textarea, [contenteditable=true], [role=combobox]"), null);
      assert.equal(pane.querySelector("button"), null);
    }
    await click(q(view.container, "[data-testid=offer-tab-button-history]"));
    assert.ok(view.container.querySelector("[data-testid=offer-tab-panel-history]"));
    assert.equal(first.calls.commercial + first.calls.price + first.calls.inventory + first.calls.fulfillment, 0);
    await click(q(view.container, "[data-testid=offer-cancel]"));
    assert.equal(first.calls.cancelled, 1);
    for (const [key, value] of saved) assert.equal(window.sessionStorage.getItem(key!), value);
  } finally { await view.unmount(); }
});

test("language navigation restores unsaved selections and drafts", async () => {
  window.sessionStorage.clear();
  const first = await mountEdit();
  await setInputValue(q(first.container, "[data-testid=offer-seller-sku]"), "SKU-LANG");
  const firstDirty = first.container.querySelector("[data-testid=offer-workspace-dirty]");
  assert.ok(firstDirty);
  await first.unmount();

  const second = await mount(createElement(OfferWorkspace, { adapter: first.adapter }));
  await waitFor(() => /SKU-LANG/.test((q(second.container, "[data-testid=offer-seller-sku]") as HTMLInputElement).value));
  assert.equal((q(second.container, "[data-testid=offer-seller-sku]") as HTMLInputElement).value, "SKU-LANG");
  await second.unmount();
});

test("an isolated third-language definition drives direction and copy without touching the live registry", async () => {
  window.sessionStorage.clear();
  const harness = editAdapter();
  const tree = await mount(createElement(OfferWorkspace, {
    adapter: harness.adapter,
    localeDefinition: { code: "tr-TR", culture: "tr-TR", language: "tr", direction: "ltr", calendar: "gregorian" },
    messages: { titleEdit: "Teklif", tabs: { ...offerWorkspaceMessages.fa.tabs, identity: "Kimlik" } },
  }));
  await waitFor(() => Boolean(tree.container.querySelector("[data-testid=offer-workspace]")));
  const root = q(tree.container, "[data-testid=offer-workspace]");
  assert.equal(root.getAttribute("dir"), "ltr");
  assert.equal(root.getAttribute("lang"), "tr-TR");
  assert.match(tree.container.textContent ?? "", /Kimlik/);
  await tree.unmount();
});

test("rapid double submit creates exactly one draft", async () => {
  window.sessionStorage.clear();
  let created = 0;
  const adapter = createAdapter({
    createDraft: async () => {
      created += 1;
      await new Promise((resolve) => setTimeout(resolve, 80));
      return { ok: true, offerId: "offer-once" };
    },
  });
  const tree = await mount(createElement(OfferWorkspace, { adapter }));
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-seller-picker-toggle]"));
  await waitFor(() => qq(tree.container, "[data-testid=offer-seller-dialog-option]").length === 1);
  await click(q(tree.container, "[data-testid=offer-seller-dialog-option]"));
  await click(q(tree.container, "[data-testid=offer-product-picker-toggle]"));
  await waitFor(() => qq(tree.container, "[data-testid=offer-product-dialog-option]").length === 3);
  await click(qq(tree.container, "[data-testid=offer-product-dialog-option]")[1]!);
  await waitFor(() => /ظرفیت:/.test(tree.container.textContent ?? ""));
  const submit = q(tree.container, "[data-testid=admin-offer-submit]");
  await click(submit);
  await click(submit);
  await waitFor(() => created > 0);
  assert.equal(created, 1);
  await tree.unmount();
});

test("shipping selection survives a language/reload remount with scoped recovery", async () => {
  window.sessionStorage.clear();
  const first = await mountEdit();
  const { click, setSelectValue: select } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(first.container, "[data-testid=offer-tab-button-shipping]"));
  await select(q(first.container, "[data-testid=offer-shipping-responsibility]"), "Seller");
  await waitFor(() => !(q(first.container, "[data-testid=offer-shipping-type]") as HTMLSelectElement).disabled);
  await select(q(first.container, "[data-testid=offer-shipping-type]"), "type-standard");
  await first.unmount();

  const second = await mount(createElement(OfferWorkspace, { adapter: first.adapter }));
  await waitFor(() => Boolean(second.container.querySelector("[data-testid=offer-workspace]")));
  await click(q(second.container, "[data-testid=offer-tab-button-shipping]"));
  await waitFor(() => Boolean(second.container.querySelector("[data-testid=offer-shipping-responsibility]")));
  assert.equal((q(second.container, "[data-testid=offer-shipping-responsibility]") as HTMLSelectElement).value, "Seller");
  assert.equal((q(second.container, "[data-testid=offer-shipping-type]") as HTMLSelectElement).value, "type-standard");
  await second.unmount();
});

test("partial create keeps the created Draft recoverable through MessageBox", async () => {
  window.sessionStorage.clear();
  let navigated = "";
  const adapter = createAdapter({
    createAndSaveDraft: async () => ({ ok: false, errorCode: "host-unreachable", createdOfferId: "offer-partial", partial: true }),
    onCreated: (offerId) => { navigated = offerId; },
  });
  const tree = await mount(createElement(OfferWorkspace, { adapter }));
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-seller-picker-toggle]"));
  await waitFor(() => qq(tree.container, "[data-testid=offer-seller-dialog-option]").length === 1);
  await click(q(tree.container, "[data-testid=offer-seller-dialog-option]"));
  await click(q(tree.container, "[data-testid=offer-product-picker-toggle]"));
  await waitFor(() => qq(tree.container, "[data-testid=offer-product-dialog-option]").length === 3);
  await click(qq(tree.container, "[data-testid=offer-product-dialog-option]")[1]!);
  await waitFor(() => /ظرفیت:/.test(tree.container.textContent ?? ""));
  await click(q(tree.container, "[data-testid=admin-offer-submit]"));
  await waitFor(() => Boolean(tree.container.querySelector("[data-testid=offer-message-error]")));
  assert.equal(navigated, "");
  await click(q(tree.container, "[data-testid=offer-message-open-existing]"));
  assert.equal(navigated, "offer-partial");
  await tree.unmount();
});

test("platform fulfillment shows offered quantity and locks physical/warehouse controls", async () => {
  const detail = baseDetail({
    fulfillmentResponsibility: "Platform",
    offeredQuantity: 20,
    allocationHeld: 5,
    allocationRevision: "alloc-rev",
    revisions: { offer: "offer-rev", price: "price-rev", offeredQuantity: "alloc-rev" },
    capabilities: { canEditPhysicalInventory: false, canEditOfferedQuantity: true, canAssignFulfillment: false, canEditShippingPolicy: false },
  });
  const tree = await mountEdit({}, detail);
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-tab-button-inventory]"));
  const offered = q(tree.container, "[data-testid=offer-offered-quantity-input]") as HTMLInputElement;
  assert.equal(normalizeDigits(offered.value), "20");
  const physical = q(tree.container, "[data-testid=offer-inventory-input]") as HTMLInputElement;
  assert.equal(physical.disabled, true);
  await tree.unmount();
});

test("committed create clears scoped recovery before navigation and never restores the old Draft", async () => {
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  let navigated: string | null = null;
  const adapter = createAdapter({
    createAndSaveDraft: async () => ({ ok: true, offerId: "offer-committed" }),
    onCreated: (id) => { navigated = id; },
  });
  const first = await mount(createElement(OfferWorkspace, { adapter }));
  try {
    await click(q(first.container, "[data-testid=offer-seller-picker-toggle]"));
    await waitFor(() => qq(first.container, "[data-testid=offer-seller-dialog-option]").length === 1);
    await click(q(first.container, "[data-testid=offer-seller-dialog-option]"));
    await click(q(first.container, "[data-testid=offer-product-picker-toggle]"));
    await waitFor(() => qq(first.container, "[data-testid=offer-product-dialog-option]").length === 3);
    await click(qq(first.container, "[data-testid=offer-product-dialog-option]")[1]!);
    await waitFor(() => /ظرفیت:/.test(first.container.textContent ?? ""));
    await setInputValue(q(first.container, "[data-testid=offer-seller-sku]"), "P1C-COMMITTED");
    await waitFor(() => Array.from({ length: window.sessionStorage.length }, (_, i) => window.sessionStorage.key(i)).some(k => k?.includes("latest-create")));
    await click(q(first.container, "[data-testid=admin-offer-submit]"));
    await waitFor(() => navigated === "offer-committed");
    assert.equal(Array.from({ length: window.sessionStorage.length }, (_, i) => window.sessionStorage.key(i)).filter(k => k?.startsWith("tooba:offer-workspace:")).length, 0);
  } finally { await first.unmount(); }
  const second = await mount(createElement(OfferWorkspace, { adapter }));
  try {
    await waitFor(() => Boolean(second.container.querySelector("[data-testid=offer-workspace]")));
    assert.equal((q(second.container, "[data-testid=offer-seller-sku]") as HTMLInputElement).value, "");
    assert.equal((q(second.container, "[data-testid=admin-offer-submit]") as HTMLButtonElement).disabled, true);
  } finally { await second.unmount(); }
});


test("duplicate lookup unavailable never submits; explicit retry can recover", async () => {
  let unavailable = true; let creates = 0; let checks = 0;
  const adapter = createAdapter({
    findActiveOffer: async () => { checks++; if (unavailable) throw Error("transport"); return null; },
    createDraft: async () => { creates++; return { ok: true, offerId: "offer-recovered" }; },
  });
  const tree = await mount(createElement(OfferWorkspace, { adapter }));
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  await click(q(tree.container, "[data-testid=offer-seller-picker-toggle]"));
  await waitFor(() => qq(tree.container, "[data-testid=offer-seller-dialog-option]").length === 1);
  await click(q(tree.container, "[data-testid=offer-seller-dialog-option]"));
  await click(q(tree.container, "[data-testid=offer-product-picker-toggle]"));
  await waitFor(() => qq(tree.container, "[data-testid=offer-product-dialog-option]").length === 3);
  await click(qq(tree.container, "[data-testid=offer-product-dialog-option]")[1]!);
  const submit = q(tree.container, "[data-testid=admin-offer-submit]") as HTMLButtonElement;
  await waitFor(() => checks >= 1 && !submit.disabled && /ذخیره پیش/.test(submit.textContent ?? ""));
  await click(submit);
  assert.equal(creates, 0);
  assert.match(q(tree.container, "[data-testid=offer-message-error]").textContent ?? "", /بررسی آفر موجود/);
  unavailable = false;
  await click(q(tree.container, "[data-testid=offer-message-dismiss]"));
  await click(submit);
  await waitFor(() => checks >= 2 && !submit.disabled && /ذخیره پیش/.test(submit.textContent ?? ""));
  assert.equal(creates, 0);
  await click(submit);
  assert.equal(creates, 1);
  await tree.unmount();
});

test("new offer stages three independent currency amounts before one save", async () => {
  const calls: unknown[] = [];
  const adapter = createAdapter({ loadCurrencies: async () => ["IRR", "USD", "EUR"].map(code => ({ code, englishName: code, nativeName: code, decimalPlaces: code === "IRR" ? 0 : 2 })),
    createAndSaveDraft: async input => { calls.push(input.prices); return { ok: true, offerId: "new-multi" }; } });
  const tree = await mount(createElement(OfferWorkspace, { adapter }));
  const { click, setSelectValue: select } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  try {
    await click(q(tree.container, "[data-testid=offer-seller-picker-toggle]"));
    await waitFor(() => qq(tree.container, "[data-testid=offer-seller-dialog-option]").length === 1);
    await click(q(tree.container, "[data-testid=offer-seller-dialog-option]"));
    await click(q(tree.container, "[data-testid=offer-product-picker-toggle]"));
    await waitFor(() => qq(tree.container, "[data-testid=offer-product-dialog-option]").length === 3);
    await click(qq(tree.container, "[data-testid=offer-product-dialog-option]")[1]!);
    await click(q(tree.container, "[data-testid=offer-tab-button-pricing]"));
    for (const [code, amount] of [["IRR", "100000"], ["USD", "13.25"], ["EUR", "20.5"]]) {
      await select(q(tree.container, "[data-testid=offer-price-currency-select]"), code!);
      await setInputValue(q(tree.container, "[data-testid=offer-price-input]"), amount!);
    }
    assert.equal(qq(tree.container, "[data-testid=offer-price-row]").length, 3);
    await click(q(tree.container, '[data-testid=offer-price-remove][data-currency="USD"]'));
    assert.equal(qq(tree.container, "[data-testid=offer-price-row]").length, 2);
    await select(q(tree.container, "[data-testid=offer-price-currency-select]"), "USD"); await setInputValue(q(tree.container, "[data-testid=offer-price-input]"), "13.25");
    await select(q(tree.container, "[data-testid=offer-price-currency-select]"), "IRR");
    assert.equal(normalizeDigits((q(tree.container, "[data-testid=offer-price-input]") as HTMLInputElement).value).replace(/[٬,]/g, ""), "100000");
    await click(q(tree.container, "[data-testid=admin-offer-submit]"));
    assert.deepEqual(calls, [[{currency:"IRR",amount:100000},{currency:"EUR",amount:20.5},{currency:"USD",amount:13.25}]]);
  } finally { await tree.unmount(); }
});

test("seller View never mounts edit extras and renders reservation as text in all seven tabs", async () => {
  const { click } = await import("../../../features/order-carrier-execution/test-dom-harness.ts");
  const { adapter, calls } = editAdapter({ role: "seller" });
  const field = { overrideValue: null, effectiveValue: 12, source: "platform", overridden: false, sourceLabelFa: "پلتفرم", sourceLabelEn: "Platform", labelFa: "مهلت رزرو", labelEn: "Hold", helperFa: "", helperEn: "" };
  const policy: ReservationPolicyEditorView = { scope: "offer", scopeId: "offer-1", initialHold: field, retryHold: field, maxCycles: { ...field, effectiveValue: 3 }, canEdit: false, sellerCanMutate: false, flashSaleStricter: false, longHoldWarning: false, inheritLabelFa: "", inheritLabelEn: "", multiLineHelpFa: "", multiLineHelpEn: "", flashSaleHelpFa: "", flashSaleHelpEn: "", stricterNoteFa: "", stricterNoteEn: "", longHoldNoteFa: "", longHoldNoteEn: "" };
  let editExtraCalls = 0;
  const tree = await mount(createElement(OfferWorkspace, {
    adapter, readOnly: true,
    renderExtras: () => { editExtraCalls++; return createElement("input", { "data-testid": "unsafe-edit-extra" }); },
    renderReadOnlyExtras: tab => tab === "conditions" ? createElement(ReservationPolicyReadOnly, { view: policy, locale: "fa", formatNumber: n => n.toLocaleString("fa-IR") }) : null,
  }));
  try {
    await waitFor(() => Boolean(tree.container.querySelector("[data-testid=offer-seller-sku]")));
    for (const tab of ["identity", "pricing", "discounts", "inventory", "shipping", "conditions", "history"]) {
      await click(q(tree.container, `[data-testid=offer-tab-button-${tab}]`));
      const pane = q(tree.container, `[data-testid=offer-tab-panel-${tab}]`);
      assert.equal(pane.querySelector("input,select,textarea,[contenteditable=true],[role=combobox]"), null);
      assert.equal(tree.container.querySelector("[data-offer-save],[data-testid=offer-save],[data-testid=offer-save-retry]"), null);
      if (tab === "conditions") assert.match(q(pane, "[data-testid=reservation-policy-effective-initial]").textContent ?? "", /۱۲/);
    }
    assert.equal(editExtraCalls, 0);
    assert.equal(calls.commercial + calls.price + calls.inventory + calls.fulfillment, 0);
  } finally { await tree.unmount(); }
});
