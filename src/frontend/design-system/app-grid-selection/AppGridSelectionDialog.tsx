"use client";

import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import type { GridServerQuery } from "../data-grid/types.ts";
import { AppDataGrid } from "../app-data-grid/AppDataGrid.tsx";
import { createClientGridQueryAdapter, useLegacyAdminGridDirectProps } from "../app-data-grid/legacy-grid-adapters.ts";
import { Button } from "../primitives/core.tsx";
import { Dialog } from "../primitives/overlays.tsx";
import { legacyResourceLocaleForCulture } from "../../lib/i18n/locale.ts";
import {
  chunkAppGridSelectionDelta,
  createAppGridSelectionFilterSnapshot,
  createAppGridSelectionOperationKey,
  getAppGridSelectionPageDelta,
  hasAppGridSelectionFilters,
  type AppGridSelectionFilterSnapshot, type AppGridServerSelectionCommit,
  type AppGridServerSelectionSnapshot,
} from "./server-selection.ts";

export type { AppGridSelectionFilterSnapshot } from "./server-selection.ts";
export type {
  AppGridServerSelectionAdapter,
  AppGridServerSelectionCommit,
  AppGridServerSelectionLabels,
  AppGridServerSelectionSnapshot,
} from "./server-selection.ts";

import type { AppGridSelectionDialogProps, AppGridSelectionSnapshot } from "./dialog-types.ts";
export type { AppGridSelectionDialogProps, AppGridSelectionSnapshot, AppGridSelectionConfirmation, AppGridSelectionAllMatchingAction } from "./dialog-types.ts";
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
  locale: resourceLocale, culture = resourceLocale === "en" ? "en-US" : "fa-IR",
  direction = legacyResourceLocaleForCulture(culture) === "fa" ? "rtl" : "ltr",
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
  boundedMatching,
  serverSelection,
  onConfirmServerSelection,
}: AppGridSelectionDialogProps<T>) {
  const locale = legacyResourceLocaleForCulture(culture);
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
  const serverCommitReceiptRef = useRef<AppGridServerSelectionCommit | null>(null);
  const serverOpenRef = useRef(open);
  const serverProbeRevision = useRef(0);
  const serverReadGeneration = useRef(0);
  const serverReturnedRows = useRef<T[] | null>(null);
  const serverBusyRef = useRef(false);
  const serverPageReadyRef = useRef(false);
  const [retryDelta, setRetryDelta] = useState<(() => void) | null>(null);
  const [serverPreview, setServerPreview] = useState<{ filter: AppGridSelectionFilterSnapshot; count: number } | null>(null);
  const [serverBeginAttempt, setServerBeginAttempt] = useState(0);
  const [serverReadPending, setServerReadPending] = useState(false);
  const serverReadPendingRef = useRef(false);
  const setPageReady = (ready: boolean) => { serverPageReadyRef.current = ready; };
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
      setServerPreview(null); setRetryDelta(null);
      serverReadGeneration.current += 1;
      serverProbeRevision.current += 1;
      setServerAllMatchingCompleted(false);
      serverCommittedRef.current = false; serverCommitReceiptRef.current = null;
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
        serverReturnedRows.current = null;
        setServerPreview(null);
        setAllMatchingConfirmOpen(false);
        setResultTotal(0);
      }
      try {
        const page = await queryAdapter(query);
        if (!serverAdapter || generation === serverReadGeneration.current) {
          serverReturnedRows.current = page.rows;
          setCurrentQuery(query);
          setResultTotal(page.total);
        }
        return page;
      } catch (error) {
        if (serverAdapter && generation === serverReadGeneration.current) throw new Error(errorText(error, serverErrorLabel ?? emptyLabel));
        throw error;
      } finally {
        if (serverAdapter && generation === serverReadGeneration.current) setReadPending(false);
      }
    },
    [queryAdapter, serverAdapter],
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
        const session = serverSessionRef.current;
        if (!session) throw new Error(serverErrorLabel ?? emptyLabel);
        const generation = ++serverReadGeneration.current;
        serverProbeRevision.current += 1;
        setPageReady(false);
        setReadPending(true);
        setServerPageSelectedIds([]);
        serverReturnedRows.current = null;
        try {
          const page = await serverSelection.adapter.readSelectedPage(session.selectionId, query);
          if (generation === serverReadGeneration.current) serverReturnedRows.current = page.rows;
          return page;
        } catch (error) {
          if (generation === serverReadGeneration.current) throw new Error(errorText(error, serverErrorLabel ?? emptyLabel));
          throw error;
        } finally { if (generation === serverReadGeneration.current) setReadPending(false); }
      }
      const page = await createClientGridQueryAdapter(selectedRows, columns)(query);
      if (!selectedPageResolver) return page;
      const rows = await selectedPageResolver(page.rows);
      return { ...page, rows: [...rows] };
    },
    [columns, selectedRows, selectedPageResolver, serverAdapter],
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
    if (serverAdapter && rows !== serverReturnedRows.current) return;
    pageIds.current = new Set(rowIds);
    const session = serverSessionRef.current;
    if (serverAdapter && session) {
      const probeRevision = ++serverProbeRevision.current;
      setPageReady(false);
      setServerPageSelectedIds([]);
      if (tab === "selected") {
        setServerPageSelectedIds(rowIds);
        setPageReady(true);
      } else if (rowIds.length > 0) {
        void serverAdapter.probe(session.selectionId, rowIds).then((selectedIds) => {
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
  }, [selectedPageResolver, serverAdapter, serverErrorLabel, tab]);

  const serverSearchDraft = () => {
    serverReadGeneration.current += 1; serverProbeRevision.current += 1; serverReturnedRows.current = null;
    setPageReady(false); setReadPending(true); setResultTotal(0);
    setServerPreview(null); setAllMatchingConfirmOpen(false);
  };
  const effectivePickerOptions = serverAdapter && pickerOptions ? { ...pickerOptions, onSearchDraft: serverSearchDraft } : pickerOptions;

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
      if (!session || retryDelta || serverBusyRef.current || !serverPageReadyRef.current || serverReadPendingRef.current || serverPreview || serverCommittedRef.current) { setServerPageSelectedIds(ids => [...ids]); return; }
      if (pageRows.length !== pageIds.current.size || pageRows.some(row => !pageIds.current.has(row.id))) return;
      const delta = getAppGridSelectionPageDelta(serverPageSelectedIds, rows, pageRows);
      const limit = serverSelection.explicitLimit;
      if ((serverSelection.lockMatchingSnapshot && serverAllMatchingCompleted) || (limit && session.selectedCount + delta.add.length - delta.remove.length > limit.maximum)) {
        setServerError(limit?.label ?? serverSelection.labels.errorLabel); setServerPageSelectedIds(ids => [...ids]); return;
      }
      const batches = chunkAppGridSelectionDelta(delta.add, delta.remove);
      if (batches.length === 0) return;
      const run = async () => {
        if (serverBusyRef.current) return;
        setBusy(true); setServerPreview(null); setAllMatchingConfirmOpen(false);
        serverProbeRevision.current += 1; setServerError(null);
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
          setRetryDelta(null); setPageReady(false);
          serverSessionRef.current = next;
          setServerSession(next);
          const visiblePageIds = new Set(pageRows.map((row) => row.id));
          if ([...pageIds.current].every((id) => visiblePageIds.has(id))) {
            setServerPageSelectedIds(rows.map((row) => row.id).filter((id) => visiblePageIds.has(id)));
          }
        } catch (error) {
          setServerError(errorText(error, serverSelection.labels.errorLabel));
          setRetryDelta(() => () => void run()); setServerPageSelectedIds(ids => [...ids]);
          serverProbeRevision.current += 1;
        } finally {
          setBusy(false);
        }
      }; void run();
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
  const matchingLocked = Boolean(serverSelection?.lockMatchingSnapshot && serverAllMatchingCompleted);

  const openServerPreview = async () => {
    const session = serverSessionRef.current;
    if (!serverSelection || !session || retryDelta || serverCommittedRef.current || serverBusyRef.current || serverReadPendingRef.current || resultTotal <= 0) return;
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

  const selectBoundedMatching = async () => {
    if (!boundedMatching || serverSelection || allMatchingLoading || resultTotal <= 0 || resultTotal > boundedMatching.maximum) return;
    const generation = serverReadGeneration.current;
    const query = currentQuery;
    const total = resultTotal;
    setAllMatchingLoading(true);
    setAllMatchingError(null);
    try {
      const rows = await boundedMatching.read(query, total);
      if (generation !== serverReadGeneration.current || !serverOpenRef.current) return;
      const incoming = selectionMap(rows);
      const merged = new Map(checked);
      for (const [id, row] of incoming.map) merged.set(id, row);
      if (incoming.invalidCount || merged.size > boundedMatching.maximum) throw new Error("bounded-selection-limit");
      const error = validateSelection?.([...merged.values()]);
      if (error) { setAllMatchingError(error); return; }
      userSelection.current = false;
      setChecked(merged);
      setConfirmationError(null);
    } catch {
      if (generation === serverReadGeneration.current && serverOpenRef.current) setAllMatchingError(boundedMatching.errorLabel);
    } finally { if (serverOpenRef.current) setAllMatchingLoading(false); }
  };

  const clearSelection = async () => {
    if (serverSelection) {
      const session = serverSessionRef.current;
      if (!session || retryDelta || serverCommittedRef.current || serverBusyRef.current) return;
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
    if (boundedMatching && allMatchingLoading) return;
    setChecked(new Map());
    reread.current.clear();
    setAllMatching(null);
    setConfirmationError(null);
    setAllMatchingError(null);
    setTab("selected");
  };

  const closeDialog = async () => {
    if (!open || (boundedMatching && allMatchingLoading)) return;
    if (!serverSelection) { onClose(); return; }
    if (serverBusyRef.current) return;
    const session = serverSessionRef.current;
    if (serverCommittedRef.current) return; // A confirmed receipt must be acknowledged, not cancelled.
    if (!session) { onClose(); return; }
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
    if (boundedMatching && allMatchingLoading) return;
    if (serverSelection) {
      const session = serverSessionRef.current;
      if (!session || retryDelta || !onConfirmServerSelection || serverBusyRef.current) {
        setServerError(serverSelection.labels.sessionErrorLabel);
        return;
      }
      setBusy(true);
      setServerError(null);
      try {
        const committed = serverCommitReceiptRef.current ?? await serverSelection.adapter.commit(session.selectionId, session.revision);
        serverCommitReceiptRef.current = committed;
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
          <Button type="button" role="tab" aria-selected={tab === "all"} tone={tab === "all" ? "primary" : "ghost"} className="min-h-9 px-3 text-xs" disabled={matchingLocked || serverBusy || Boolean(serverPreview) || Boolean(retryDelta) || serverCommittedRef.current} onClick={() => { if (tab !== "all") { setPageReady(false); serverReadGeneration.current += 1; serverProbeRevision.current += 1; serverReturnedRows.current = null; setTab("all"); } userSelection.current = false; }} data-testid={`${testId}-tab-all`}>
            {allLabel}
          </Button>
          <Button type="button" role="tab" aria-selected={tab === "selected"} tone={tab === "selected" ? "primary" : "ghost"} className="min-h-9 px-3 text-xs" disabled={matchingLocked || serverBusy || Boolean(serverPreview) || Boolean(retryDelta) || serverCommittedRef.current} onClick={() => { if (tab !== "selected") { setPageReady(false); serverReadGeneration.current += 1; serverProbeRevision.current += 1; serverReturnedRows.current = null; setTab("selected"); } userSelection.current = false; }} data-testid={`${testId}-tab-selected`}>
            {selectedLabel} ({count.toLocaleString(culture)})
          </Button>
        </div>

        {serverSelection && onConfirmServerSelection && tab === "all" && !matchingLocked ? (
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
                disabled={resultTotal <= 0 || serverBusy || serverReadPending || Boolean(serverPreview) || Boolean(retryDelta) || serverCommittedRef.current || !serverSession}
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
              <Button type="button" tone="ghost" className="shrink-0 text-xs" disabled={serverBusy || Boolean(serverPreview) || Boolean(retryDelta) || serverCommittedRef.current} onClick={() => void clearSelection()}>
                {serverSelection.labels.clearLabel}
              </Button>
            </div>
          </section>
        ) : null}

        {!serverSelection && boundedMatching && tab === "all" ? (
          <div className="flex flex-wrap items-center gap-2">
            <Button type="button" tone="secondary" data-testid={testId + "-bounded-all"}
              disabled={allMatchingLoading || resultTotal <= 0 || resultTotal > boundedMatching.maximum}
              onClick={() => void selectBoundedMatching()}>{boundedMatching.label}</Button>
            {resultTotal > boundedMatching.maximum && <p className="text-xs text-muted">{boundedMatching.limitLabel}</p>}
          </div>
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
        {serverSelection && retryDelta && serverSelection.labels.retryLabel ? <Button type="button" disabled={serverBusy} onClick={retryDelta}>{serverSelection.labels.retryLabel}</Button> : null}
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
          inert={Boolean((boundedMatching && allMatchingLoading) || (serverSelection && (serverBusy || serverPreview || retryDelta || serverCommittedRef.current)))}
          onPointerDown={(event) => {
            if ((event.target as Element).closest(".ag-selection-checkbox")) userSelection.current = true;
          }}
        >
          {matchingLocked || (serverSelection && (!open || !serverSession)) ? null : tab === "all" ? (
            <AppDataGrid
              {...allGrid}
              culture={culture}
              key={pickerOptions ? "picker-all" : undefined}
              rowCountNoun={rowNoun}
              selectedRowIds={selectedIds}
              defaultQuery={pickerOptions ? pickerQuery : undefined}
              capabilities={pickerOptions ? pickerCapabilities : undefined}
              refreshToken={serverSelection ? serverSession?.revision : undefined}
              pickerOptions={effectivePickerOptions}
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
              capabilities={pickerOptions ? pickerCapabilities : undefined}
              refreshToken={serverSelection ? serverSession?.revision : undefined}
              pickerOptions={effectivePickerOptions}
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
                disabled={serverBusy || Boolean(serverPreview) || Boolean(retryDelta) || serverCommittedRef.current}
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
              disabled={Boolean(boundedMatching && allMatchingLoading) || Boolean(pickerOptions?.single && count > 1) || serverBusy || Boolean(serverSelection && (!serverSession || !onConfirmServerSelection || serverPreview || retryDelta))}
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
