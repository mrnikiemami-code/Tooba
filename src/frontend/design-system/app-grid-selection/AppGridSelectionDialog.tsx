"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import type { GridColumnDef, GridServerQuery } from "../data-grid/types.ts";
import { AppDataGrid } from "../app-data-grid/AppDataGrid.tsx";
import { createClientGridQueryAdapter, useLegacyAdminGridDirectProps } from "../app-data-grid/legacy-grid-adapters.ts";
import { Button } from "../primitives/core.tsx";
import { Dialog } from "../primitives/overlays.tsx";

export type AppGridSelectionDialogProps<T extends { id: string }> = {
  open: boolean;
  onClose: () => void;
  onConfirm: (rows: readonly T[]) => void;
  title: string;
  description?: string;
  columns: GridColumnDef<T>[];
  queryAdapter: (query: GridServerQuery) => Promise<{ rows: T[]; total: number }>;
  initialSelected?: readonly T[];
  locale?: "fa" | "en";
  /** Registry metadata is independent of the available text-resource fallback. */
  direction?: "rtl" | "ltr";
  culture?: string;
  gridId: string;
  testId: string;
  allLabel: string;
  selectedLabel: string;
  confirmLabel: string;
  cancelLabel: string;
  emptyLabel: string;
  rowNoun?: { fa: string; en: string };
  /** Opt-in bounded reference picker. Other existing dialogs keep their original defaults. */
  pickerOptions?: { pageSize: number; single?: boolean; searchDebounceMs: number };
  clearLabel?: string;
  selectedPageResolver?: (rows: readonly T[]) => Promise<readonly T[]>;
  validateSelection?: (rows: readonly T[]) => string | null;
};

