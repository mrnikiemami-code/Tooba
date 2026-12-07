import assert from "node:assert/strict";
import test from "node:test";
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { dirname, join } from "node:path";
import { commitSearchQuery } from "./search-commit.ts";
import { DEFAULT_GRID_QUERY } from "./grid-query-mapper.ts";

const dir = dirname(fileURLToPath(import.meta.url));

test("commitSearchQuery returns null when search unchanged", () => {
  const current = { ...DEFAULT_GRID_QUERY, search: "foo" };
  assert.equal(commitSearchQuery(current, "foo"), null);
  assert.equal(commitSearchQuery(current, "  foo  "), null);
});

test("commitSearchQuery returns next query when search changes", () => {
  const next = commitSearchQuery(DEFAULT_GRID_QUERY, "abc");
  assert.ok(next);
  assert.equal(next.search, "abc");
  assert.equal(next.page, 1);
});

test("commitSearchQuery clears search on empty draft", () => {
  const current = { ...DEFAULT_GRID_QUERY, search: "x" };
  const next = commitSearchQuery(current, "   ");
  assert.ok(next);
  assert.equal(next.search, undefined);
});

test("normal AppDataGrid search commits on Enter; picker debounce is opt-in", () => {
  const source = readFileSync(join(dir, "AppDataGrid.tsx"), "utf8");
  const normal = source.match(/function commitSearch\(\) \{([\s\S]*?)\n  \}/)?.[1];
  const debounce = source.match(/useEffect\(\(\) => \{\s*if \(!pickerOptions \|\| !pickerSearchTouched\.current\) return;([\s\S]*?)\}, \[searchInput, pickerOptions\?\.searchDebounceMs, load\]\);/)?.[1];
  assert.ok(normal);
  assert.ok(debounce);
  assert.match(normal, /if \(pickerOptions\) return;/);
  assert.match(normal, /commitSearchQuery\(queryRef\.current, searchInput\)/);
  assert.match(normal, /if \(!next\) return;/);
  assert.match(normal, /void load\(next\)/);
  assert.doesNotMatch(normal, /setTimeout|searchTimerRef/);
  assert.match(source, /if \(event\.key === "Enter"\) \{\s*event\.preventDefault\(\);\s*commitSearch\(\)/);
  assert.match(debounce, /window\.setTimeout/);
  assert.match(debounce, /page: 1, search: searchInput\.trim\(\) \|\| undefined/);
  assert.match(debounce, /pickerOptions\.searchDebounceMs/);
  assert.match(debounce, /window\.clearTimeout\(timer\)/);
  assert.equal((source.match(/\bsetTimeout\(/g) ?? []).length, 1);
});
