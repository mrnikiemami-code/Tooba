import "../../features/order-carrier-execution/install-jsdom-globals.ts";
import assert from "node:assert/strict";
import { createElement } from "react";
import test from "node:test";
import { ensureDom, mount, q, qq } from "../../features/order-carrier-execution/test-dom-harness.ts";
import { AppConditionBuilder, type AppConditionBuilderLabels } from "./AppConditionBuilder.tsx";
import type { AppConditionTreeGroup } from "./condition-types.ts";

type Value = { field: string };
const labels: AppConditionBuilderLabels = {
  all: "All", allShort: "All", any: "Any", anyShort: "Any", not: "Not", notToggle: "Invert",
  condition: "Condition", addGroup: "Add set", removeGroup: "Remove set", removeCondition: "Remove condition",
  emptyGroupTitle: "Empty", emptyGroupHint: "Add one", connectorAll: "and", connectorAny: "or",
  limitReached: "Limit", itemCount: (count) => `${count} items`,
};
const value: AppConditionTreeGroup<Value> = {
  kind: "group", id: "g", operator: "all",
  children: [{ kind: "condition", id: "c1", value: { field: "orders" } }],
};


ensureDom();

test("existing cards lock their type: fixed header title, one operator, no type selector", async () => {
  const tree = await mount(createElement(AppConditionBuilder<Value>, {
    value, onChange: () => undefined, testId: "t", labels, createGroupId: () => "g2",
    renderConditionLabel: (item) => item.field,
    renderConditionOperator: () => createElement("button", { type: "button", "data-testid": "op" }, "operator"),
    renderConditionEditor: ({ typeLocked }) => createElement("output", { "data-testid": "editor-locked" }, String(typeLocked)),
    renderAddCondition: ({ onAdd }) => createElement("button", { type: "button", "data-testid": "add", onClick: () => onAdd({ kind: "condition", id: "c2", value: { field: "brand" } }) }, "add"),
  }));
  try {
    const card = q(tree.container, '[data-testid="t-condition-c1"]');
    assert.equal(card.getAttribute("data-condition-type-locked"), "");
    const header = q(card, "[data-condition-header]");
    assert.equal(qq(header, "[data-condition-operator] [data-testid=\"op\"]").length, 1);
    assert.equal(q(header, "[data-condition-operator] [data-testid=\"op\"]").textContent, "operator");
    assert.equal(q(tree.container, '[data-testid="editor-locked"]').textContent, "true");
    assert.equal(card.querySelectorAll("select").length, 0, "existing card must not expose a type/field select");
    assert.ok([...header.querySelectorAll("span")].some((span) => span.textContent === "orders"));
  } finally { await tree.unmount(); }
});
