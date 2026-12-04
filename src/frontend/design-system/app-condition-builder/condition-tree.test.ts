import assert from "node:assert/strict";
import test from "node:test";
import {
  appConditionTreeAddChild,
  appConditionTreeCount,
  appConditionTreeDepth,
  appConditionTreeRemoveNode,
  appConditionTreeSetOperator,
  appConditionTreeToggleNot,
} from "./condition-tree.ts";
import type { AppConditionTreeCondition, AppConditionTreeGroup } from "./condition-types.ts";

type Value = { id: string; label: string };
const condition = (id: string): AppConditionTreeCondition<Value> => ({
  kind: "condition",
  id,
  value: { id, label: id },
});
const group = (
  id: string,
  operator: "all" | "any" | "not" = "all",
  children: AppConditionTreeGroup<Value>["children"] = [],
): AppConditionTreeGroup<Value> => ({ kind: "group", id, operator, children });

test("NOT wraps multiple siblings and removing NOT restores the previous operator", () => {
  const root = group("root", "any", [condition("a"), condition("b")]);
  const inverted = appConditionTreeToggleNot(root, true, () => "inner");
  assert.equal(inverted.operator, "not");
  assert.equal(inverted.children.length, 1);
  assert.equal(inverted.children[0]?.kind, "group");
  if (inverted.children[0]?.kind !== "group") return;
  assert.equal(inverted.children[0].operator, "any");
  assert.deepEqual(inverted.children[0].children.map((node) => node.id), ["a", "b"]);

  const restored = appConditionTreeToggleNot(inverted, false, () => "unused");
  assert.equal(restored.operator, "any");
  assert.deepEqual(restored.children.map((node) => node.id), ["a", "b"]);
});

test("NOT around one condition does not create an unnecessary nested set", () => {
  const root = group("root", "all", [condition("a")]);
  const inverted = appConditionTreeToggleNot(root, true, () => "unused");
  assert.equal(inverted.operator, "not");
  assert.deepEqual(inverted.children.map((node) => node.id), ["a"]);
});

test("changing a NOT set operator unwraps its prior all/any set", () => {
  const root = group("root", "not", [group("inner", "any", [condition("a"), condition("b")])]);
  const changed = appConditionTreeSetOperator(root, "all");
  assert.equal(changed.operator, "all");
  assert.deepEqual(changed.children.map((node) => node.id), ["a", "b"]);
});

test("nested add and remove preserve the root and count the visible tree", () => {
  const root = group("root", "all", [group("nested", "all", [condition("a")])]);
  const added = appConditionTreeAddChild(root, "nested", condition("b"));
  assert.equal(appConditionTreeCount(added), 4);
  assert.equal(appConditionTreeDepth(added), 3);

  const removed = appConditionTreeRemoveNode(added, "nested");
  assert.equal(removed.id, "root");
  assert.equal(removed.children.length, 0);
  assert.equal(appConditionTreeCount(removed), 1);
});

test("NOT groups cannot receive a second direct child", () => {
  const root = group("root", "not", [condition("a")]);
  const unchanged = appConditionTreeAddChild(root, "root", condition("b"));
  assert.deepEqual(unchanged, root);
});

test("NOT on an empty set retains the previous all/any operator", () => {
  const root = group("root", "any", []);
  const inverted = appConditionTreeToggleNot(root, true, () => "inner");
  assert.equal(inverted.operator, "not");
  assert.equal(inverted.children[0]?.kind, "group");
  if (inverted.children[0]?.kind !== "group") return;
  assert.equal(inverted.children[0].operator, "any");
  const restored = appConditionTreeToggleNot(inverted, false, () => "unused");
  assert.equal(restored.operator, "any");
  assert.equal(restored.children.length, 0);
});
