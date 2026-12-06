import assert from "node:assert/strict";
import test from "node:test";
import {
  filterAppMultiSelectOptions,
  localBulkSelection,
  applyLocalBulkSelection,
  summarizeAppMultiSelectSelection,
  type AppMultiSelectOption,
} from "./model.ts";

const options: AppMultiSelectOption[] = [
  { value: "bronze", label: "Bronze", searchText: "برنز" },
  { value: "silver", label: "Silver", searchText: "نقره‌ای" },
  { value: "gold", label: "Gold", searchText: "طلایی" },
  { value: "diamond", label: "Diamond", searchText: "الماسی" },
  { value: "disabled", label: "Disabled", disabled: true },
];

test("search matches labels and caller-supplied search text without case sensitivity", () => {
  assert.deepEqual(filterAppMultiSelectOptions(options, "SIL"), [options[1]]);
  assert.deepEqual(filterAppMultiSelectOptions(options, "نقره"), [options[1]]);
  assert.deepEqual(filterAppMultiSelectOptions(options, "  "), options);
});

test("selection summary is vertical and bounded to the requested number of labels", () => {
  const summary = summarizeAppMultiSelectSelection(
    options,
    ["bronze", "silver", "gold", "diamond", "bronze"],
    3,
  );
  assert.equal(summary.selectedCount, 4);
  assert.deepEqual(summary.visible.map((item) => item.value), ["bronze", "silver", "gold"]);
  assert.equal(summary.hiddenCount, 1);
});

test("unknown selected IDs remain counted instead of being silently discarded", () => {
  const summary = summarizeAppMultiSelectSelection(options, ["bronze", "deleted-id"], 4);
  assert.equal(summary.selectedCount, 2);
  assert.deepEqual(summary.visible, [{ value: "bronze", label: "Bronze" }]);
  assert.equal(summary.hiddenCount, 1);
});

test("preview limit is clamped to a non-negative integer", () => {
  const summary = summarizeAppMultiSelectSelection(options, ["bronze", "silver"], -2);
  assert.equal(summary.visible.length, 0);
  assert.equal(summary.hiddenCount, 2);
});


test("a 15,000-value selection stays bounded to four visible labels", () => {
  const largeOptions = Array.from({ length: 15000 }, (_, index) => ({
    value: `customer-${index + 1}`,
    label: `Customer ${index + 1}`,
  }));
  const selectedIds = largeOptions.map((option) => option.value);
  const summary = summarizeAppMultiSelectSelection(largeOptions, selectedIds, 4);
  assert.equal(summary.selectedCount, 15000);
  assert.equal(summary.visible.length, 4);
  assert.equal(summary.hiddenCount, 14996);
});


test("local bulk selection affects only enabled visible IDs and preserves hidden and unknown selections", () => {
  const visible = [options[0]!, options[1]!, options[4]!, options[0]!];
  const previous = ["gold", "disabled", "unknown", "bronze"];
  const bulk = localBulkSelection(visible, new Set(previous));
  assert.deepEqual(bulk, { eligible: ["bronze", "silver"], allSelected: false });
  const all = applyLocalBulkSelection(previous, bulk.eligible, true);
  assert.deepEqual(all, ["gold", "disabled", "unknown", "bronze", "silver"]);
  assert.equal(localBulkSelection(visible, new Set(all)).allSelected, true);
  assert.deepEqual(applyLocalBulkSelection(all, bulk.eligible, false), ["gold", "disabled", "unknown"]);
  assert.deepEqual(localBulkSelection([options[4]!], new Set(all)), { eligible: [], allSelected: false });
  assert.deepEqual(localBulkSelection([], new Set(all)), { eligible: [], allSelected: false });
});
