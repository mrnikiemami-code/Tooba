import "../../../../features/order-carrier-execution/install-jsdom-globals.ts";
import assert from "node:assert/strict";
import { createElement, useState } from "react";
import test from "node:test";
import { act } from "react-dom/test-utils";
import {
  click,
  ensureDom,
  flush,
  mount,
  q,
  qq,
  setInputValue,
  waitFor,
} from "../../../../features/order-carrier-execution/test-dom-harness.ts";
import { AppMultiSelect, type AppMultiSelectServerProps } from "../../../../design-system";
import { renderToStaticMarkup } from "react-dom/server";

const OPTIONS = [
  { value: "bronze", label: "Bronze" },
  { value: "silver", label: "Silver" },
  { value: "gold", label: "Gold" },
  { value: "diamond", label: "Diamond" },
  { value: "platinum", label: "Platinum" },
  { value: "copper", label: "Copper" },
] as const;

function MultiSelectFixture() {
  const [value, setValue] = useState<string[]>(["bronze", "silver", "gold", "diamond", "platinum"]);
  return createElement(
    "div",
    { dir: "rtl" },
    createElement("output", { "data-testid": "selected-ids" }, value.join(",")),
    createElement(AppMultiSelect, {
      options: OPTIONS,
      value,
      onChange: setValue,
      label: "Membership levels",
      placeholder: "Choose levels",
      searchLabel: "Search levels",
      emptyLabel: "No matching levels",
      selectedCountLabel: (count) => `${count} selected`,
      filterLabels: { all: "All items", selected: "Selected" },
      bulkLabels: { selectAll: "Select all", deselectAll: "Deselect all", selectVisible: "Select displayed", deselectVisible: "Deselect displayed" },
      testId: "shared-membership-select",
    }),
  );
}

ensureDom();

test("shared AppMultiSelect keeps selection bounded, searchable and vertical", async () => {
  const tree = await mount(createElement(MultiSelectFixture));
  try {
    const trigger = q(tree.container, '[data-testid="shared-membership-select"]');
    assert.equal(trigger.textContent, "5 selected");
    assert.match(trigger.className, /\bh-11\b/);
    assert.equal(tree.container.querySelector('[data-testid="shared-membership-select-selected-summary"]'), null);
    assert.equal(trigger.parentElement?.children.length, 1);
    await click(trigger);
    const dropdown = q(tree.container, '[data-testid="shared-membership-select-dropdown"]');
    const optionList = q(dropdown, '[data-testid="shared-membership-select-options"]');
    assert.match(optionList.className, /max-h-60/);
    assert.match(optionList.className, /overflow-y-auto/);
    assert.equal(qq(optionList, "label").length, OPTIONS.length);
    assert.ok(qq(optionList, "label").every((row) => row.className.includes("min-h-11") && row.className.includes("w-full")));

    const search = q(dropdown, '[data-testid="shared-membership-select-search"]');
    await setInputValue(search, "Platinum");
    const platinum = qq(optionList, "label");
    assert.equal(platinum.length, 1);
    assert.equal((q(platinum[0]!, 'input[type="checkbox"]') as HTMLInputElement).checked, true);

    await setInputValue(search, "Copper");
    const copper = qq(optionList, "label");
    assert.equal(copper.length, 1);
    const copperCheckbox = q(copper[0]!, 'input[type="checkbox"]') as HTMLInputElement;
    assert.equal(copperCheckbox.checked, false);
    await click(copperCheckbox);

    const selectedIds = q(tree.container, '[data-testid="selected-ids"]').textContent ?? "";
    assert.deepEqual(selectedIds.split(","), ["bronze", "silver", "gold", "diamond", "platinum", "copper"]);
    assert.equal(trigger.textContent, "6 selected");
    assert.equal(trigger.parentElement?.children.length, 2);
    assert.equal(dropdown.parentElement, trigger.parentElement);
    assert.match(dropdown.className, /top-full/);
    assert.equal(tree.container.querySelector('[data-testid="shared-membership-select-selected-summary"]'), null);
    await setInputValue(search, "");
    await click(q(dropdown, '[data-testid="shared-membership-select-filter-selected"]'));
    assert.equal(qq(optionList, "label").length, 6);
    await click(q(qq(optionList, "label")[0]!, 'input[type="checkbox"]'));
    assert.equal(trigger.textContent, "5 selected");
    assert.equal(qq(optionList, "label").length, 5);
    await click(q(dropdown, '[data-testid="shared-membership-select-filter-all"]'));
    assert.equal(qq(optionList, "label").length, 6);
    assert.equal((q(qq(optionList, "label")[0]!, 'input[type="checkbox"]') as HTMLInputElement).checked, false);
  } finally {
    await tree.unmount();
  }
});

