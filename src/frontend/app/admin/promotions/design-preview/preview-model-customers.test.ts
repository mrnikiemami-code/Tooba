import { promotionCustomerMessagesFor, customerTargetText } from "../../../../lib/i18n/promotion-customer-messages.ts";
import { parseRegistryLanguages, resolveRegistryLanguage } from "../../../../lib/i18n/registry-locale-model.ts";
import assert from "node:assert/strict";
import test from "node:test";
import {
  previewCloneCustomerTarget,
  previewCustomerTargetIssue,
  previewCustomerTargetMatches,
  previewCustomerConditionSelectedCount,
  previewCustomerConditionHasCriteria,
  previewEmptyCustomerTarget,
  previewSelectedCustomers,
  type PreviewCustomerCondition,
  type PreviewCustomerTarget,
} from "./preview-model-customers.ts";

function rule(field: string, operator: string, value: unknown) {
  return { field, operator, value, id: `${field}-${operator}` };
}

function condition(rules: PreviewCustomerCondition["rules"], combinator: "and" | "or" = "and", not = false): PreviewCustomerCondition {
  return { id: "test", combinator, not, rules } as PreviewCustomerCondition;
}

function target(include: PreviewCustomerCondition, exclude: PreviewCustomerCondition, mode: "all" | "selected" = "selected"): PreviewCustomerTarget {
  return { mode, include, exclude };
}

const empty = condition([]);
const facts = { customerPartyId: "customer-1", membershipTier: "gold", customerGroups: ["wholesale"] };

test("selected target with no conditions is not implicitly all customers", () => {
  const selected = target(empty, empty);
  assert.equal(previewCustomerTargetMatches(selected, facts), false);
  assert.equal(previewCustomerTargetIssue(selected), "customer-target-requires-selection");
  assert.equal(previewCustomerTargetMatches({ ...selected, mode: "all" }, facts), true);
});

test("membership levels and customer groups combine with AND/OR/NOT and multiple values", () => {
  const include = condition([
    rule("membershipTier", "in", ["silver", "gold"]),
    condition([rule("customerSegment", "in", ["retail"]), rule("customerSegment", "in", ["wholesale"])], "or"),
    condition([rule("customerSegment", "in", ["blocked"])], "and", true),
  ]);
  assert.equal(previewCustomerTargetMatches(target(include, empty), facts), true);
  assert.equal(previewCustomerTargetMatches(target(include, empty), { ...facts, membershipTier: "bronze" }), false);
  assert.equal(previewCustomerTargetMatches(target(include, empty), { ...facts, customerGroups: ["retail", "blocked"] }), false);
});

test("direct customer selection accepts stable objects and explicit exclusions win", () => {
  const include = condition([rule("customerPartyId", "in", [{ id: "customer-1", label: "مشتری یک" }, { id: "customer-2", label: "مشتری دو" }])]);
  const exclude = condition([rule("customerPartyId", "in", [{ id: "customer-1", label: "مشتری یک" }])]);
  assert.equal(previewCustomerTargetMatches(target(include, exclude), facts), false);
  assert.equal(previewCustomerTargetMatches(target(include, empty), { ...facts, customerPartyId: "customer-2" }), true);
});

test("exclusions take precedence even in all-customers mode", () => {
  const exclude = condition([rule("customerSegment", "in", ["vip"])]);
  assert.equal(previewCustomerTargetMatches(target(empty, exclude, "all"), { ...facts, customerGroups: ["vip"] }), false);
  assert.equal(previewCustomerTargetMatches(target(empty, exclude, "all"), facts), true);
});

test("selected customer rows derive from direct selection without duplicate tags", () => {
  const rowA = { id: "customer-1", displayName: "مشتری یک", contact: "0912", orderCount: 2, lastActivityAt: null, status: "Active" };
  const rowB = { id: "customer-2", displayName: "مشتری دو", contact: "0913", orderCount: 1, lastActivityAt: null, status: "Active" };
  const include = condition([
    rule("customerPartyId", "in", [rowA, rowB]),
    condition([rule("customerPartyId", "in", [rowA])]),
  ]);
  const rows = previewSelectedCustomers(target(include, empty));
  assert.equal(rows.length, 2);
  assert.deepEqual(rows.map((row) => row.displayName), ["مشتری یک", "مشتری دو"]);
  assert.deepEqual(rows.map((row) => row.id), ["customer-1", "customer-2"]);
});

test("not-in never grants an empty selection and clone is independent", () => {
  const include = condition([rule("customerSegment", "notIn", ["vip"])]);
  assert.equal(previewCustomerTargetMatches(target(include, empty), facts), true);
  const original = target(include, empty);
  const copy = previewCloneCustomerTarget(original);
  assert.notEqual(copy, original);
  assert.notEqual(copy.include, original.include);
  assert.deepEqual(copy, original);
  assert.equal(previewCustomerTargetMatches(previewEmptyCustomerTarget(), facts), true);
});

test("customer groups can be selected dynamically and exclusions remain higher priority", () => {
  const include = condition([
    rule("customerSegment", "in", ["retail", "wholesale"]),
  ]);
  const exclude = condition([
    rule("customerSegment", "in", ["wholesale"]),
  ]);
  assert.equal(previewCustomerTargetMatches(target(include, empty), facts), true);
  assert.equal(previewCustomerTargetMatches(target(include, exclude), facts), false);
  assert.equal(
    previewCustomerTargetMatches(target(include, empty), { ...facts, customerGroups: ["retail"] }),
    true,
  );
});


test("server-selection preview metadata never masquerades as customer IDs", () => {
  const marker = {
    kind: "serverSelectionPreview",
    selectionId: "preview-session-1",
    selectedCount: 15000,
    query: { page: 1, pageSize: 20, sorts: [], filters: {} },
  };
  const include = condition([rule("customerPartyId", "in", [marker])]);
  assert.equal(previewCustomerTargetMatches(target(include, empty), facts), false);
  assert.deepEqual(previewSelectedCustomers(target(include, empty)), []);
  assert.equal(previewCustomerConditionSelectedCount(include), 15000);
  assert.equal(previewCustomerConditionHasCriteria(include), true);
});

test("an authored incomplete exclusion warns but contributes zero selected customers", () => {
  const incomplete = condition([rule("customerPartyId", "in", [])]);
  assert.equal(previewCustomerConditionHasCriteria(incomplete), true);
  assert.equal(previewCustomerConditionSelectedCount(incomplete), 0);
});


test("third registered locale preserves registry culture direction and calendar while missing messages fall back", () => {
  const registry = parseRegistryLanguages([{ isActive: true, code: "ar-SA", urlPrefix: "ar", culture: "ar-SA", direction: "rtl", calendarDisplay: "gregorian", isDefault: true }]);
  const active = resolveRegistryLanguage(registry, "ar")!;
  assert.equal(active.culture, "ar-SA");
  assert.equal(active.direction, "rtl");
  assert.equal(active.calendar, "gregorian");
  const copy = promotionCustomerMessagesFor(active.culture);
  assert.equal(copy.customerTargetTitle, promotionCustomerMessagesFor("en-US").customerTargetTitle);
  assert.equal(customerTargetText(copy.valueCustomersMatchTheFilters, new Intl.NumberFormat(active.culture).format(15000)), new Intl.NumberFormat(active.culture).format(15000) + " customers match the filters");
});
