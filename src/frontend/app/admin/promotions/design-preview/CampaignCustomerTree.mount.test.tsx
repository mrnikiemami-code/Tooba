import "../../../../features/order-carrier-execution/install-jsdom-globals.ts";
import assert from "node:assert/strict";
import { createElement } from "react";
import test from "node:test";
import { click, ensureDom, mount, q, qq, setSelectValue, waitFor } from "../../../../features/order-carrier-execution/test-dom-harness.ts";
import { CampaignCustomerTreeEditor, type CampaignCustomerTreeEditorProps, type CampaignCustomerTreeDefinition } from "../../../../features/admin-promotions";

const id = (n: number) => "10000000-0000-0000-0000-" + String(n).padStart(12, "0");
const scope = { campaignId: id(1), owner: { kind: "platform" as const } };
const initial: CampaignCustomerTreeDefinition = { mode: "selected", nodes: [
  { id: id(2), parentId: null, side: "include", sortOrder: 0, kind: "group", operator: "all" },
  { id: id(3), parentId: null, side: "exclude", sortOrder: 0, kind: "group", operator: "any" },
  { id: id(4), parentId: id(2), side: "include", sortOrder: 0, kind: "direct_customer", operator: "in" },
  { id: id(5), parentId: id(3), side: "exclude", sortOrder: 0, kind: "direct_customer", operator: "in" },
] };
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status });
function fixture(definition: CampaignCustomerTreeDefinition | null = initial) {
  let revision = 4;
  let conflict = false;
  const calls: { path: string; method: string; body: unknown }[] = [];
  const request: CampaignCustomerTreeEditorProps["request"] = async (path, init) => {
    const method = init.method ?? "GET";
    const body = init.body ? JSON.parse(String(init.body)) : null;
    calls.push({ path, method, body });
    if (path.includes("/customer-audience/references/MembershipLevel")) {
      const row = { id: id(20), kind: 1, code: "GOLD", isActive: true, revision: 1, labels: [] };
      if (method === "GET") return json({ rows: [row], totalCount: 1, page: 1, pageSize: 20 });
      if (method === "POST" && path.endsWith("/resolve")) return json([row]);
    }
    if (path.endsWith("/tree") && method === "GET") return json({ definition, campaignRevision: revision });
    if (path.endsWith("/tree") && method === "PUT") {
      if (conflict || body.expectedCampaignRevision !== revision)
        return json({ errorCode: "promotion.authoring.revision_conflict" }, 409);
      definition = body.definition;
      revision++;
      return json({ definition, campaignRevision: revision });
    }
    if (path.includes("/committed/") && method === "GET") {
      const criterionId = path.split("/").at(-1);
      const node = definition?.nodes.find(n => n.id === criterionId);
      if (!node) return json({ errorCode: "promotion.missing" }, 404);
      const memberCount = criterionId === id(4) ? 15000 : criterionId === id(5) ? 2 : 0;
      return json({ criterionId, side: node.side, campaignRevision: revision,
        setRevision: memberCount ? 2 : 0, memberCount, ...(memberCount ? { selectionSetId: node.side === "include" ? id(6) : id(7) } : {}) });
    }
    throw new Error("unexpected request " + method + " " + path);
  };
  return { calls, request, setConflict: () => { conflict = true; }, getDefinition: () => definition };
}

const testId = (name: string) => '[data-testid="' + name + '"]';
const button = (container: ParentNode, name: string) => q(container, testId(name)) as HTMLButtonElement;
const ready = (container: ParentNode) => waitFor(() => Boolean(container.querySelector(testId("s08-mode-selected"))) && !button(container, "s08-reload").disabled);
const view = (request: CampaignCustomerTreeEditorProps["request"], props: Partial<CampaignCustomerTreeEditorProps> = {}) =>
  createElement(CampaignCustomerTreeEditor, { scope, request, authorityKey: "test-authority", ...props });
ensureDom();