test("shared AppMultiSelect closes with Escape and outside pointer interaction", async () => {
  const tree = await mount(createElement(MultiSelectFixture));
  try {
    const trigger = q(tree.container, '[data-testid="shared-membership-select"]');
    await click(trigger);
    assert.ok(tree.container.querySelector('[data-testid="shared-membership-select-dropdown"]'));

    await act(async () => {
      document.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape", bubbles: true }));
    });
    await flush();
    assert.equal(tree.container.querySelector('[data-testid="shared-membership-select-dropdown"]'), null);
    assert.equal(document.activeElement, trigger);

    await click(trigger);
    assert.ok(tree.container.querySelector('[data-testid="shared-membership-select-dropdown"]'));
    await act(async () => {
      document.body.dispatchEvent(new Event("pointerdown", { bubbles: true }));
    });
    await flush();
    assert.equal(tree.container.querySelector('[data-testid="shared-membership-select-dropdown"]'), null);
  } finally {
    await tree.unmount();
  }
});

test("shared AppMultiSelect server mode renders 15,000 selections as a count, not IDs or options", () => {
  let calls = 0;
  const unavailable = async (): Promise<never> => { calls++; throw new Error("unexpected closed-dialog request"); };
  const props: AppMultiSelectServerProps<{ id: string }> = {
    mode: "server",
    value: { selectionId: "durable-selection-15000", selectedCount: 15000 },
    onChange: () => { throw new Error("unexpected change"); },
    label: "Customers",
    selectedCountLabel: (count) => `${count} selected`,
    formatCount: String,
    testId: "large-select",
    dialog: {
      columns: [], queryAdapter: unavailable, gridId: "test.large", testId: "large-dialog",
      allLabel: "All", selectedLabel: "Selected", confirmLabel: "Confirm", cancelLabel: "Cancel",
      emptyLabel: "Empty",
      serverSelection: {
        adapter: {
          begin: unavailable, readSelectedPage: unavailable, probe: unavailable,
          applyDelta: unavailable, selectAllMatching: unavailable, clear: unavailable,
          commit: unavailable, cancel: unavailable,
        },
        labels: {
          selectAllMatchingLabel: "Select all", resultCountLabel: String,
          description: String, confirmationTitle: "Confirm all", confirmationDescription: String,
          confirmLabel: "Confirm", cancelLabel: "Cancel", processingLabel: "Working",
          completedLabel: String, clearLabel: "Clear", errorLabel: "Error", sessionErrorLabel: "Session error",
        },
      },
    },
  };
  const html = renderToStaticMarkup(createElement(AppMultiSelect<{ id: string }>, props));
  assert.match(html, /15000 selected/);
  assert.equal((html.match(/15000/g) ?? []).length, 1, "count appears once");
  assert.match(html, /aria-haspopup="dialog"/);
  assert.doesNotMatch(html, /durable-selection-15000|type="checkbox"|selected-summary/);
  assert.equal(calls, 0);
});


test("local AppMultiSelect bulk action keeps the popup open and respects search and selected scope", async () => {
  const tree = await mount(createElement(MultiSelectFixture));
  try {
    const trigger = q(tree.container, '[data-testid="shared-membership-select"]');
    await click(trigger);
    const dropdown = q(tree.container, '[data-testid="shared-membership-select-dropdown"]');
    const bulk = q(dropdown, '[data-testid="shared-membership-select-bulk-toggle"]') as HTMLButtonElement;
    const search = q(dropdown, '[data-testid="shared-membership-select-search"]');
    assert.equal(bulk.textContent, "Select all");
    await click(bulk);
    assert.equal(trigger.textContent, "6 selected");
    assert.equal(bulk.textContent, "Deselect all");
    await setInputValue(search, "Gold");
    assert.equal(bulk.textContent, "Deselect displayed");
    await click(bulk);
    assert.equal(trigger.textContent, "5 selected");
    assert.equal(bulk.textContent, "Select displayed");
    await click(bulk);
    assert.equal(trigger.textContent, "6 selected");
    await setInputValue(search, "no-match");
    assert.equal(bulk.disabled, true);
    await setInputValue(search, "");
    await click(q(dropdown, '[data-testid="shared-membership-select-filter-selected"]'));
    assert.equal(bulk.textContent, "Deselect displayed");
    await click(bulk);
    assert.equal(trigger.textContent, "Choose levels");
    assert.equal(bulk.disabled, true);
    assert.equal(trigger.parentElement?.children.length, 2);
    assert.equal(q(tree.container, '[data-testid="selected-ids"]').textContent, "");
    await click(q(dropdown, '[data-testid="shared-membership-select-filter-all"]'));
    await click(bulk);
    assert.equal(trigger.textContent, "6 selected");
  } finally {
    await tree.unmount();
  }
});


