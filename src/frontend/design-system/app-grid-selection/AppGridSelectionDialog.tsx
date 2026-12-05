"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import type { GridColumnDef, GridServerQuery } from "../data-grid/types.ts";
import { AppDataGrid } from "../app-data-grid/AppDataGrid.tsx";
import { createClientGridQueryAdapter, useLegacyAdminGridDirectProps } from "../app-data-grid/legacy-grid-adapters.ts";
import { Button } from "../primitives/core.tsx";
import { Dialog } from "../primitives/overlays.tsx";

export type AppGridSelectionFilterSnapshot = {
  search?: string;
  filters: GridServerQuery["filters"];
  advancedFilter?: GridServerQuery["advancedFilter"];
};

export type AppGridSelectionSnapshot = {
  selectionId: string;
  selectedCount: number;
  filterSnapshot: AppGridSelectionFilterSnapshot;
};

export type AppGridSelectionConfirmation<T> = {
  rows: readonly T[];
  allMatching?: AppGridSelectionSnapshot;
};

export type AppGridSelectionAllMatchingAction = {
  label: string;
  resultCountLabel: (count: number) => string;
  description: (count: number) => string;
  confirmationTitle: string;
  confirmationDescription: (count: number) => string;
  confirmLabel: string;
  cancelLabel: string;
  processingLabel: string;
  completedLabel: (count: number) => string;
  previewOnlyLabel: string;
  errorLabel: string;
  clearLabel: string;
  onSelect: (filterSnapshot: AppGridSelectionFilterSnapshot, total: number) => Promise<{ selectionId: string; selectedCount: number }>;
};

export type AppGridSelectionDialogProps<T extends { id: string }> = {
  open: boolean;
  onClose: () => void;
  onConfirm: (rows: readonly T[]) => void;
  onConfirmSelection?: (selection: AppGridSelectionConfirmation<T>) => void;
  title: string;
  description?: string;
  columns: GridColumnDef<T>[];
  queryAdapter: (query: GridServerQuery) => Promise<{ rows: T[]; total: number }>;
  initialSelected?: readonly T[];
  initialAllMatchingSelection?: AppGridSelectionSnapshot | null;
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
  invalidInitialSelectionLabel?: (count: number) => string;
  rowNoun?: { fa: string; en: string };
  /** Opt-in bounded reference picker. Other existing dialogs keep their original defaults. */
  pickerOptions?: { pageSize: number; single?: boolean; searchDebounceMs: number };
  clearLabel?: string;
  selectedPageResolver?: (rows: readonly T[]) => Promise<readonly T[]>;
  validateSelection?: (rows: readonly T[]) => string | null;
  /** Optional server-selection UX. The caller owns the adapter and may keep it preview-only. */
  allMatchingAction?: AppGridSelectionAllMatchingAction;
};

function selectionMap<T extends { id: string }>(rows: readonly T[]): { map: Map<string, T>; invalidCount: number } {
  const map = new Map<string, T>();
  let invalidCount = 0;
  for (const row of rows) {
    if (!row || typeof row.id !== "string" || !row.id.trim()) {
      invalidCount += 1;
      continue;
    }
    map.set(row.id, row);
  }
  return { map, invalidCount };
}