test("S08 loads real references on mount without opening a session or writing and keeps the excluded count independent", async () => {
  const f = fixture();
  const tree = await mount(view(f.request));
  try {
    await ready(tree.container);
    // The shared selection dialog mounts its own hidden tablist. Verify this editor's
    // three direct tabs rather than counting descendants of an unrelated tablist.
    const editor = q(tree.container, testId("s08-customer-tree-editor"));
    const tabs = qq(editor, ':scope > [role="tablist"] > [role="tab"]');
    assert.deepEqual(tabs.map(tab => tab.getAttribute("data-testid")),
      ["s08-mode-all", "s08-mode-selected", "s08-excluded"]);
    assert.equal(button(tree.container, "s08-select-" + id(4)).getAttribute("aria-expanded"), "false");
    assert.equal(button(tree.container, "s08-mode-selected").getAttribute("aria-selected"), "true");
    assert.equal(button(tree.container, "s08-select-" + id(4)).disabled, false);
    assert.match(button(tree.container, "s08-select-" + id(4)).textContent ?? "", /15[,.٬\s]?000|۱۵[,.٬\s]?۰۰۰|١٥[,.٬\s]?٠٠٠/);
    assert.match(q(tree.container, testId("s08-excluded-count")).textContent ?? "", /^[2۲٢]$/);
    assert.deepEqual(f.calls.map(c => c.method), ["GET", "GET", "GET"]);
    await click(button(tree.container, "s08-excluded"));
    assert.equal(tree.container.querySelector(testId("s08-tree-include")), null);
    assert.ok(q(tree.container, testId("s08-tree-exclude")));
    assert.equal(button(tree.container, "s08-select-" + id(5)).disabled, false);
    await click(button(tree.container, "s08-mode-selected"));
    assert.equal(button(tree.container, "s08-save").disabled, true);
    assert.equal(f.calls.length, 3);
  } finally { await tree.unmount(); }
});

test("S08 explicit tree save preserves excluded membership and dirty state across equivalent parent scope renders", async () => {
  const f = fixture();
  const tree = await mount(view(f.request));
  try {
    await ready(tree.container);
    await click(button(tree.container, "s08-mode-all"));
    assert.equal(button(tree.container, "s08-save").disabled, false);
    await tree.rerender(view(f.request, { scope: { ...scope, owner: { kind: "platform" } } }));
    assert.equal(button(tree.container, "s08-mode-all").getAttribute("aria-selected"), "true");
    assert.equal(f.calls.length, 3);
    await click(button(tree.container, "s08-excluded"));
    assert.equal(button(tree.container, "s08-select-" + id(5)).disabled, true);
    await click(button(tree.container, "s08-save"));
    await waitFor(() => !button(tree.container, "s08-reload").disabled && button(tree.container, "s08-save").disabled);
    const writes = f.calls.filter(c => c.method === "PUT");
    assert.equal(writes.length, 1);
    assert.deepEqual(writes[0].body, { expectedCampaignRevision: 4, definition: { ...initial, mode: "all" } });
    assert.equal(f.getDefinition()?.mode, "all");
    assert.equal(button(tree.container, "s08-select-" + id(5)).disabled, false);
    assert.match(q(tree.container, testId("s08-excluded-count")).textContent ?? "", /^[2۲٢]$/);
    assert.equal(f.calls.filter(c => c.method === "GET").length, 6);
  } finally { await tree.unmount(); }
});

test("S08 new criterion requires explicit persistence and exposes owner reference options", async () => {
  const f = fixture(null);
  const tree = await mount(view(f.request));
  try {
    await ready(tree.container);
    await click(button(tree.container, "s08-mode-selected"));
    const add = q(tree.container, testId("s08-add-include")) as HTMLSelectElement;
    assert.equal(add.querySelector<HTMLOptionElement>('option[value="membership_level"]')?.disabled, false);
    assert.equal(add.querySelector<HTMLOptionElement>('option[value="customer_group"]')?.disabled, false);
    await setSelectValue(add, "direct_customer");
    assert.equal(qq(tree.container, '[data-testid^="s08-select-"]').length, 0);
    assert.equal(f.calls.length, 1);
    await click(button(tree.container, "s08-save"));
    await waitFor(() => !button(tree.container, "s08-reload").disabled && button(tree.container, "s08-save").disabled);
    const criterion = f.getDefinition()?.nodes.find(n => n.kind === "direct_customer");
    assert.ok(criterion);
    assert.match(criterion.id, /^[0-9a-f-]{36}$/);
    assert.equal(button(tree.container, "s08-select-" + criterion.id).disabled, false);
    assert.equal(f.calls.filter(c => c.method === "PUT").length, 1);
  } finally { await tree.unmount(); }
});

