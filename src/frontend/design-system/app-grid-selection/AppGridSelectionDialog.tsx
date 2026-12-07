"use client";

import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import type { GridColumnDef, GridServerQuery } from "../data-grid/types.ts";
import { AppDataGrid } from "../app-data-grid/AppDataGrid.tsx";
import { createClientGridQueryAdapter, useLegacyAdminGridDirectProps } from "../app-data-grid/legacy-grid-adapters.ts";
import { Button } from "../primitives/core.tsx";
import { Dialog } from "../primitives/overlays.tsx";
import {
  chunkAppGridSelectionDelta,
  createAppGridSelectionFilterSnapshot,
  createAppGridSelectionOperationKey,
  getAppGridSelectionPageDelta,
  hasAppGridSelectionFilters,
  type AppGridSelectionFilterSnapshot,
  type AppGridServerSelectionAdapter,
  type AppGridServerSelectionCommit,
  type AppGridServerSelectionLabels,
  type AppGridServerSelectionSnapshot,
} from "./server-selection.ts";

export type { AppGridSelectionFilterSnapshot } from "./server-selection.ts";
export type {
  AppGridServerSelectionAdapter,
  AppGridServerSelectionCommit,
  AppGridServerSelectionLabels,
  AppGridServerSelectionSnapshot,
} from "./server-selection.ts";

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
  /** Legacy preview-only all-matching action. Prefer serverSelection for real large selections. */
  allMatchingAction?: AppGridSelectionAllMatchingAction;
  /** Generic server-owned selection session. The dialog never downloads the complete selected ID set. */
  serverSelection?: {
    adapter: AppGridServerSelectionAdapter<T>;
    labels: AppGridServerSelectionLabels;
  };
  /** Receives only the committed server selection reference and count, never all selected rows. */
  onConfirmServerSelection?: (selection: AppGridServerSelectionCommit) => void | Promise<void>;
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
  serverSelection,
  onConfirmServerSelection,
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
  const [serverSession, setServerSession] = useState<AppGridServerSelectionSnapshot | null>(null);
  const [serverPageSelectedIds, setServerPageSelectedIds] = useState<string[]>([]);
  const [serverBusy, setServerBusy] = useState(false);
  const [serverError, setServerError] = useState<string | null>(null);
  const [serverAllMatchingCompleted, setServerAllMatchingCompleted] = useState(false);
  const serverSessionRef = useRef<AppGridServerSelectionSnapshot | null>(null);
  const serverAdapter = serverSelection?.adapter;
  const serverErrorLabel = serverSelection?.labels.errorLabel;
  const serverCommittedRef = useRef(false);
  const serverOpenRef = useRef(open);
  const serverProbeRevision = useRef(0);
  const serverReadGeneration = useRef(0);
  const serverBusyRef = useRef(false);
  const [serverPageReady, setServerPageReady] = useState(false);
  const serverPageReadyRef = useRef(false);
  const [serverPreview, setServerPreview] = useState<{ filter: AppGridSelectionFilterSnapshot; count: number } | null>(null);
  const [serverBeginAttempt, setServerBeginAttempt] = useState(0);
  const [serverReadPending, setServerReadPending] = useState(false);
  const serverReadPendingRef = useRef(false);
  const setPageReady = (ready: boolean) => { serverPageReadyRef.current = ready; setServerPageReady(ready); };
  const setReadPending = (pending: boolean) => { serverReadPendingRef.current = pending; setServerReadPending(pending); };
  const setBusy = (busy: boolean) => { serverBusyRef.current = busy; setServerBusy(busy); };
  const errorText = (error: unknown, fallback: string) => serverSelection?.labels.resolveError?.(error) ?? fallback;
  serverSessionRef.current = serverSession;
  serverOpenRef.current = open;

  useEffect(() => {
    if (open && !wasOpen.current) {
      setTab("all");
      const initial = serverSelection
        ? { map: new Map<string, T>(), invalidCount: 0 }
        : selectionMap(initialSelected);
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
      setServerSession(null);
      setServerPageSelectedIds([]);
      setServerError(null);
      setBusy(Boolean(serverSelection));
      setPageReady(false);
      setReadPending(false);
      setServerPreview(null);
      serverReadGeneration.current += 1;
      serverProbeRevision.current += 1;
      setServerAllMatchingCompleted(false);
      serverCommittedRef.current = false;
      setCurrentQuery({
        page: 1,
        pageSize: pickerOptions?.pageSize ?? 20,
        sorts: [],
        filters: {},
      });

    }
    if (!open && wasOpen.current) {
      const active = serverSessionRef.current;
      if (serverSelection && active && !serverCommittedRef.current) {
        void serverSelection.adapter.cancel(active.selectionId, active.revision).catch(() => undefined);
      }
      setServerSession(null);
      setServerPageSelectedIds([]);
      setBusy(false);
      setPageReady(false);
      setReadPending(false);
      serverReadGeneration.current += 1;
      serverProbeRevision.current += 1;
    }
    wasOpen.current = open;
  }, [open, initialSelected, initialAllMatchingSelection, pickerOptions?.pageSize, serverSelection?.adapter, serverSelection?.labels.sessionErrorLabel]);

  useEffect(() => {
    if (!open || !serverAdapter) return;
    let stale = false;
    setBusy(true);
    setServerError(null);
    void serverAdapter.begin().then(snapshot => {
      if (stale || !serverOpenRef.current) {
        void serverAdapter.cancel(snapshot.selectionId, snapshot.revision).catch(() => undefined);
        return;
      }
      serverSessionRef.current = snapshot;
      setServerSession(snapshot);
      setBusy(false);
    }).catch(error => {
      if (stale) return;
      setServerError(errorText(error, serverSelection!.labels.sessionErrorLabel));
      setBusy(false);
    });
    return () => { stale = true; };
  }, [open, serverAdapter, serverBeginAttempt]);

  const allAdapter = useMemo(
    () => async (query: GridServerQuery) => {
      const generation = ++serverReadGeneration.current;
      if (serverAdapter) {
        serverProbeRevision.current += 1;
        setPageReady(false);
        setReadPending(true);
        setServerPageSelectedIds([]);
        setServerPreview(null);
        setAllMatchingConfirmOpen(false);
        setResultTotal(0);
      }
      try {
        const page = await queryAdapter(query);
        if (!serverAdapter || generation === serverReadGeneration.current) {
          setCurrentQuery(query);
          setResultTotal(page.total);
        }
        return page;
      } finally {
        if (serverAdapter && generation === serverReadGeneration.current) setReadPending(false);
      }
    },
    [queryAdapter, serverAdapter, serverSession?.revision],
  );
  useEffect(() => () => {
    const active = serverSessionRef.current;
    if (serverAdapter && active && !serverCommittedRef.current) {
      void serverAdapter.cancel(active.selectionId, active.revision).catch(() => undefined);
    }
  }, [serverAdapter]);

  const selectedRows = useMemo(() => [...checked.values()], [checked]);
  const selectedAdapter = useMemo(
    () => async (query: GridServerQuery) => {
      if (serverSelection) {
        const session = serverSession;
        if (!session) return { rows: [], total: 0 };
        const generation = ++serverReadGeneration.current;
        serverProbeRevision.current += 1;
        setPageReady(false);
        setReadPending(true);
        setServerPageSelectedIds([]);
        try { return await serverSelection.adapter.readSelectedPage(session.selectionId, query); }
        finally { if (generation === serverReadGeneration.current) setReadPending(false); }
      }
      const page = await createClientGridQueryAdapter(selectedRows, columns)(query);
      if (!selectedPageResolver) return page;
      const rows = await selectedPageResolver(page.rows);
      return { ...page, rows: [...rows] };
    },
    [columns, selectedRows, selectedPageResolver, serverSelection?.adapter, serverSession],
  );
  const allGrid = useLegacyAdminGridDirectProps({
    gridId: `${gridId}.all`,
    columns,
    queryAdapter: allAdapter,
    locale,
    direction,
    statusFilterOptions: [],
  });
  const selectedColumns = useMemo(() => serverAdapter?.selectedSortSupported === false
    ? columns.map(column => ({ ...column, sortable: false })) : columns, [columns, serverAdapter]);
  const selectedGrid = useLegacyAdminGridDirectProps({
    gridId: `${gridId}.selected`,
    columns: selectedColumns,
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

  const onRowsChanged = useCallback((rows: T[]) => {
    const rowIds = rows.flatMap((row) => row && typeof row.id === "string" && row.id.trim() ? [row.id] : []);
    pageIds.current = new Set(rowIds);
    if (serverAdapter && serverSession) {
      const probeRevision = ++serverProbeRevision.current;
      setPageReady(false);
      setServerPageSelectedIds([]);
      if (tab === "selected") {
        setServerPageSelectedIds(rowIds);
        setPageReady(true);
      } else if (rowIds.length > 0) {
        void serverAdapter.probe(serverSession.selectionId, rowIds).then((selectedIds) => {
          if (probeRevision === serverProbeRevision.current) {
            setServerPageSelectedIds([...new Set(selectedIds)]);
            setPageReady(true);
          }
        }).catch(error => {
          if (probeRevision === serverProbeRevision.current && serverErrorLabel) {
            setServerError(errorText(error, serverErrorLabel));
          }
        });
      } else {
        setServerPageSelectedIds([]);
        setPageReady(true);
      }
      return;
    }
    if (selectedPageResolver) {
      for (const row of rows) {
        if (row && typeof row.id === "string" && row.id.trim()) reread.current.set(row.id, row);
      }
    }
  }, [selectedPageResolver, serverAdapter, serverErrorLabel, serverSession?.selectionId, serverSession?.revision, tab]);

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
  const selectedIds = useMemo(
    () => serverSelection ? serverPageSelectedIds : [...checked.keys()],
    [checked, serverPageSelectedIds, serverSelection],
  );

  const onQueryPageSelection = (rows: T[], pageRows: T[]) => {
    setConfirmationError(null);
    if (serverSelection) {
      const session = serverSessionRef.current;
      if (!session || serverBusyRef.current || !serverPageReadyRef.current || serverReadPendingRef.current) return;
      if (pageRows.length !== pageIds.current.size || pageRows.some(row => !pageIds.current.has(row.id))) return;
      const delta = getAppGridSelectionPageDelta(serverPageSelectedIds, rows, pageRows);
      const batches = chunkAppGridSelectionDelta(delta.add, delta.remove);
      if (batches.length === 0) return;
      setBusy(true);
      setServerPreview(null);
      setAllMatchingConfirmOpen(false);
      serverProbeRevision.current += 1;
      setServerError(null);
      void (async () => {
        try {
          let next = session;
          for (const batch of batches) {
            next = await serverSelection.adapter.applyDelta(
              next.selectionId,
              next.revision,
              batch.add,
              batch.remove,
            );
          }
          serverSessionRef.current = next;
          setServerSession(next);
          const visiblePageIds = new Set(pageRows.map((row) => row.id));
          if ([...pageIds.current].every((id) => visiblePageIds.has(id))) {
            setServerPageSelectedIds(rows.map((row) => row.id).filter((id) => visiblePageIds.has(id)));
          }
        } catch (error) {
          setServerError(errorText(error, serverSelection.labels.errorLabel));
          serverProbeRevision.current += 1;
        } finally {
          setBusy(false);
        }
      })();
      return;
    }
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

  const count = serverSelection ? serverSession?.selectedCount ?? 0 : checked.size;

  const openServerPreview = async () => {
    const session = serverSessionRef.current;
    if (!serverSelection || !session || serverBusyRef.current || serverReadPendingRef.current || resultTotal <= 0) return;
    const filter = createAppGridSelectionFilterSnapshot(currentQuery);
    const generation = serverReadGeneration.current;
    setBusy(true);
    setServerError(null);
    try {
      const count = serverSelection.adapter.previewMatching
        ? await serverSelection.adapter.previewMatching(session.selectionId, session.revision, filter)
        : resultTotal;
      if (generation !== serverReadGeneration.current || !serverOpenRef.current) return;
      if (count <= 0) { setServerError(serverSelection.labels.errorLabel); return; }
      setServerPreview({ filter, count });
      setAllMatchingConfirmOpen(true);
    } catch (error) {
      setServerError(errorText(error, serverSelection.labels.errorLabel));
    } finally { setBusy(false); }
  };

  const selectAllMatching = async () => {
    if (allMatchingLoading || serverBusyRef.current || (!serverSelection && resultTotal <= 0)) return;
    if (serverSelection) {
      const session = serverSessionRef.current;
      if (!session || !serverPreview) {
        setServerError(serverSelection.labels.sessionErrorLabel);
        return;
      }
      setBusy(true);
      setServerError(null);
      try {
        const filterSnapshot = serverPreview.filter;
        const idempotencyKey = createAppGridSelectionOperationKey(session.selectionId, session.revision, filterSnapshot);
        const next = await serverSelection.adapter.selectAllMatching(
          session.selectionId,
          session.revision,
          filterSnapshot,
          idempotencyKey,
        );
        serverSessionRef.current = next;
        setServerSession(next);
        setServerPreview(null);
        setServerPageSelectedIds([]);
        setServerAllMatchingCompleted(true);
        setAllMatchingConfirmOpen(false);
        setPageReady(false);
        serverProbeRevision.current += 1;
      } catch (error) {
        setServerError(errorText(error, serverSelection.labels.errorLabel));
      } finally {
        setBusy(false);
      }
      return;
    }
    if (!allMatchingAction) return;
    setAllMatchingLoading(true);
    setAllMatchingError(null);
    try {
      const filterSnapshot = createAppGridSelectionFilterSnapshot(currentQuery);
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

  const clearSelection = async () => {
    if (serverSelection) {
      const session = serverSessionRef.current;
      if (!session || serverBusyRef.current) return;
      setBusy(true);
      setServerError(null);
      try {
        const next = await serverSelection.adapter.clear(session.selectionId, session.revision);
        serverSessionRef.current = next;
        setServerSession(next);
        setServerPreview(null);
        setAllMatchingConfirmOpen(false);
        setPageReady(false);
        setServerPageSelectedIds([]);
        setServerAllMatchingCompleted(false);
        serverProbeRevision.current += 1;
      } catch (error) {
        setServerError(errorText(error, serverSelection.labels.errorLabel));
      } finally {
        setBusy(false);
      }
      return;
    }
    setChecked(new Map());
    reread.current.clear();
    setAllMatching(null);
    setConfirmationError(null);
    setAllMatchingError(null);
    setTab("selected");
  };

  const closeDialog = async () => {
    if (!open) return;
    if (!serverSelection) { onClose(); return; }
    if (serverBusyRef.current) return;
    const session = serverSessionRef.current;
    if (!session || serverCommittedRef.current) { onClose(); return; }
    setBusy(true);
    setServerError(null);
    try {
      await serverSelection.adapter.cancel(session.selectionId, session.revision);
      serverSessionRef.current = null;
      setServerSession(null);
      onClose();
    } catch (error) { setServerError(errorText(error, serverSelection.labels.errorLabel)); }
    finally { setBusy(false); }
  };

  const confirm = async () => {
    if (serverSelection) {
      const session = serverSessionRef.current;
      if (!session || !onConfirmServerSelection || serverBusyRef.current) {
        setServerError(serverSelection.labels.sessionErrorLabel);
        return;
      }
      setBusy(true);
      setServerError(null);
      try {
        const committed = await serverSelection.adapter.commit(session.selectionId, session.revision);
        serverCommittedRef.current = true;
        await onConfirmServerSelection(committed);
        onClose();
      } catch (error) {
        setServerError(errorText(error, serverSelection.labels.errorLabel));
      } finally {
        setBusy(false);
      }
      return;
    }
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
    <Dialog open={open} onClose={() => void closeDialog()} title={title} showCloseButton={false} size="2xl">
      <div className="min-w-0 space-y-3" data-testid={testId} dir={direction} lang={culture}>
        {description ? <p className="text-xs text-muted">{description}</p> : null}

        <div className="flex flex-wrap items-center gap-2" role="tablist" aria-label={title}>
          <Button type="button" role="tab" aria-selected={tab === "all"} tone={tab === "all" ? "primary" : "ghost"} className="min-h-9 px-3 text-xs" disabled={serverBusy || Boolean(serverPreview)} onClick={() => { setTab("all"); setPageReady(false); userSelection.current = false; }} data-testid={`${testId}-tab-all`}>
            {allLabel}
          </Button>
          <Button type="button" role="tab" aria-selected={tab === "selected"} tone={tab === "selected" ? "primary" : "ghost"} className="min-h-9 px-3 text-xs" disabled={serverBusy || Boolean(serverPreview)} onClick={() => { setTab("selected"); setPageReady(false); userSelection.current = false; }} data-testid={`${testId}-tab-selected`}>
            {selectedLabel} ({count.toLocaleString(culture)})
          </Button>
        </div>

        {serverSelection && onConfirmServerSelection && tab === "all" ? (
          <section className="rounded-ds border border-primary/30 bg-primary/5 p-3" data-testid={`${testId}-server-all-matching-action`}>
            <div className="flex min-w-0 flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
              <div className="min-w-0">
                <p className="text-sm font-semibold">{serverSelection.labels.resultCountLabel(resultTotal)}</p>
                <p className="mt-1 text-xs text-muted">
                  {serverSelection.labels.description(
                    resultTotal,
                    hasAppGridSelectionFilters(createAppGridSelectionFilterSnapshot(currentQuery)),
                  )}
                </p>
              </div>
              <Button
                type="button"
                tone="secondary"
                disabled={resultTotal <= 0 || serverBusy || serverReadPending || Boolean(serverPreview) || !serverSession}
                className="shrink-0 text-sm"
                onClick={() => void openServerPreview()}
                data-testid={`${testId}-server-select-all-matching`}
              >
                {serverSelection.labels.selectAllMatchingLabel}
              </Button>
            </div>
          </section>
        ) : null}

        {allMatchingConfirmOpen && serverSelection && serverPreview ? (
          <section className="rounded-ds border border-warning/40 bg-warning/5 p-3" data-testid={`${testId}-server-all-matching-confirmation`}>
            <p className="text-sm font-semibold">{serverSelection.labels.confirmationTitle}</p>
            <p className="mt-1 text-xs text-muted">
              {serverSelection.labels.confirmationDescription(
                serverPreview.count,
                hasAppGridSelectionFilters(serverPreview.filter),
              )}
            </p>
            <div className="mt-3 flex flex-wrap justify-end gap-2">
              <Button type="button" tone="ghost" disabled={serverBusy} onClick={() => { setAllMatchingConfirmOpen(false); setServerPreview(null); }}>
                {serverSelection.labels.cancelLabel}
              </Button>
              <Button type="button" disabled={serverBusy || !serverSession} onClick={() => void selectAllMatching()}>
                {serverBusy ? serverSelection.labels.processingLabel : serverSelection.labels.confirmLabel}
              </Button>
            </div>
          </section>
        ) : null}

        {serverSelection && serverAllMatchingCompleted && serverSession ? (
          <section className="rounded-ds border border-success/30 bg-success/5 p-3" role="status" data-testid={`${testId}-server-all-matching-completed`}>
            <div className="flex min-w-0 items-start justify-between gap-3">
              <p className="text-sm font-semibold">{serverSelection.labels.completedLabel(serverSession.selectedCount)}</p>
              <Button type="button" tone="ghost" className="shrink-0 text-xs" disabled={serverBusy} onClick={() => void clearSelection()}>
                {serverSelection.labels.clearLabel}
              </Button>
            </div>
          </section>
        ) : null}

        {!serverSelection && allMatchingAction && onConfirmSelection && tab === "all" ? (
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

        {serverError ? <p role="alert" className="text-sm text-danger">{serverError}</p> : null}
        {serverSelection && !serverSession && serverError && serverSelection.labels.retryLabel ? (
          <Button type="button" disabled={serverBusy} onClick={() => setServerBeginAttempt(attempt => attempt + 1)}>
            {serverSelection.labels.retryLabel}
          </Button>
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
          inert={Boolean(serverSelection && (serverBusy || serverPreview))}
          onPointerDown={(event) => {
            if ((event.target as Element).closest(".ag-selection-checkbox")) userSelection.current = true;
          }}
        >
          {serverSelection && (!open || !serverSession) ? null : tab === "all" ? (
            <AppDataGrid
              {...allGrid}
              culture={culture}
              key={pickerOptions ? "picker-all" : undefined}
              rowCountNoun={rowNoun}
              selectedRowIds={selectedIds}
              defaultQuery={pickerOptions ? pickerQuery : undefined}
              capabilities={pickerOptions ? { ...pickerCapabilities, rowSelection: !serverSelection || serverPageReady } : undefined}
              pickerOptions={pickerOptions}
              onUserSelectionChanged={pickerOptions ? onQueryPageSelection : undefined}
              onSelectionChanged={pickerOptions ? undefined : onSelectionChanged}
              onRowsChanged={onRowsChanged}
            />
          ) : (serverSelection ? count === 0 : selectedRows.length === 0) ? (
            !serverSelection && allMatching ? (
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
              capabilities={pickerOptions ? { ...pickerCapabilities, rowSelection: !serverSelection || serverPageReady } : undefined}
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
            {!serverSelection && allMatching ? ` · ${allMatching.selectedCount.toLocaleString(culture)} ${allMatchingAction?.completedLabel(allMatching.selectedCount) ?? ""}` : ""}
          </span>
          <div className="flex gap-2">
            {(serverSelection ? count > 0 : Boolean(clearLabel && (count > 0 || allMatching))) ? (
              <Button
                type="button"
                tone="ghost"
                disabled={serverBusy || Boolean(serverPreview)}
                onClick={() => void clearSelection()}
              >
                {serverSelection ? serverSelection.labels.clearLabel : clearLabel}
              </Button>
            ) : null}
            <Button type="button" tone="secondary" disabled={serverBusy} onClick={() => void closeDialog()} data-testid={`${testId}-cancel`}>
              {cancelLabel}
            </Button>
            <Button
              type="button"
              disabled={Boolean(pickerOptions?.single && count > 1) || serverBusy || Boolean(serverSelection && (!serverSession || !onConfirmServerSelection || serverPreview))}
              onClick={() => void confirm()}
              data-testid={`${testId}-confirm`}
            >
              {serverBusy && serverSelection ? serverSelection.labels.processingLabel : confirmLabel}
            </Button>
          </div>
        </div>
      </div>
    </Dialog>
  );
}