/** Reusable AppDataGrid selection dialog; no parallel grid or data adapter. */
export function AppGridSelectionDialog<T extends { id: string }>({
  open,
  onClose,
  onConfirm,
  title,
  description,
  columns,
  queryAdapter,
  initialSelected = [],
  locale = "fa",
  direction = locale === "fa" ? "rtl" : "ltr",
  culture = locale === "fa" ? "fa-IR" : "en-US",
  gridId,
  testId,
  allLabel,
  selectedLabel,
  confirmLabel,
  cancelLabel,
  emptyLabel,
  rowNoun,
  pickerOptions,
  clearLabel,
  selectedPageResolver,
  validateSelection,
}: AppGridSelectionDialogProps<T>) {
  const [tab, setTab] = useState<"all" | "selected">("all");
  const [checked, setChecked] = useState<Map<string, T>>(() => new Map(initialSelected.map((row) => [row.id, row])));
  const pageIds = useRef<Set<string>>(new Set());
  const wasOpen = useRef(false);
  const userSelection = useRef(false);
  const reread = useRef(new Map<string,T>());
  const [confirmationError,setConfirmationError]=useState<string|null>(null);

  useEffect(() => {
    if (open && !wasOpen.current) {
      setTab("all");
      setChecked(new Map(initialSelected.map((row) => [row.id, row])));
      pageIds.current = new Set();
      reread.current.clear();
      setConfirmationError(null);
    }
    wasOpen.current = open;
  }, [open, initialSelected]);

  const allAdapter = useMemo(
    () => async (query: GridServerQuery) => queryAdapter(query),
    [queryAdapter],
  );
  const selectedRows = useMemo(() => [...checked.values()], [checked]);
  const selectedAdapter = useMemo(
    () => async (query: GridServerQuery) => {
      const page=await createClientGridQueryAdapter(selectedRows,columns)(query);
      if(!selectedPageResolver)return page;
      const rows=await selectedPageResolver(page.rows);
      return {...page,rows:[...rows]};
    },
    [columns, selectedRows,selectedPageResolver],
  );
  const allGrid = useLegacyAdminGridDirectProps({
    gridId: `${gridId}.all`,
    columns,
    queryAdapter: allAdapter,
    locale,
    direction,
    statusFilterOptions: [],
  });
  const selectedGrid = useLegacyAdminGridDirectProps({
    gridId: `${gridId}.selected`,
    columns,
    queryAdapter: selectedAdapter,
    locale,
    direction,
    statusFilterOptions: [],
  });

  const onSelectionChanged = (rows: T[]) => {
    if (!userSelection.current) return;
    userSelection.current = false;
    const selected = new Map(checked);
    for (const id of pageIds.current) selected.delete(id);
    for (const row of rows) selected.set(row.id, row);
    setChecked(selected);
  };

  const onRowsChanged = (rows: T[]) => {
    pageIds.current = new Set(rows.map((row) => row.id));
    if(selectedPageResolver){
      for(const row of rows)reread.current.set(row.id,row);
    }
  };

  const pickerQuery = useMemo<GridServerQuery>(() => ({page:1,pageSize:pickerOptions?.pageSize ?? 20,sorts:[],filters:{}}),[pickerOptions?.pageSize]);
  const pickerCapabilities = useMemo(()=>({search:true,rowSelection:true,advancedFilter:false,savedViews:false,columnManager:false,csvExport:false,excelExport:false}),[]);
  const selectedIds = useMemo(()=>[...checked.keys()],[checked]);
  const onUserSelection = (rows:T[], pageRows:T[]) => {
    setConfirmationError(null);
    for(const row of pageRows)reread.current.delete(row.id);
    for(const row of rows)reread.current.set(row.id,row);
    setChecked(previous=>{
      if(pickerOptions?.single && rows.length) return new Map([[rows[0]!.id,rows[0]!]]);
      const next=new Map(previous);
      for(const row of pageRows) next.delete(row.id);
      for(const row of rows) next.set(row.id,row);
      return next;
    });
  };
  const count = checked.size;
  const confirm=()=>{
    const rows=selectedRows.map(row=>reread.current.get(row.id)??row);
    const error=validateSelection?.(rows)??null;
    if(error){setConfirmationError(error);return;}
    onConfirm(rows);
  };

  return (
    <Dialog open={open} onClose={onClose} title={title} showCloseButton={false} size="2xl">
      <div className="min-w-0 space-y-3" data-testid={testId} dir={direction} lang={culture}>
        {description ? <p className="text-xs text-muted">{description}</p> : null}
        <div className="flex flex-wrap items-center gap-2" role="tablist" aria-label={title}>
          <Button type="button" role="tab" aria-selected={tab === "all"} tone={tab === "all" ? "primary" : "ghost"} className="min-h-9 px-3 text-xs" onClick={() => { setTab("all"); userSelection.current = false; }} data-testid={`${testId}-tab-all`}>
            {allLabel}
          </Button>
          <Button type="button" role="tab" aria-selected={tab === "selected"} tone={tab === "selected" ? "primary" : "ghost"} className="min-h-9 px-3 text-xs" onClick={() => { setTab("selected"); userSelection.current = false; }} data-testid={`${testId}-tab-selected`}>
            {selectedLabel} ({count.toLocaleString(culture)})
          </Button>
        </div>
        <div
          className="max-h-[62vh] min-h-[18rem] overflow-auto"
          data-testid={`${testId}-grid`}
          onPointerDown={(event) => {
            if ((event.target as Element).closest(".ag-selection-checkbox")) userSelection.current = true;
          }}
        >
          {tab === "all" ? (
            <AppDataGrid
              {...allGrid}
              culture={culture}
              key={pickerOptions ? "picker-all" : undefined}
              rowCountNoun={rowNoun}
              selectedRowIds={selectedIds}
              defaultQuery={pickerOptions ? pickerQuery : undefined}
              capabilities={pickerOptions ? pickerCapabilities : undefined}
              pickerOptions={pickerOptions}
              onUserSelectionChanged={pickerOptions ? onUserSelection : undefined}
              onSelectionChanged={pickerOptions ? undefined : onSelectionChanged}
              onRowsChanged={onRowsChanged}
            />
          ) : selectedRows.length === 0 ? (
            <p className="rounded-ds border border-border p-4 text-sm text-muted">{emptyLabel}</p>
          ) : (
            <AppDataGrid
              {...selectedGrid}
              culture={culture}
              key={pickerOptions ? "picker-selected" : undefined}
              rowCountNoun={rowNoun}
              selectedRowIds={selectedIds}
              defaultQuery={pickerOptions ? pickerQuery : undefined}
              capabilities={pickerOptions ? pickerCapabilities : undefined}
              pickerOptions={pickerOptions}
              onUserSelectionChanged={pickerOptions ? onUserSelection : undefined}
              onSelectionChanged={pickerOptions ? undefined : onSelectionChanged}
              onRowsChanged={onRowsChanged}
            />
          )}
        </div>
        {confirmationError?<p role="alert" className="text-sm text-danger">{confirmationError}</p>:null}
        <div className="flex flex-wrap items-center justify-between gap-2 border-t border-border pt-3">
          <span className="text-xs text-muted" data-testid={`${testId}-count`}>{selectedLabel}: {count.toLocaleString(culture)}</span>
          <div className="flex gap-2">
            {clearLabel && count > 0 ? <Button type="button" tone="ghost" onClick={()=>{setChecked(new Map());reread.current.clear();setConfirmationError(null);setTab("selected");}}>{clearLabel}</Button>:null}
            <Button type="button" tone="secondary" onClick={onClose} data-testid={`${testId}-cancel`}>{cancelLabel}</Button>
            <Button type="button" disabled={Boolean(pickerOptions?.single && count>1)} onClick={confirm} data-testid={`${testId}-confirm`}>{confirmLabel}</Button>
          </div>
        </div>
      </div>
    </Dialog>
  );
}