test("server AppMultiSelect waits for begin, previews before staging, and awaits cancellation", async () => {
  const events: string[] = [];
  type Snapshot = import("../../../../design-system").AppGridServerSelectionSnapshot;
  let resolveBegin!: (value: Snapshot) => void;
  let resolveCancel!: () => void;
  const initial: Snapshot = { selectionId: "session-one", revision: 1, selectedCount: 0, state: "editing" };
  let committedCalls = 0;
  const props: AppMultiSelectServerProps<{ id: string }> = {
    mode: "server", value: null, onChange: () => { committedCalls++; },
    label: "Customers", selectedCountLabel: String, testId: "s07-select",
    dialog: {
      columns: [{ id: "name", header: "Customer", accessor: row => row.id, width: 180, minWidth: 90 }],
      queryAdapter: async () => { events.push("page"); return { rows: [{ id: "one" }], total: 15000 }; },
      gridId: "s07-test", testId: "s07-dialog", allLabel: "All", selectedLabel: "Selected",
      confirmLabel: "Save", cancelLabel: "Cancel", emptyLabel: "Empty",
      serverSelection: {
        adapter: {
          begin: () => { events.push("begin"); return new Promise(resolve => { resolveBegin = resolve; }); },
          readSelectedPage: async () => ({ rows: [], total: 14999 }),
          probe: async () => [],
          previewMatching: async () => { events.push("preview"); return 14999; },
          applyDelta: async () => { throw new Error("unexpected delta"); },
          selectAllMatching: async (_id, revision) => {
            assert.equal(revision, 1);
            events.push("stage");
            return { ...initial, revision: 2, selectedCount: 14999 };
          },
          clear: async () => { throw new Error("unexpected clear"); },
          commit: async () => { throw new Error("unexpected commit"); },
          cancel: (_id, revision) => {
            assert.equal(revision, 2); events.push("cancel");
            return new Promise(resolve => { resolveCancel = resolve; });
          },
        },
        labels: {
          selectAllMatchingLabel: "Select all", resultCountLabel: String, description: String,
          confirmationTitle: "Confirm matching", confirmationDescription: n => String(n),
          confirmLabel: "Stage", cancelLabel: "Back", processingLabel: "Working",
          completedLabel: String, clearLabel: "Clear", errorLabel: "Error", sessionErrorLabel: "Session error",
          retryLabel: "Retry",
        },
      },
    },
  };
  const tree = await mount(createElement(AppMultiSelect<{ id: string }>, props));
  try {
    assert.deepEqual(events, []);
    await click(q(tree.container, '[data-testid="s07-select"]'));
    assert.deepEqual(events, ["begin"]);
    await act(async () => { resolveBegin(initial); });
    const bulk = () => q(tree.container, '[data-testid="s07-dialog-server-select-all-matching"]') as HTMLButtonElement;
    await waitFor(() => !bulk().disabled);
    await click(bulk());
    const section = q(tree.container, '[data-testid="s07-dialog-server-all-matching-confirmation"]');
    assert.match(section.textContent ?? "", /14999/);
    assert.equal(events.filter(event => event === "stage").length, 0);
    await click(qq(section, "button")[1]!);
    assert.equal(events.filter(event => event === "preview").length, 1);
    assert.equal(events.filter(event => event === "stage").length, 1);
    await waitFor(() => q(tree.container, '[data-testid="s07-dialog-count"]').textContent?.includes("14,999")
      || q(tree.container, '[data-testid="s07-dialog-count"]').textContent?.includes("۱۴٬۹۹۹") || false);
    await click(q(tree.container, '[data-testid="s07-dialog-cancel"]'));
    assert.equal(q(tree.container, '[data-testid="s07-select"]').getAttribute("aria-expanded"), "true");
    assert.equal(events.filter(event => event === "cancel").length, 1);
    await act(async () => { resolveCancel(); });
    assert.equal(q(tree.container, '[data-testid="s07-select"]').getAttribute("aria-expanded"), "false");
    assert.equal(committedCalls, 0);
  } finally {
    await tree.unmount();
  }
});
