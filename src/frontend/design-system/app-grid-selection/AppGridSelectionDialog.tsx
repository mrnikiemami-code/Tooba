"use client";

import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import type { GridServerQuery } from "../data-grid/types.ts";
import { AppDataGrid } from "../app-data-grid/AppDataGrid.tsx";
import { createClientGridQueryAdapter, useLegacyAdminGridDirectProps } from "../app-data-grid/legacy-grid-adapters.ts";
import { Button } from "../primitives/core.tsx";
import { Dialog, MessageBox, ToastRegion } from "../primitives/overlays.tsx";
import { ServerAllMatchingPanels } from "./ServerAllMatchingPanels.tsx";
import { legacyResourceLocaleForCulture } from "../../lib/i18n/locale.ts";
import {
  chunkAppGridSelectionDelta,
  createAppGridSelectionFilterSnapshot,
  createAppGridSelectionOperationKey,
  getAppGridSelectionPageDelta,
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
type PendingSelectionIntent<T> = { generation: number; pageIds: string[]; desired: string[] };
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
  readOnly,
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
  const [selectionNotice, setSelectionNotice] = useState<string | null>(null);
  useEffect(() => {
    if (!open || !selectionNotice) return;
    const timer = window.setTimeout(() => setSelectionNotice(null), 3500);
    return () => window.clearTimeout(timer);
  }, [open, selectionNotice]);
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
  const [candidateRefresh, setCandidateRefresh] = useState(0);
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
  const [serverSyncing, setServerSyncing] = useState(false);
  const serverAckedPageRef = useRef<string[]>([]);
  const serverPageSelectedRef = useRef<string[]>([]);
  const pendingIntentRef = useRef<PendingSelectionIntent<T> | null>(null);
  const failedIntentRef = useRef<PendingSelectionIntent<T> | null>(null);
  const lastAttemptRef = useRef<PendingSelectionIntent<T> | null>(null);
  const flushRef = useRef<Promise<void> | null>(null);
  const retryDeltaRef = useRef<(() => void) | null>(null);
  const tabRef = useRef(tab);
  tabRef.current = tab;
  const updatePageSelected = (ids: string[]) => { serverPageSelectedRef.current = ids; setServerPageSelectedIds(ids); };
  const [gridAppliedSelection, setGridAppliedSelection] = useState<string[]>([]);
  const updateAckedPage = (ids: string[]) => { serverAckedPageRef.current = ids; updatePageSelected(ids); setGridAppliedSelection(ids); };
  const updateRetryDelta = (value: (() => void) | null) => { retryDeltaRef.current = value; setRetryDelta(value === null ? null : () => value); };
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
      setSelectionNotice(null);
      setResultTotal(0);
      setCandidateRefresh(0);
      setServerSession(null);
      setServerPageSelectedIds([]);
      setServerError(null);
      setBusy(Boolean(serverSelection));
      setPageReady(false);
      setReadPending(false);
      setServerPreview(null); updateRetryDelta(null); pendingIntentRef.current = null; failedIntentRef.current = null; lastAttemptRef.current = null; updateAckedPage([]);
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
      updateAckedPage([]);
      pendingIntentRef.current = null; failedIntentRef.current = null; lastAttemptRef.current = null; updateRetryDelta(null);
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
      setServerSession(snapshot); setServerAllMatchingCompleted(snapshot.matchingSnapshotLocked === true);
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
        updateAckedPage([]);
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
        if (serverSelection.stableCandidatePage) await flushPendingSelection();
        const session = serverSessionRef.current;
        if (!session) throw new Error(serverErrorLabel ?? emptyLabel);
        const generation = ++serverReadGeneration.current;
        serverProbeRevision.current += 1;
        setPageReady(false);
        setReadPending(true);
        updateAckedPage([]);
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
      updateAckedPage([]);
      if (tab === "selected") {
        updateAckedPage(rowIds);
        setPageReady(true);
      } else if (rowIds.length > 0) {
        void serverAdapter.probe(session.selectionId, rowIds).then((selectedIds) => {
          if (probeRevision === serverProbeRevision.current) {
            updateAckedPage([...new Set(selectedIds)]);
            setPageReady(true);
          }
        }).catch(error => {
          if (probeRevision === serverProbeRevision.current && serverErrorLabel) {
            setServerError(errorText(error, serverErrorLabel));
          }
        });
      } else {
        updateAckedPage([]);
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
      rowSelection: !readOnly,
      advancedFilter: !readOnly,
      savedViews: false,
      columnManager: false,
      csvExport: false,
      excelExport: false,
    }),
    [readOnly],
  );
  const selectedIds = useMemo(
    () => serverSelection ? serverPageSelectedIds : [...checked.keys()],
    [checked, serverPageSelectedIds, serverSelection],
  );
  // Cooperative checkbox state for server-backed candidates: ordinary deltas are owned optimistically by the
  // grid (never reconciled mid-typing), while external membership loads (probe, bulk, clear, page change)
  // still apply authoritative IDs through the grid prop.
  const gridSelectedIds = serverSelection?.stableCandidatePage ? (readOnly ? [] : gridAppliedSelection) : (readOnly ? [] : selectedIds);

  const selectionPageDelta = (baseIds: readonly string[], desiredIds: readonly string[], pageIdSet: ReadonlySet<string>) => {
    const base = baseIds.filter((id) => pageIdSet.has(id));
    const baseSet = new Set(base);
    const desiredSet = new Set(desiredIds.filter((id) => pageIdSet.has(id)));
    return { add: [...desiredSet].filter((id) => !baseSet.has(id)), remove: base.filter((id) => !desiredSet.has(id)), desired: [...desiredSet] };
  };

  /** Serialize ordinary selection writes: coalesce rapid intent, keep the toolbar stable, acknowledge authoritative revisions. */
  const flushPendingSelection = (): Promise<void> => {
    if (flushRef.current) return flushRef.current;
    let release!: () => void;
    const gate = new Promise<void>((resolve) => { release = resolve; });
    flushRef.current = gate;
    void (async () => {
      if (pendingIntentRef.current) setServerSyncing(true);
      try {
        while (pendingIntentRef.current) {
          const intent = pendingIntentRef.current;
          pendingIntentRef.current = null;
          lastAttemptRef.current = intent;
          const adapter = serverSelection?.adapter;
          const session = serverSessionRef.current;
          if (!adapter || !session || !serverOpenRef.current || serverCommittedRef.current || !serverSelection) break;
          if (intent.generation !== serverReadGeneration.current) continue;
          const pageIdSet = new Set(intent.pageIds);
          const delta = selectionPageDelta(serverAckedPageRef.current, intent.desired, pageIdSet);
          if (delta.add.length === 0 && delta.remove.length === 0) {
            serverAckedPageRef.current = delta.desired;
            updatePageSelected(delta.desired);
            lastAttemptRef.current = null;
            continue;
          }
          setServerError(null);
          let next = session;
          for (const batch of chunkAppGridSelectionDelta(delta.add, delta.remove)) {
            next = await adapter.applyDelta(next.selectionId, next.revision, batch.add, batch.remove);
            serverSessionRef.current = next;
            setServerSession(next);
          }
          const latest = pendingIntentRef.current as PendingSelectionIntent<T> | null;
          const currentIds = new Set(pageIds.current);
          const samePage = intent.generation === serverReadGeneration.current && currentIds.size === pageIdSet.size && intent.pageIds.every((id) => currentIds.has(id));
          if (samePage) {
            // Only the intent we actually sent is acknowledged; newer rapid intent stays pending for the next write.
            const acked = delta.desired.filter((id) => currentIds.has(id));
            serverAckedPageRef.current = acked;
            const displayed = latest && latest.generation === intent.generation ? latest.desired.filter((id) => currentIds.has(id)) : acked;
            updatePageSelected(displayed);
            if (serverSelection.stableCandidatePage && tabRef.current === "all") setPageReady(true);
          } else {
            serverAckedPageRef.current = [];
            updatePageSelected([]);
            if (serverSelection.stableCandidatePage) setCandidateRefresh((value) => value + 1);
          }
          lastAttemptRef.current = null;
        }
      } catch (error) {
        const failed = pendingIntentRef.current ?? lastAttemptRef.current;
        lastAttemptRef.current = null;
        pendingIntentRef.current = null;
        if (failed) updatePageSelected(serverAckedPageRef.current.filter((id) => failed.pageIds.includes(id)));
        setServerError(errorText(error, serverSelection?.labels.errorLabel ?? ""));
        failedIntentRef.current = failed;
        updateRetryDelta(() => {
          updateRetryDelta(null);
          if (failedIntentRef.current) {
            pendingIntentRef.current = failedIntentRef.current;
            failedIntentRef.current = null;
            void flushPendingSelection();
          }
        });
      } finally {
        flushRef.current = null;
        setServerSyncing(false);
        if (pendingIntentRef.current && !retryDeltaRef.current) void flushPendingSelection();
        release();
      }
    })();
    return gate;
  };

  const onQueryPageSelection = (rows: T[], pageRows: T[]) => {
    setConfirmationError(null);
    if (serverSelection) {
      const session = serverSessionRef.current;
      const locked = !session || retryDelta || serverBusyRef.current || !serverPageReadyRef.current || serverReadPendingRef.current || serverPreview || serverCommittedRef.current || (serverSelection.lockMatchingSnapshot && serverAllMatchingCompleted);
      if (locked) { updatePageSelected([...serverPageSelectedRef.current]); return; }
      if (pageRows.length !== pageIds.current.size || pageRows.some((row) => !pageIds.current.has(row.id))) return;
      const delta = selectionPageDelta(serverAckedPageRef.current, rows.map((row) => row.id), pageIds.current);
      const limit = serverSelection.explicitLimit;
      if (limit && session.selectedCount + delta.add.length - delta.remove.length > limit.maximum) {
        setServerError(limit.label ?? serverSelection.labels.errorLabel);
        updatePageSelected([...serverPageSelectedRef.current]);
        return;
      }
      if (!serverSelection.stableCandidatePage) {
        // Preserved serial path for consumers that did not opt into stable candidate pages.
        const batches = chunkAppGridSelectionDelta(delta.add, delta.remove);
        if (batches.length === 0) return;
        const run = async () => {
          if (serverBusyRef.current) return;
          setBusy(true); setServerPreview(null); setAllMatchingConfirmOpen(false);
          serverProbeRevision.current += 1; setServerError(null);
          const pageGeneration = serverReadGeneration.current;
          try {
            let next = session;
            for (const batch of batches) next = await serverSelection.adapter.applyDelta(next.selectionId, next.revision, batch.add, batch.remove);
            updateRetryDelta(null); setPageReady(false);
            serverSessionRef.current = next; setServerSession(next);
            const visiblePageIds = new Set(pageRows.map((row) => row.id));
            const samePage = pageGeneration === serverReadGeneration.current && pageIds.current.size === visiblePageIds.size && [...pageIds.current].every((id) => visiblePageIds.has(id));
            if (samePage) {
              const acked = rows.map((row) => row.id).filter((id) => visiblePageIds.has(id));
              serverAckedPageRef.current = acked;
              updatePageSelected(acked);
            }
          } catch (error) {
            setServerError(errorText(error, serverSelection.labels.errorLabel));
            updateRetryDelta(() => () => void run());
            updatePageSelected([...serverPageSelectedRef.current]);
            serverProbeRevision.current += 1;
          } finally { setBusy(false); }
        };
        void run();
        return;
      }
      pendingIntentRef.current = { generation: serverReadGeneration.current, pageIds: [...pageIds.current], desired: delta.desired };
      failedIntentRef.current = null;
      updatePageSelected(delta.desired);
      void flushPendingSelection();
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
  const feedbackError = serverError ?? allMatchingError ?? confirmationError ?? (invalidInitialSelectionCount > 0 ? invalidInitialSelectionLabel(invalidInitialSelectionCount) : null);
  const dismissFeedback = () => {
    if (serverBusyRef.current || allMatchingLoading) return;
    if (serverError) setServerError(null);
    else if (allMatchingError) setAllMatchingError(null);
    else if (confirmationError) setConfirmationError(null);
    else setInvalidInitialSelectionCount(0);
  };

  const openServerPreview = async () => {
    if (serverSelection?.stableCandidatePage) await flushPendingSelection();
    const session = serverSessionRef.current;
    if (!serverSelection || !session || serverAllMatchingCompleted || retryDelta || serverCommittedRef.current || serverBusyRef.current || serverReadPendingRef.current || resultTotal <= 0) return;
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
    if (serverSelection?.stableCandidatePage) await flushPendingSelection();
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
        updateAckedPage([]);
        setServerAllMatchingCompleted(true);
        setCandidateRefresh(value => value + 1);
        setSelectionNotice(serverSelection.labels.completedLabel(next.selectedCount));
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
    if (!allMatchingAction || allMatching) return;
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
      setSelectionNotice(`${allMatchingAction.completedLabel(result.selectedCount)} — ${allMatchingAction.previewOnlyLabel}`);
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
    setSelectionNotice(null);
    if (serverSelection) {
      if (retryDelta || serverCommittedRef.current || serverBusyRef.current) return;
      setBusy(true);
      setServerError(null);
      try {
        if (serverSelection.stableCandidatePage) await flushPendingSelection();
        if (serverCommittedRef.current) return;
        const session = serverSessionRef.current;
        if (!session) return;
        const next = await serverSelection.adapter.clear(session.selectionId, session.revision);
        serverSessionRef.current = next;
        setServerSession(next);
        setServerPreview(null);
        setAllMatchingConfirmOpen(false);
        setPageReady(false);
        updateAckedPage([]);
        pendingIntentRef.current = null; failedIntentRef.current = null; lastAttemptRef.current = null; updateRetryDelta(null);
        setServerAllMatchingCompleted(false);
        setCandidateRefresh(value => value + 1);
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
    if (serverCommittedRef.current) return; // A confirmed receipt must be acknowledged, not cancelled.
    setBusy(true);
    setServerError(null);
    try {
      if (serverSelection.stableCandidatePage) await flushPendingSelection();
      const session = serverSessionRef.current;
      if (serverCommittedRef.current) return;
      if (!session) { onClose(); return; }
      await serverSelection.adapter.cancel(session.selectionId, session.revision);
      pendingIntentRef.current = null; failedIntentRef.current = null; lastAttemptRef.current = null; updateRetryDelta(null);
      serverSessionRef.current = null;
      setServerSession(null);
      onClose();
    } catch (error) { setServerError(errorText(error, serverSelection.labels.errorLabel)); }
    finally { setBusy(false); }
  };

  const confirm = async () => {
    if (boundedMatching && allMatchingLoading) return;
    if (serverSelection) {
      if (retryDelta || !onConfirmServerSelection || serverBusyRef.current) {
        setServerError(serverSelection.labels.sessionErrorLabel);
        return;
      }
      setBusy(true);
      setServerError(null);
      try {
        // Confirm awaits acknowledged pending changes; a failed write stays open for explicit retry.
        if (serverSelection.stableCandidatePage) {
          await flushPendingSelection();
          if (pendingIntentRef.current || failedIntentRef.current) return;
        }
        const session = serverSessionRef.current;
        if (!session) { setServerError(serverSelection.labels.sessionErrorLabel); return; }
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

  const switchTab = (next: "all" | "selected") => {
    if (tab === next) return;
    const apply = () => {
      setPageReady(false);
      serverReadGeneration.current += 1;
      serverProbeRevision.current += 1;
      serverReturnedRows.current = null;
      setTab(next);
      userSelection.current = false;
    };
    if (serverSelection?.stableCandidatePage) {
      // Explicit ordering: acknowledged selection writes finish before the tab's read starts.
      void flushPendingSelection().then(apply, apply);
      return;
    }
    apply();
  };

  return (
    <Dialog open={open} onClose={() => void closeDialog()} title={title} showCloseButton={false} size="2xl" contained>
      <div className="flex min-h-0 flex-1 flex-col gap-3" data-testid={testId} data-app-grid-contained="" dir={direction} lang={culture}>
        {description ? <p className="text-xs text-muted">{description}</p> : null}

        {!readOnly ? <div className="flex shrink-0 flex-wrap items-center gap-2" role="tablist" aria-label={title}>
          <Button type="button" role="tab" aria-selected={tab === "all"} tone={tab === "all" ? "primary" : "ghost"} className="min-h-9 px-3 text-xs" disabled={matchingLocked || serverBusy || Boolean(serverPreview) || Boolean(retryDelta) || serverCommittedRef.current} onClick={() => switchTab("all")} data-testid={`${testId}-tab-all`}>
            {allLabel}
          </Button>
          <Button type="button" role="tab" aria-selected={tab === "selected"} tone={tab === "selected" ? "primary" : "ghost"} className="min-h-9 px-3 text-xs" disabled={matchingLocked || serverBusy || Boolean(serverPreview) || Boolean(retryDelta) || serverCommittedRef.current} onClick={() => switchTab("selected")} data-testid={`${testId}-tab-selected`}>
            {selectedLabel} ({count.toLocaleString(culture)})
          </Button>
        </div> : null}

        {serverSelection && !readOnly ? (
          <ServerAllMatchingPanels
            testId={testId} labels={serverSelection.labels} currentQuery={currentQuery} resultTotal={resultTotal}
            session={serverSession} preview={serverPreview} showAction={Boolean(onConfirmServerSelection && tab === "all" && !matchingLocked)}
            confirmationOpen={open && allMatchingConfirmOpen && !feedbackError} completed={serverAllMatchingCompleted}
            busy={serverBusy} readPending={serverReadPending} locked={Boolean(retryDelta) || serverCommittedRef.current}
            onPreview={() => void openServerPreview()} onConfirm={() => void selectAllMatching()}
            onCancelPreview={() => { setAllMatchingConfirmOpen(false); setServerPreview(null); }}
            onClear={() => void clearSelection()}
          />
        ) : null}

        {!readOnly && !serverSelection && boundedMatching && tab === "all" ? (
          <div className="flex flex-wrap items-center gap-2">
            <Button type="button" tone="secondary" data-testid={testId + "-bounded-all"}
              disabled={allMatchingLoading || resultTotal <= 0 || resultTotal > boundedMatching.maximum}
              onClick={() => void selectBoundedMatching()}>{boundedMatching.label}</Button>
            {resultTotal > boundedMatching.maximum && <p className="text-xs text-muted">{boundedMatching.limitLabel}</p>}
          </div>
        ) : null}
        {!readOnly && !serverSelection && allMatchingAction && onConfirmSelection && (tab === "all" || allMatching) ? (
          <div className="flex shrink-0 flex-wrap items-center justify-between gap-2" data-testid={`${testId}-all-matching-action`}>
            <div className="min-w-0 text-sm">
              {allMatching ? (
                <div data-testid={`${testId}-all-matching-selected`}>
                  <p className="font-medium">{allMatchingAction.completedLabel(allMatching.selectedCount)}</p>
                  <p className="text-xs text-muted">{allMatchingAction.previewOnlyLabel}</p>
                </div>
              ) : (
                <><p className="font-medium">{allMatchingAction.resultCountLabel(resultTotal)}</p>
                {allMatchingAction.description(resultTotal) ? <p className="text-xs text-muted">{allMatchingAction.description(resultTotal)}</p> : null}</>
              )}
            </div>
            {allMatching ? (
              <Button type="button" tone="danger" disabled={allMatchingLoading} onClick={() => { setAllMatching(null); setSelectionNotice(null); }} data-testid={`${testId}-clear-all-matching`}>
                {allMatchingAction.clearLabel}
              </Button>
            ) : (
              <Button type="button" tone="primary" disabled={resultTotal <= 0 || allMatchingLoading}
                onClick={() => { setAllMatchingConfirmOpen(true); setAllMatchingError(null); }}
                data-testid={`${testId}-select-all-matching`}>
                {allMatchingAction.label}
              </Button>
            )}
          </div>
        ) : null}

        {!readOnly && !serverSelection && allMatchingAction ? (
          <MessageBox tone="warning" open={open && allMatchingConfirmOpen && !feedbackError}
            title={allMatchingAction.confirmationTitle}
            text={allMatchingAction.confirmationDescription(resultTotal)}
            testId={`${testId}-all-matching-confirmation`}
            onClose={() => { if (!allMatchingLoading) setAllMatchingConfirmOpen(false); }}
            actions={<>
              <Button type="button" tone="secondary" disabled={allMatchingLoading} onClick={() => setAllMatchingConfirmOpen(false)}>{allMatchingAction.cancelLabel}</Button>
              <Button type="button" tone="primary" disabled={allMatchingLoading} onClick={() => void selectAllMatching()}>{allMatchingLoading ? allMatchingAction.processingLabel : allMatchingAction.confirmLabel}</Button>
            </>}
          />
        ) : null}

        <MessageBox tone="danger" open={open && Boolean(feedbackError)} title={title} text={feedbackError ?? ""}
          closeLabel={cancelLabel} testId={`${testId}-feedback`} onClose={dismissFeedback} />
        <ToastRegion message={open && !feedbackError ? selectionNotice : null} />
        {serverSelection && retryDelta && serverSelection.labels.retryLabel ? <Button type="button" disabled={serverBusy} onClick={retryDelta}>{serverSelection.labels.retryLabel}</Button> : null}
        {serverSelection && !serverSession && !serverBusy && serverSelection.labels.retryLabel ? (
          <Button type="button" onClick={() => setServerBeginAttempt(attempt => attempt + 1)}>
            {serverSelection.labels.retryLabel}
          </Button>
        ) : null}

        <div
          className="min-h-0 flex-1 overflow-auto overscroll-contain"
          data-testid={`${testId}-grid`}
          inert={Boolean((boundedMatching && allMatchingLoading) || (serverSelection && (serverBusy || serverPreview || retryDelta || serverCommittedRef.current)))}
          onPointerDown={(event) => {
            if ((event.target as Element).closest(".ag-selection-checkbox")) userSelection.current = true;
          }}
        >
          {!open || matchingLocked || (serverSelection && !serverSession) ? null : (readOnly || tab === "all") ? (
            <AppDataGrid
              {...allGrid}
              autoHeight
              culture={culture}
              key={pickerOptions ? "picker-all" : undefined}
              rowCountNoun={rowNoun}
              selectedRowIds={gridSelectedIds}
              defaultQuery={pickerOptions ? pickerQuery : undefined}
              capabilities={pickerOptions ? pickerCapabilities : undefined}
              refreshToken={readOnly?.refreshToken ?? (serverSelection ? (serverSelection.stableCandidatePage ? candidateRefresh : serverSession?.revision) : undefined)}
              pickerOptions={effectivePickerOptions}
              onUserSelectionChanged={!readOnly && pickerOptions ? onQueryPageSelection : undefined}
              onSelectionChanged={!readOnly && !pickerOptions ? onSelectionChanged : undefined}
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
              autoHeight
              culture={culture}
              key={pickerOptions ? "picker-selected" : undefined}
              rowCountNoun={rowNoun}
              selectedRowIds={gridSelectedIds}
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

        <div className="flex shrink-0 flex-wrap items-center justify-between gap-2 border-t border-border pt-3">
          {readOnly ? (
            <span className="text-xs text-muted" data-testid={`${testId}-total-count`}>{readOnly.countLabel ? readOnly.countLabel(resultTotal) : String(resultTotal)}</span>
          ) : (
          <span className="text-xs text-muted" data-testid={`${testId}-count`}>
            {serverSelection?.stableCandidatePage ? <span aria-live="polite" aria-label={serverSyncing ? serverSelection.labels.processingLabel : undefined} data-testid={`${testId}-syncing`} data-active={serverSyncing ? "true" : "false"} className={`me-1 inline-block size-2 align-middle rounded-full ${serverSyncing ? "bg-primary" : "bg-transparent"}`} /> : null}
            {selectedLabel}: {count.toLocaleString(culture)}
            {!serverSelection && allMatching ? ` · ${allMatchingAction?.completedLabel(allMatching.selectedCount) ?? ""}` : ""}
          </span>
          )}
          <div className="flex gap-2">
            {readOnly ? (
              <Button type="button" tone="secondary" onClick={() => void closeDialog()} data-testid={`${testId}-close`}>{readOnly.closeLabel ?? cancelLabel}</Button>
            ) : null}
            {!readOnly && serverSelection?.stableCandidatePage ? (
              <Button
                type="button"
                tone="danger"
                data-testid={`${testId}-clear`}
                disabled={count <= 0 || serverAllMatchingCompleted || serverBusy || Boolean(serverPreview) || Boolean(retryDelta) || serverCommittedRef.current}
                onClick={() => void clearSelection()}
              >
                {serverSelection.labels.clearLabel}
              </Button>
            ) : null}
            {!readOnly && (serverSelection ? !serverSelection.stableCandidatePage && count > 0 && !serverAllMatchingCompleted : Boolean(clearLabel && count > 0)) ? (
              <Button
                type="button"
                tone="danger"
                disabled={serverBusy || Boolean(serverPreview) || Boolean(retryDelta) || serverCommittedRef.current}
                onClick={() => void clearSelection()}
              >
                {serverSelection ? serverSelection.labels.clearLabel : clearLabel}
              </Button>
            ) : null}
            {!readOnly ? <Button type="button" tone="secondary" disabled={serverBusy} onClick={() => void closeDialog()} data-testid={`${testId}-cancel`}>
              {cancelLabel}
            </Button> : null}
            {!readOnly ? <Button
              type="button"
              disabled={Boolean(boundedMatching && allMatchingLoading) || Boolean(pickerOptions?.single && count > 1) || serverBusy || Boolean(serverSelection && (!serverSession || !onConfirmServerSelection || serverPreview || retryDelta))}
              onClick={() => void confirm()}
              data-testid={`${testId}-confirm`}
            >
              {serverBusy && serverSelection ? serverSelection.labels.processingLabel : confirmLabel}
            </Button> : null}
          </div>
        </div>
      </div>
    </Dialog>
  );
}
