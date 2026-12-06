import assert from "node:assert/strict";
import test from "node:test";
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { dirname, join } from "node:path";

const dir = dirname(fileURLToPath(import.meta.url));

test("selection column label only in column manager not grid header", () => {
  const labels = readFileSync(join(dir, "column-labels.ts"), "utf8");
  const grid = readFileSync(join(dir, "AppDataGrid.tsx"), "utf8");
  assert.match(labels, /ag-Grid-SelectionColumn/);
  assert.match(labels, /انتخاب/);
  assert.match(labels, /Selection/);
  assert.match(grid, /selectionColumnDef=\{\s*capabilities\.rowSelection/);
});

test("column manager uses drag handle and no arrow reorder controls", () => {
  const drawer = readFileSync(join(dir, "ColumnManagerDrawer.tsx"), "utf8");
  const grid = readFileSync(join(dir, "AppDataGrid.tsx"), "utf8");
  assert.match(drawer, /data-column-drag-handle/);
  assert.doesNotMatch(drawer, /↑/);
  assert.doesNotMatch(drawer, /↓/);
  assert.doesNotMatch(grid, /moveColumnUp/);
  assert.match(grid, /selectionColumnDef/);
  assert.match(grid, /refreshColumnManagerState/);
  assert.match(grid, /onColumnVisible/);
});

test("standard pagination preserves all page sizes including 20 and 1000; fixed picker size is not editable", () => {
  const footer = readFileSync(join(dir, "AppGridPaginationFooter.tsx"), "utf8");
  const grid = readFileSync(join(dir, "AppDataGrid.tsx"), "utf8");
  assert.match(footer, /PAGE_SIZES = \[10, 20, 25, 50, 100, 1000\]/);
  assert.match(footer, /fixedPageSize === undefined \? <label/);
  assert.match(footer, /onChange=\{\(e\) => load\(\{ \.\.\.query, page: 1, pageSize: Number\(e.target.value\) \}\)\}/);
  assert.match(footer, /: <span[^>]*>\{messages.pageSize\}: \{num\(fixedPageSize\)\}/);
  assert.match(grid, /fixedPageSize=\{pickerOptions\?\.pageSize\}/);
});
