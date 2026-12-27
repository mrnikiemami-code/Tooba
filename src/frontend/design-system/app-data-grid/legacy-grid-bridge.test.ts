import assert from "node:assert/strict";
import test from "node:test";
import { buildLegacyGridBridge } from "./legacy-grid-bridge.ts";
import type { GridColumnDef } from "../data-grid/types.ts";

type Row = { id: string; name: string; status: string };

const columns: GridColumnDef<Row>[] = [
  {
    id: "name",
    header: "نام",
    accessor: (row) => row.name,
    width: 120,
    minWidth: 80,
    maxWidth: 200,
    filterKind: "text",
    sortable: true,
  },
  {
    id: "status",
    header: "وضعیت",
    accessor: (row) => row.status,
    width: 100,
    minWidth: 80,
    maxWidth: 140,
    filterKind: "status",
    enumOptions: [{ value: "Active", label: "فعال" }],
  },
];

test("buildLegacyGridBridge maps legacy columns to ColDef with external filters", () => {
  const bridge = buildLegacyGridBridge(columns);
  assert.equal(bridge.columnDefs.length, 2);
  assert.equal(bridge.externalFilterFields.length, 2);
  assert.deepEqual(bridge.exportHeaders, ["نام", "وضعیت"]);
  assert.equal(bridge.columnDefs[0]?.headerComponent, "appColumnHeader");
});

test("buildLegacyGridBridge export row uses accessors", () => {
  const bridge = buildLegacyGridBridge(columns);
  assert.deepEqual(bridge.getExportRow({ id: "1", name: "a", status: "Active" }), ["a", "Active"]);
});

test("buildLegacyGridBridge pins actions column at rtl grid end", () => {
  const withActions: GridColumnDef<Row>[] = [
    ...columns,
    {
      id: "actions",
      header: "عملیات",
      accessor: () => "",
      width: 68,
      minWidth: 60,
      maxWidth: 90,
      exportable: false,
    },
  ];
  const bridge = buildLegacyGridBridge(withActions, "rtl");
  assert.equal(bridge.columnDefs.length, 3);
  const actions = bridge.columnDefs.at(-1);
  assert.equal(actions?.colId, "actions");
  assert.equal(actions?.pinned, "left");
  assert.equal(actions?.maxWidth, 90);
  assert.deepEqual(bridge.exportHeaders, ["نام", "وضعیت"]);
});

test("buildLegacyGridBridge leaves actions maxWidth open when not provided", () => {
  const withActions: GridColumnDef<Row>[] = [
    ...columns,
    {
      id: "actions",
      header: "عملیات",
      accessor: () => "",
      width: 120,
      minWidth: 100,
      exportable: false,
    },
  ];
  const actions = buildLegacyGridBridge(withActions, "rtl").columnDefs.at(-1);
  assert.equal(actions?.colId, "actions");
  assert.equal(actions?.width, 120);
  assert.equal(actions?.minWidth, 100);
  assert.equal(actions?.maxWidth, undefined);
  assert.equal(actions?.resizable, true);
});

const uncappedColumns: GridColumnDef<Row>[] = [
  {
    id: "name",
    header: "نام",
    accessor: (row) => row.name,
    width: 120,
    minWidth: 80,
    filterKind: "text",
    sortable: true,
  },
];

test("buildLegacyGridBridge passes through defined caps only", () => {
  const bridge = buildLegacyGridBridge(columns);
  assert.equal(bridge.columnDefs[0]?.maxWidth, 200);
  assert.equal(bridge.columnDefs[1]?.maxWidth, 140);
});

test("buildLegacyGridBridge imposes no maximum for uncapped data columns", () => {
  const bridge = buildLegacyGridBridge(uncappedColumns);
  const column = bridge.columnDefs[0];
  assert.equal(column?.colId, "name");
  assert.equal(column?.width, 120);
  assert.equal(column?.minWidth, 80);
  assert.equal(column?.maxWidth, undefined);
});

test("responsive data widths are opt-in and pinned actions stay fixed in RTL and LTR", () => {
  const definitions: GridColumnDef<Row>[] = [
    { ...columns[0]!, width: 300, minWidth: 260, maxWidth: undefined, flex: 3 },
    { ...columns[1]! },
    { id: "actions", header: "عملیات", accessor: () => "", width: 108, minWidth: 100, maxWidth: 156, flex: 9 },
  ];
  for (const direction of ["rtl", "ltr"] as const) {
    const [name, status, actions] = buildLegacyGridBridge(definitions, direction).columnDefs;
    assert.equal(name?.initialFlex, 3);
    assert.equal(name?.initialWidth, 300);
    assert.equal(name?.minWidth, 260);
    assert.equal(name?.headerTooltip, "نام");
    assert.equal(name?.width, undefined);
    assert.equal(status?.initialFlex, undefined);
    assert.equal(actions?.initialFlex, undefined);
    assert.equal(actions?.width, 108);
    assert.equal(actions?.pinned, direction === "rtl" ? "left" : "right");
  }
});