test("S08 typed membership selection uses owner ID, explicit save and independent reopen", async () => {
  const f = fixture(null);
  const tree = await mount(view(f.request));
  try {
    await ready(tree.container);
    await click(button(tree.container, "s08-mode-selected"));
    await setSelectValue(q(tree.container, testId("s08-add-include")) as HTMLSelectElement, "membership_level");
    await waitFor(() => Boolean(tree.container.querySelector(testId("s08-audience-small"))));
    await click(button(tree.container, "s08-audience-small"));
    await click(button(tree.container, "s08-audience-small-bulk-toggle"));
    await click(button(tree.container, "s08-audience-confirm"));
    assert.equal(f.calls.filter(c => c.method === "PUT").length, 0);
    await click(button(tree.container, "s08-save"));
    await waitFor(() => !button(tree.container, "s08-reload").disabled && button(tree.container, "s08-save").disabled);
    assert.equal(f.getDefinition()?.nodes.find(n => n.kind === "membership_level")?.id, id(20));
    await click(button(tree.container, "s08-reload"));
    await ready(tree.container);
    await waitFor(() => tree.container.textContent?.includes("GOLD") === true);
    assert.equal(f.calls.filter(c => c.method === "PUT").length, 1);
    assert.ok(f.calls.some(c => c.path.includes("/references/MembershipLevel?")));
  } finally { await tree.unmount(); }
});

test("S08 stale save is not replayed or silently rebased; readonly is GET-only", async () => {
  const f = fixture();
  const tree = await mount(view(f.request));
  try {
    await ready(tree.container);
    f.setConflict();
    await click(button(tree.container, "s08-mode-all"));
    await click(button(tree.container, "s08-save"));
    await waitFor(() => Boolean(tree.container.querySelector('[role="alert"]')) && !button(tree.container, "s08-reload").disabled);
    assert.equal(button(tree.container, "s08-save").disabled, true);
    assert.equal(f.calls.filter(c => c.method === "PUT").length, 1);
    assert.equal(f.getDefinition()?.mode, "selected");
  } finally { await tree.unmount(); }
  const ro = fixture();
  const readonly = await mount(view(ro.request, { readOnly: true }));
  try {
    await ready(readonly.container);
    assert.equal(readonly.container.querySelector(testId("s08-save")), null);
    assert.equal(button(readonly.container, "s08-mode-all").disabled, true);
    assert.equal(button(readonly.container, "s08-select-" + id(4)).disabled, true);
    await click(button(readonly.container, "s08-excluded"));
    assert.equal(button(readonly.container, "s08-select-" + id(5)).disabled, true);
    assert.ok(ro.calls.every(c => c.method === "GET"));
  } finally { await readonly.unmount(); }
});

test("S08 new authority cannot display a late snapshot from the old owner", async () => {
  let release!: (response: Response) => void;
  const oldRequest: CampaignCustomerTreeEditorProps["request"] = () => new Promise(resolve => { release = resolve; });
  const tree = await mount(view(oldRequest));
  const next = fixture(null);
  try {
    assert.equal(tree.container.querySelector(testId("s08-mode-selected")), null);
    await tree.rerender(view(next.request, { scope: { campaignId: id(9), owner: { kind: "platform" } }, authorityKey: "new-owner" }));
    await ready(tree.container);
    release(json({ definition: initial, campaignRevision: 4 }));
    await waitFor(() => button(tree.container, "s08-mode-all").getAttribute("aria-selected") === "true");
    assert.equal(tree.container.querySelector(testId("s08-select-" + id(4))), null);
    assert.ok(next.calls.every(c => c.path.includes(id(9))));
  } finally { await tree.unmount(); }
});