/** Reusable AppDataGrid selection dialog; no parallel grid or data adapter. */
export function AppGridSelectionDialog<T extends { id: string }>({
  open,
  onClose,
  onConfirm,
  onConfirmSelection,
  title,
  description,
  columns,
  queryAdapter,
  initialSelected = [],
  initialAllMatchingSelection = null,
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
  invalidInitialSelectionLabel = (count) => `${count} invalid selected rows were ignored because they have no stable ID.`,
  rowNoun,
  pickerOptions,
  clearLabel,
  selectedPageResolver,
  validateSelection,
  allMatchingAction,
}: AppGridSelectionDialogProps<T>) {
  const [tab, setTab] = useState<"all" | "selected">("all");
  const [checked, setChecked] = useState<Map<string, T>>(() => new Map());
  const [invalidInitialSelectionCount, setInvalidInitialSelectionCount] = useState(0);
  const [allMatching, setAllMatching] = useState<AppGridSelectionSnapshot | null>(null);
  const [allMatchingConfirmOpen, setAllMatchingConfirmOpen] = useState(false);
  const [allMatchingLoading, setAllMatchingLoading] = useState(false);
  const [allMatchingError, setAllMatchingError] = useState<string | null>(null);
  const [resultTotal, setResultTotal] = useState(0);
  const [currentQuery, setCurrentQuery] = useState<GridServerQuery>(() => ({
    page: 1,
    pageSize: pickerOptions?.pageSize ?? 20,
    sorts: [],
    filters: {},
  }));
  const pageIds = useRef<Set<string>>(new Set());
  const wasOpen = useRef(false);
  const userSelection = useRef(false);
  const reread = useRef(new Map<string, T>());
  const [confirmationError, setConfirmationError] = useState<string | null>(null);

  useEffect(() => {
    if (open && !wasOpen.current) {
      setTab("all");
      const initial = selectionMap(initialSelected);
      setChecked(initial.map);
      setInvalidInitialSelectionCount(initial.invalidCount);
      pageIds.current = new Set();
      reread.current.clear();
      setConfirmationError(null);
      setAllMatching(initialAllMatchingSelection);
      setAllMatchingConfirmOpen(false);
      setAllMatchingLoading(false);
      setAllMatchingError(null);
      setResultTotal(0);
      setCurrentQuery({
        page: 1,
        pageSize: pickerOptions?.pageSize ?? 20,
        sorts: [],
        filters: {},
      });
    }
    wasOpen.current = open;
  }, [open, initialSelected, initialAllMatchingSelection, pickerOptions?.pageSize]);

  const allAdapter = useMemo(
    () => async (query: GridServerQuery) => {
      const page = await queryAdapter(query);
      setCurrentQuery(query);
      setResultTotal(page.total);
      return page;
    },
    [queryAdapter],
  );
  const selectedRows = useMemo(() => [...checked.values()], [checked]);
  const selectedAdapter = useMemo(
    () => async (query: GridServerQuery) => {
      const page = await createClientGridQueryAdapter(selectedRows, columns)(query);
      if (!selectedPageResolver) return page;
      const rows = await selectedPageResolver(page.rows);
      return { ...page, rows: [...rows] };
    },
    [columns, selectedRows, selectedPageResolver],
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
    for (const row of rows) {
      if (row && typeof row.id === "string" && row.id.trim()) selected.set(row.id, row);
    }
    setChecked(selected);
  };

  const onRowsChanged = (rows: T[]) => {
    pageIds.current = new Set(rows.flatMap((row) => row && typeof row.id === "string" && row.id.trim() ? [row.id] : []));
    if (selectedPageResolver) {
      for (const row of rows) {
        if (row && typeof row.id === "string" && row.id.trim()) reread.current.set(row.id, row);
      }
    }
  };

  const pickerQuery = useMemo<GridServerQuery>(
    () => ({ page: 1, pageSize: pickerOptions?.pageSize ?? 20, sorts: [], filters: {} }),
    [pickerOptions?.pageSize],
  );
  const pickerCapabilities = useMemo(
    () => ({
      search: true,
      rowSelection: true,
      advancedFilter: true,
      savedViews: false,
      columnManager: false,
      csvExport: false,
      excelExport: false,
    }),
    [],
  );
  const selectedIds = useMemo(() => [...checked.keys()], [checked]);

  const onQueryPageSelection = (rows: T[], pageRows: T[]) => {
    setConfirmationError(null);
    for (const row of pageRows) {
      if (row && typeof row.id === "string" && row.id.trim()) reread.current.delete(row.id);
    }
    for (const row of rows) {
      if (row && typeof row.id === "string" && row.id.trim()) reread.current.set(row.id, row);
    }
    setChecked((previous) => {
      if (pickerOptions?.single && rows.length > 0) {
        const first = rows[0];
        return first && typeof first.id === "string" && first.id.trim()
          ? new Map([[first.id, first]])
          : previous;
      }
      const next = new Map(previous);
      for (const row of pageRows) {
        if (row && typeof row.id === "string" && row.id.trim()) next.delete(row.id);
      }
      for (const row of rows) {
        if (row && typeof row.id === "string" && row.id.trim()) next.set(row.id, row);
      }
      return next;
    });
  };

  const count = checked.size;

  const selectAllMatching = async () => {
    if (!allMatchingAction || resultTotal <= 0 || allMatchingLoading) return;
    setAllMatchingLoading(true);
    setAllMatchingError(null);
    try {
      const filterSnapshot: AppGridSelectionFilterSnapshot = {
        search: currentQuery.search?.trim() || undefined,
        filters: { ...currentQuery.filters },
        advancedFilter: currentQuery.advancedFilter
          ? {
              conditions: currentQuery.advancedFilter.conditions.map((condition) => ({
                ...condition,
                value: { ...condition.value },
              })),
              connectors: [...currentQuery.advancedFilter.connectors],
            }
          : undefined,
      };
      const result = await allMatchingAction.onSelect(filterSnapshot, resultTotal);
      if (!result.selectionId.trim() || !Number.isFinite(result.selectedCount) || result.selectedCount < 0) {
        throw new Error("invalid-selection-preview-result");
      }
      setAllMatching({
        selectionId: result.selectionId,
        selectedCount: result.selectedCount,
        filterSnapshot,
      });
      setAllMatchingConfirmOpen(false);
    } catch {
      setAllMatchingError(allMatchingAction.errorLabel);
    } finally {
      setAllMatchingLoading(false);
    }
  };

  const confirm = () => {
    const rows = selectedRows.map((row) => reread.current.get(row.id) ?? row);
    const error = validateSelection?.(rows) ?? null;
    if (error) {
      setConfirmationError(error);
      return;
    }
    if (onConfirmSelection) {
      onConfirmSelection({ rows, allMatching: allMatching ?? undefined });
      return;
    }
    if (allMatching) {
      setConfirmationError(allMatchingAction?.previewOnlyLabel ?? emptyLabel);
      return;
    }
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

        {allMatchingAction && onConfirmSelection && tab === "all" ? (
          <section className="rounded-ds border border-primary/30 bg-primary/5 p-3" data-testid={`${testId}-all-matching-action`}>
            <div className="flex min-w-0 flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
              <div className="min-w-0">
                <p className="text-sm font-semibold">{allMatchingAction.resultCountLabel(resultTotal)}</p>
                <p className="mt-1 text-xs text-muted">{allMatchingAction.description(resultTotal)}</p>
              </div>
              <Button
                type="button"
                tone="secondary"
                disabled={resultTotal <= 0 || allMatchingLoading}
                className="shrink-0 text-sm"
                onClick={() => { setAllMatchingConfirmOpen(true); setAllMatchingError(null); }}
                data-testid={`${testId}-select-all-matching`}
              >
                {allMatchingAction.label}
              </Button>
            </div>
          </section>
        ) : null}

        {allMatchingConfirmOpen && allMatchingAction ? (
          <section className="rounded-ds border border-warning/40 bg-warning/5 p-3" data-testid={`${testId}-all-matching-confirmation`}>
            <p className="text-sm font-semibold">{allMatchingAction.confirmationTitle}</p>
            <p className="mt-1 text-xs text-muted">{allMatchingAction.confirmationDescription(resultTotal)}</p>
            <div className="mt-3 flex flex-wrap justify-end gap-2">
              <Button type="button" tone="ghost" disabled={allMatchingLoading} onClick={() => setAllMatchingConfirmOpen(false)}>
                {allMatchingAction.cancelLabel}
              </Button>
              <Button type="button" disabled={allMatchingLoading} onClick={() => void selectAllMatching()}>
                {allMatchingLoading ? allMatchingAction.processingLabel : allMatchingAction.confirmLabel}
              </Button>
            </div>
          </section>
        ) : null}

        {allMatching && allMatchingAction ? (
          <section className="rounded-ds border border-success/30 bg-success/5 p-3" role="status" data-testid={`${testId}-all-matching-selected`}>
            <div className="flex min-w-0 items-start justify-between gap-3">
              <div className="min-w-0">
                <p className="text-sm font-semibold">{allMatchingAction.completedLabel(allMatching.selectedCount)}</p>
                <p className="mt-1 text-xs text-muted">{allMatchingAction.previewOnlyLabel}</p>
              </div>
              <Button type="button" tone="ghost" className="shrink-0 text-xs" onClick={() => setAllMatching(null)}>
                {allMatchingAction.clearLabel}
              </Button>
            </div>
          </section>
        ) : null}

        {allMatchingError ? <p role="alert" className="text-sm text-danger">{allMatchingError}</p> : null}
        {invalidInitialSelectionCount > 0 ? (
          <p role="alert" className="text-xs text-danger">
            {invalidInitialSelectionLabel(invalidInitialSelectionCount)}
          </p>
        ) : null}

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
              onUserSelectionChanged={pickerOptions ? onQueryPageSelection : undefined}
              onSelectionChanged={pickerOptions ? undefined : onSelectionChanged}
              onRowsChanged={onRowsChanged}
            />
          ) : selectedRows.length === 0 ? (
            allMatching ? (
              <p className="rounded-ds border border-border p-4 text-sm text-muted">
                {allMatchingAction?.completedLabel(allMatching.selectedCount)} — {allMatchingAction?.previewOnlyLabel}
              </p>
            ) : (
              <p className="rounded-ds border border-border p-4 text-sm text-muted">{emptyLabel}</p>
            )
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
              onUserSelectionChanged={pickerOptions ? onQueryPageSelection : undefined}
              onSelectionChanged={pickerOptions ? undefined : onSelectionChanged}
              onRowsChanged={onRowsChanged}
            />
          )}
        </div>

        {confirmationError ? <p role="alert" className="text-sm text-danger">{confirmationError}</p> : null}
        <div className="flex flex-wrap items-center justify-between gap-2 border-t border-border pt-3">
          <span className="text-xs text-muted" data-testid={`${testId}-count`}>
            {selectedLabel}: {count.toLocaleString(culture)}
            {allMatching ? ` · ${allMatching.selectedCount.toLocaleString(culture)} ${allMatchingAction?.completedLabel(allMatching.selectedCount) ?? ""}` : ""}
          </span>
          <div className="flex gap-2">
            {clearLabel && (count > 0 || allMatching) ? (
              <Button
                type="button"
                tone="ghost"
                onClick={() => {
                  setChecked(new Map());
                  reread.current.clear();
                  setAllMatching(null);
                  setConfirmationError(null);
                  setAllMatchingError(null);
                  setTab("selected");
                }}
              >
                {clearLabel}
              </Button>
            ) : null}
            <Button type="button" tone="secondary" onClick={onClose} data-testid={`${testId}-cancel`}>
              {cancelLabel}
            </Button>
            <Button type="button" disabled={Boolean(pickerOptions?.single && count > 1)} onClick={confirm} data-testid={`${testId}-confirm`}>
              {confirmLabel}
            </Button>
          </div>
        </div>
      </div>
    </Dialog>
  );
}
