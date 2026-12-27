"use client";

import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { AgGridReact } from "ag-grid-react";
import {
  AllCommunityModule,
  ModuleRegistry,
  type ColDef,
  type ColumnState,
  type FilterChangedEvent,
  type GridApi,
  type GridReadyEvent,
  type SortChangedEvent,
} from "ag-grid-community";
import "ag-grid-community/styles/ag-grid.css";
import "ag-grid-community/styles/ag-theme-quartz.css";
import "./theme.css";

import { FileDown, FileSpreadsheet, Filter, FilterX } from "lucide-react";
import { Button } from "../primitives/core";
import { moveColumn } from "../data-grid/serialize";
import type {
  AdvancedFilterExpression,
  GridBulkAction,
  GridColumnLayout,
  GridFilterValue,
  GridQueryAdapter,
  GridServerQuery,
  SavedGridView,
  SavedViewStore,
} from "../data-grid/types";
import { isFilterActive } from "../data-grid/serialize";
import { DEFAULT_GRID_QUERY } from "./grid-query-mapper";
import { AppGridPaginationFooter } from "./AppGridPaginationFooter.tsx";
import { gridPaginationWindow } from "./pagination-window";
import { filterChipLabel, fromAgFilterModel } from "./ag-filter-mapper";
import {
  activeAdvancedConditions,
  createAdvancedCondition,
  normalizeAdvancedFilterExpression,
} from "./advanced-filter-expression";
import { AdvancedFilterBuilder } from "./AdvancedFilterBuilder";
import { AdvancedFilterDrawer } from "./AdvancedFilterDrawer";
import { ColumnManagerDrawer } from "./ColumnManagerDrawer";
import { SavedViewsToolbar } from "./SavedViewsToolbar";
import { GridBulkToolbarActions } from "./GridBulkToolbarActions";
import { GridBulkFooterActions } from "./GridBulkFooterActions";
import {
  agFilterModelForSavedView,
  buildAgColumnApplyState,
  captureColumnLayoutFromApi,
  mergeSavedViewFilters,
  prepareSavedViewForPersistence,
  sanitizeSavedView,
  type SavedViewSanitizeContext,
} from "./saved-view-state";
import type { AppGridFilterColumnDef } from "./filter-column-def";
import { buildAgGridLocaleText, resolveGridLocale, gridResourcesFor } from "./locale-text";
import { exportRowsToCsv, exportRowsToXlsx } from "./export";
import { COLUMN_FILTER_APPLY_PARAMS, filtersEqual, shouldCommitGridQuery } from "./filter-commit";
import { commitSearchQuery } from "./search-commit";
import { isSelectedViewDirty, resolveViewApplyQuery } from "./saved-view-dirty";
import type { StatusFilterOption } from "./status-header-filter-panel";
import { AppColumnHeader } from "./app-column-header";
import { gridTooltipText } from "./use-overflow-tooltip";
import { useHeaderRefreshOnFilters } from "./use-header-refresh.ts";
import { resolveAppGridCapabilities, type AppGridCapabilities } from "./app-grid-capabilities";
import { assertGridServerPage } from "./grid-page-contract";
import type { LocaleKey } from "./locale-text";

ModuleRegistry.registerModules([AllCommunityModule]);

export interface AppDataGridProps<T extends { id: string }> {
  /** شناسه پایدار گرید — برای Saved View isolation و telemetry (مثلاً grid.admin.products) */
  gridId?: string;
  columnDefs: ColDef<T>[];
  queryAdapter: GridQueryAdapter<T>;
  locale?: "fa" | "en";
  culture?: string;
  direction?: "rtl" | "ltr";
  capabilities?: AppGridCapabilities;
  /** اسم موجودیت در footer صفحه‌بندی */
  rowCountNoun?: { fa: string; en: string };
  /** override پیام‌های toolbar/drawer بدون fork CSS */
  messageOverrides?: Partial<Record<LocaleKey, string>>;
  savedViewStore?: SavedViewStore;
  bulkActions?: GridBulkAction<T>[];
  bulkActionsPlacement?: "both" | "toolbar";
  deselectRowIds?: readonly string[];
  getExportRow?: (row: T) => string[];
  exportHeaders?: string[];
  exportFilenameBase?: string;
  /** فیلتر پیشرفته Community-safe (کشو) — enum/status/date جلالی و غیره */
  advancedFilterColumns?: AppGridFilterColumnDef[];
  /** پرس‌وجوی پیش‌فرض برای restore system default */
  defaultQuery?: GridServerQuery;
  /** ستون‌هایی که فیلتر app-owned دارند (خارج از AG popup) */
  externalFilterFields?: string[];
  /** گزینه‌های فیلتر وضعیت برای header filter */
  statusFilterOptions?: StatusFilterOption[];
  /** برچسب صادقانه: انتخاب فقط صفحهٔ جاری */
  pageSelectionOnly?: boolean;
  /** Optional controlled selection retention for reusable selection dialogs. */
  selectedRowIds?: readonly string[];
  pickerOptions?: { pageSize: number; single?: boolean; searchDebounceMs: number; onSearchDraft?: () => void };
  onUserSelectionChanged?: (rows: T[], pageRows: T[]) => void;
  onSelectionChanged?: (rows: T[]) => void;
  onRowsChanged?: (rows: T[]) => void;
  refreshToken?: number;
  /** Authorization/list scope; old rows must vanish synchronously without remounting the grid. */
  dataScopeKey?: string;
  /**
   * TB-266: ارتفاع ردیف برای گریدهایی که سلولشان بیش از یک عنصر تک‌خطی دارد. پیش‌فرض ۵۶ (و ۵۲ در موبایل) برای
   * یک برچسب کوتاه کافی است، اما ارتفاع ثابت باعث بریدگی عمودی محتوا می‌شود؛ این گزینه فقط همان گرید را
   * بلندتر می‌کند و رفتار گریدهای دیگر را تغییر نمی‌دهد.
   */
  rowHeight?: number;
  /**
   * «autoHeight» گرید را به ارتفاع محتوا می‌کشد تا ناحیهٔ اسکرولِ بیرونی (مثلاً بدنهٔ دیالوگ
   * تک‌اسکروله) تنها اسکرول‌کننده باشد؛ هرگز دو اسکرول تودرتو نمی‌سازد.
   */
  autoHeight?: boolean;
}

const GRID_ROW_HEIGHT = 56;
const GRID_HEADER_HEIGHT = 48;

/**
 * گرید reusable مبتنی بر AG Grid Community با قرارداد GridServerQuery/project.
 * AG Grid state به queryAdapter نگاشت می‌شود؛ backend مدل خام AG Grid نمی‌بیند.
 */
export function AppDataGrid<T extends { id: string }>({
  gridId,
  columnDefs,
  queryAdapter,
  locale = "fa",
  culture = locale === "fa" ? "fa-IR" : "en-US",
  direction = "rtl",
  capabilities: capabilitiesInput,
  rowCountNoun,
  messageOverrides,
  savedViewStore,
  bulkActions = [],
  bulkActionsPlacement = "both",
  deselectRowIds,
  getExportRow,
  exportHeaders = [],
  exportFilenameBase = "export",
  advancedFilterColumns = [],
  pageSelectionOnly = true,
  selectedRowIds,
  pickerOptions,
  onUserSelectionChanged,
  onSelectionChanged,
  onRowsChanged,
  refreshToken,
  dataScopeKey,
  defaultQuery = DEFAULT_GRID_QUERY,
  externalFilterFields = [],
  statusFilterOptions = [],
  rowHeight = GRID_ROW_HEIGHT,
  autoHeight = false,
}: AppDataGridProps<T>) {
  const capabilities = useMemo(() => resolveAppGridCapabilities(capabilitiesInput), [capabilitiesInput]);
  const messages = useMemo(
    () => ({ ...resolveGridLocale(culture), ...messageOverrides }) as Record<LocaleKey, string>,
    [culture, messageOverrides],
  );
  const localeText = useMemo(() => buildAgGridLocaleText(culture), [culture]);
  const [query, setQuery] = useState<GridServerQuery>(DEFAULT_GRID_QUERY);
  const [loadedRows, setRows] = useState<T[]>([]);
  const [loadedTotal, setTotal] = useState(0);
  const [resultScope, setResultScope] = useState(dataScopeKey);
  const [pending, setLoading] = useState(true);
  const [loadErrorText, setError] = useState<string | undefined>();
  const scopeCurrent = resultScope === dataScopeKey;
  const emptyRows = useMemo<T[]>(() => [], []);
  const rows = scopeCurrent ? loadedRows : emptyRows;
  const total = scopeCurrent ? loadedTotal : 0;
  const loading = pending || !scopeCurrent;
  const error = scopeCurrent ? loadErrorText : undefined;
  const resultScopeRef = useRef(resultScope);
  resultScopeRef.current = resultScope;
  const scopeRef = useRef(dataScopeKey);
  scopeRef.current = dataScopeKey;
  const [searchInput, setSearchInput] = useState("");
  const [loadedSelection, setSelected] = useState<T[]>([]);
  const selected = scopeCurrent ? loadedSelection : emptyRows;
  useEffect(() => { setSelected(emptyRows); }, [dataScopeKey, emptyRows]);
  const [savedViews, setSavedViews] = useState<SavedGridView[]>([]);
  const [defaultViewId, setDefaultViewId] = useState<string | null>(null);
  const [activeViewId, setActiveViewId] = useState<string | null>(null);
  const [filtersOpen, setFiltersOpen] = useState(false);
  const [draftAdvancedFilter, setDraftAdvancedFilter] = useState<AdvancedFilterExpression>(
    DEFAULT_GRID_QUERY.advancedFilter ?? { conditions: [], connectors: [] },
  );
  const [columnsOpen, setColumnsOpen] = useState(false);
  const [columnManagerState, setColumnManagerState] = useState<ColumnState[]>([]);
  const [layoutRevision, setLayoutRevision] = useState(0);
  const gridApiRef = useRef<GridApi<T> | null>(null);
  const abortRef = useRef<AbortController | null>(null);
  const [popupParent, setPopupParent] = useState<HTMLElement | null>(null);
  const gridShellRef = useRef<HTMLDivElement>(null);
  const queryRef = useRef(query);
  queryRef.current = query;
  const refreshTokenRef = useRef(refreshToken);
  useEffect(() => {
    if (!deselectRowIds?.length) return;
    for (const id of deselectRowIds) gridApiRef.current?.getRowNode(id)?.setSelected(false);
    setSelected(current => current.filter(row => !deselectRowIds.includes(row.id)));
  }, [deselectRowIds]);
  const suppressGridEventsRef = useRef(false);
  const defaultLayoutRef = useRef<GridColumnLayout | null>(null);

  const defaultColumnIds = useMemo(
    () => columnDefs.map((col) => col.colId ?? col.field).filter((id): id is string => Boolean(id)),
    [columnDefs],
  );

  const columnLabels = useMemo(() => {
    const labels: Record<string, string> = {};
    for (const col of columnDefs) {
      const id = col.colId ?? col.field;
      if (id) {
        labels[id] = col.headerName ?? id;
      }
    }
    return labels;
  }, [columnDefs]);

  const activeFilterEntries = useMemo(() => {
    const columnEntries = Object.entries(query.filters).filter(([, value]) => isFilterActive(value));
    const advancedEntries = activeAdvancedConditions(query.advancedFilter).map(
      (condition) => [condition.id, condition.value, condition.field] as const,
    );
    return { columnEntries, advancedEntries };
  }, [query.filters, query.advancedFilter]);

  const activeFilterCount =
    activeFilterEntries.columnEntries.length + activeFilterEntries.advancedEntries.length;

  const enumLabels = useMemo(() => {
    const labels: Record<string, string> = {};
    for (const column of advancedFilterColumns) {
      for (const option of column.enumOptions ?? []) {
        labels[option.value] = option.label;
      }
    }
    return labels;
  }, [advancedFilterColumns]);

  const hasActiveFiltering =
    activeFilterCount > 0 || Boolean(query.search?.trim());

  const activeSavedView = useMemo(
    () => (activeViewId ? savedViews.find((view) => view.id === activeViewId) : undefined),
    [activeViewId, savedViews],
  );

  const currentColumnLayout = useMemo(() => {
    void layoutRevision;
    return captureColumnLayoutFromApi(gridApiRef.current, defaultColumnIds);
  }, [defaultColumnIds, layoutRevision]);

  const isActiveViewDirty = useMemo(() => {
    if (!activeSavedView) return false;
    return isSelectedViewDirty(activeSavedView, query, currentColumnLayout);
  }, [activeSavedView, query, currentColumnLayout]);

  const advancedFieldIds = useMemo(
    () => new Set(advancedFilterColumns.map((column) => column.id)),
    [advancedFilterColumns],
  );

  const externalFilterFieldIds = useMemo(
    () => new Set(externalFilterFields),
    [externalFilterFields],
  );

  const agExcludedFilterFieldIds = useMemo(() => {
    const combined = new Set(advancedFieldIds);
    for (const field of externalFilterFieldIds) combined.add(field);
    return combined;
  }, [advancedFieldIds, externalFilterFieldIds]);

  const sanitizeContext = useMemo((): SavedViewSanitizeContext => {
    const knownColumnIds = new Set(defaultColumnIds);
    const knownFilterFields = new Set([
      ...defaultColumnIds,
      ...advancedFilterColumns.map((column) => column.id),
    ]);
    const enumOptionsByField: Record<string, Set<string>> = {};
    for (const column of advancedFilterColumns) {
      if (column.enumOptions?.length) {
        enumOptionsByField[column.id] = new Set(column.enumOptions.map((option) => option.value));
      }
    }
    return {
      knownColumnIds,
      knownFilterFields,
      advancedFieldIds,
      enumOptionsByField,
      advancedFieldOrder: advancedFilterColumns.map((column) => column.id),
    };
  }, [advancedFieldIds, advancedFilterColumns, defaultColumnIds]);

  useEffect(() => {
    if (!filtersOpen) return;
    const current = normalizeAdvancedFilterExpression(query.advancedFilter);
    if (current.conditions.length === 0 && advancedFilterColumns[0]) {
      setDraftAdvancedFilter({
        conditions: [createAdvancedCondition(advancedFilterColumns[0].id)],
        connectors: [],
      });
      return;
    }
    setDraftAdvancedFilter(current);
  }, [filtersOpen, query.advancedFilter, advancedFilterColumns]);

  const mergeFilters = useCallback(
    (base: Record<string, GridFilterValue>, agFilters: Record<string, GridFilterValue>) => {
      const fromAg = Object.fromEntries(
        Object.entries(agFilters).filter(([key]) => !agExcludedFilterFieldIds.has(key)),
      );
      const columnBase = Object.fromEntries(
        Object.entries(base).filter(([key]) => !advancedFieldIds.has(key)),
      );
      return { ...columnBase, ...fromAg };
    },
    [advancedFieldIds, agExcludedFilterFieldIds],
  );

  const load = useCallback(
    async (nextQuery: GridServerQuery, options?: { force?: boolean }) => {
      if (!options?.force && !shouldCommitGridQuery(queryRef.current, nextQuery)) {
        return;
      }
      abortRef.current?.abort();
      const controller = new AbortController();
      abortRef.current = controller;
      setLoading(true);
      setError(undefined);
      try {
        const page = assertGridServerPage<T>(await queryAdapter(nextQuery));
        if (controller.signal.aborted || scopeRef.current !== dataScopeKey) return;
        const totalPages = Math.max(1, Math.ceil(page.total / Math.max(1, nextQuery.pageSize)));
        if (nextQuery.page > totalPages) {
          await load({ ...nextQuery, page: totalPages }, { force: true });
          return;
        }
        setRows(page.rows);
        setTotal(page.total);
        setResultScope(dataScopeKey);
        setQuery(nextQuery);
      } catch (loadError) {
        if (controller.signal.aborted || scopeRef.current !== dataScopeKey) return;
        if (resultScopeRef.current !== dataScopeKey) { setRows(emptyRows); setTotal(0); }
        setResultScope(dataScopeKey);
        setError(loadError instanceof Error ? loadError.message : messages.error);
      } finally {
        if (!controller.signal.aborted && scopeRef.current === dataScopeKey) setLoading(false);
      }
    },
    [messages.error, queryAdapter, dataScopeKey, emptyRows],
  );

  const onExternalFilterApply = useCallback(
    (field: string, value: GridFilterValue | null) => {
      const next = { ...queryRef.current.filters };
      if (!value) delete next[field];
      else next[field] = value;
      void load({ ...queryRef.current, page: 1, filters: next });
    },
    [load],
  );
  const gridContext = useMemo(
    () => ({
      locale,
      externalFilters: query.filters,
      onExternalFilterApply,
      statusFilterOptions,
    }),
    [locale, onExternalFilterApply, query.filters, statusFilterOptions],
  );
  useHeaderRefreshOnFilters(gridApiRef, gridContext);
  useEffect(() => {
    // A native modal is in the browser top layer. Body popups would be behind it and inert.
    setPopupParent(gridShellRef.current?.closest("dialog") ?? document.body);
  }, []);

  useEffect(() => {
    onRowsChanged?.(rows);
  }, [rows, onRowsChanged]);
  useEffect(() => {
    if (selectedRowIds === undefined) return;
    const ids = new Set(selectedRowIds);
    gridApiRef.current?.forEachNode(node => { if (node.data?.id) node.setSelected(ids.has(node.data.id)); });
  }, [selectedRowIds, rows]);

  useEffect(() => {
    void load(defaultQuery, { force: true });
    return () => abortRef.current?.abort();
  }, [load, defaultQuery]);

  useEffect(() => {
    if (refreshToken === undefined) return;
    if (refreshTokenRef.current === refreshToken) return;
    refreshTokenRef.current = refreshToken;
    void load(queryRef.current, { force: true });
  }, [refreshToken, load]);

  useEffect(() => {
    if (!savedViewStore) return;
    void (async () => {
      const views = await savedViewStore.list().catch(() => [] as SavedGridView[]);
      setSavedViews(views);
      const defaultId = savedViewStore.getDefaultViewId
        ? await savedViewStore.getDefaultViewId().catch(() => null)
        : null;
      setDefaultViewId(defaultId);
    })();
  }, [savedViewStore]);

  const totalPages = Math.max(1, Math.ceil(total / query.pageSize));

  const onGridReady = useCallback(
    (event: GridReadyEvent<T>) => {
      gridApiRef.current = event.api;
      if (!defaultLayoutRef.current) {
        defaultLayoutRef.current = captureColumnLayoutFromApi(event.api, defaultColumnIds);
      }
    },
    [defaultColumnIds],
  );

  const onSortChanged = useCallback(
    (event: SortChangedEvent<T>) => {
      if (suppressGridEventsRef.current) return;
      const colState = event.api.getColumnState().find((col) => col.sort);
      // TB-271-R1: clearing a sort restores THIS grid's own default, never a hardcoded global one. A grid that
      // declares no default sort (e.g. the employee work queue, whose order is server-owned job priority) therefore
      // asks for exactly that instead of an unrequested `updatedAt desc`.
      const sorts = colState?.colId && colState.sort
        ? [{ columnId: colState.colId, direction: colState.sort as "asc" | "desc" }]
        : defaultQuery.sorts;
      setLayoutRevision((revision) => revision + 1);
      void load({ ...queryRef.current, page: 1, sorts });
    },
    [defaultQuery.sorts, load],
  );

  const commitColumnFilters = useCallback(() => {
    if (suppressGridEventsRef.current) return;
    const api = gridApiRef.current;
    if (!api) return;
    const agFilters = fromAgFilterModel(api.getFilterModel());
    const filters = mergeFilters(queryRef.current.filters, agFilters);
    if (filtersEqual(filters, queryRef.current.filters)) return;
    void load({ ...queryRef.current, page: 1, filters });
  }, [load, mergeFilters]);

  const onFilterChanged = useCallback(
    (_event: FilterChangedEvent<T>) => {
      commitColumnFilters();
    },
    [commitColumnFilters],
  );

  function applyDraftAdvancedFilter() {
    const normalized = normalizeAdvancedFilterExpression(draftAdvancedFilter);
    void load({ ...queryRef.current, page: 1, advancedFilter: normalized });
    setFiltersOpen(false);
  }

  function addDraftAdvancedCondition() {
    const first = advancedFilterColumns[0];
    if (!first) return;
    const normalized = normalizeAdvancedFilterExpression(draftAdvancedFilter);
    setDraftAdvancedFilter({
      conditions: [...normalized.conditions, createAdvancedCondition(first.id)],
      connectors: [...normalized.connectors, "and"],
    });
  }

  const draftActiveFilterEntries = useMemo(() => {
    const normalized = normalizeAdvancedFilterExpression(draftAdvancedFilter);
    return normalized.conditions
      .filter((condition) => isFilterActive(condition.value))
      .map((condition) => [condition.id, condition.value, condition.field] as const);
  }, [draftAdvancedFilter]);

  function clearAdvancedCondition(conditionId: string) {
    const normalized = normalizeAdvancedFilterExpression(query.advancedFilter);
    const conditions = normalized.conditions.filter((condition) => condition.id !== conditionId);
    void load({
      ...queryRef.current,
      page: 1,
      advancedFilter: normalizeAdvancedFilterExpression({ conditions, connectors: normalized.connectors }),
    });
  }

  function refreshColumnManagerState() {
    const api = gridApiRef.current;
    if (!api) return;
    setColumnManagerState(api.getColumnState());
  }

  useEffect(() => {
    if (!columnsOpen) return;
    refreshColumnManagerState();
  }, [columnsOpen]);

  function clearAllFilters() {
    gridApiRef.current?.setFilterModel(null);
    setSearchInput("");
    const nextQuery: GridServerQuery = {
      ...queryRef.current,
      page: 1,
      filters: {},
      search: undefined,
      advancedFilter: { conditions: [], connectors: [] },
    };
    if (!shouldCommitGridQuery(queryRef.current, nextQuery)) return;
    void load(nextQuery, { force: true });
  }

  function clearFilter(columnId: string) {
    const api = gridApiRef.current;
    if (api) {
      const model = { ...api.getFilterModel() };
      delete model[columnId];
      api.setFilterModel(Object.keys(model).length > 0 ? model : null);
    }
    const next = { ...queryRef.current.filters };
    delete next[columnId];
    void load({ ...queryRef.current, page: 1, filters: next });
  }

  // Auto-search is opt-in; other grids keep Enter-to-search.
  const pickerSearchTouched = useRef(false);
  useEffect(() => {
    if (!pickerOptions || !pickerSearchTouched.current) return;
    const timer = window.setTimeout(() => {
      pickerSearchTouched.current = false; void load({ ...queryRef.current, page: 1, search: searchInput.trim() || undefined }, { force: true });
    }, pickerOptions.searchDebounceMs);
    return () => window.clearTimeout(timer);
  }, [searchInput, pickerOptions?.searchDebounceMs, load]);
  function updateSearchDraft(value: string) {
    if (pickerOptions && value !== searchInput) { pickerSearchTouched.current = true; abortRef.current?.abort(); pickerOptions.onSearchDraft?.(); }
    setSearchInput(value);
  }

  function commitSearch() {
    if (pickerOptions) return; // the debounced request owns picker search
    const next = commitSearchQuery(queryRef.current, searchInput);
    if (!next) return;
    void load(next);
  }

  function clearAppliedSearch() {
    if (pickerOptions) { updateSearchDraft(""); return; }
    setSearchInput("");
    const next = commitSearchQuery(queryRef.current, "");
    if (!next) return;
    void load(next);
  }

  function onSearchKeyDown(event: React.KeyboardEvent<HTMLInputElement>) {
    if (event.key === "Enter") {
      event.preventDefault();
      commitSearch();
      return;
    }
    if (event.key === "Escape") {
      updateSearchDraft(queryRef.current.search ?? "");
    }
  }

  function restoreColumns() {
    gridApiRef.current?.resetColumnState();
    setLayoutRevision((revision) => revision + 1);
    setColumnsOpen(false);
  }

  async function persistView(view: SavedGridView) {
    if (!savedViewStore) return;
    await savedViewStore.save(view);
    setSavedViews(await savedViewStore.list());
  }

  async function createSavedView(name: string, setAsDefault: boolean) {
    if (!savedViewStore) return;
    const currentQuery = queryRef.current;
    const layout = captureColumnLayoutFromApi(gridApiRef.current, defaultColumnIds);
    const view = prepareSavedViewForPersistence(
      {
        id: crypto.randomUUID(),
        name,
        filters: currentQuery.filters,
        advancedFilterExpression: normalizeAdvancedFilterExpression(currentQuery.advancedFilter),
        sorts: currentQuery.sorts,
        layout,
        pageSize: currentQuery.pageSize,
        search: currentQuery.search,
      },
      advancedFieldIds,
    );
    await persistView(view);
    if (setAsDefault && savedViewStore.setDefaultViewId) {
      await savedViewStore.setDefaultViewId(view.id);
      setDefaultViewId(view.id);
    }
    setActiveViewId(view.id);
  }

  async function updateSavedView(viewId: string) {
    if (!savedViewStore) return;
    const existing = savedViews.find((item) => item.id === viewId);
    if (!existing) return;
    const currentQuery = queryRef.current;
    const layout = captureColumnLayoutFromApi(gridApiRef.current, defaultColumnIds);
    const view = prepareSavedViewForPersistence(
      {
        ...existing,
        filters: currentQuery.filters,
        advancedFilterExpression: normalizeAdvancedFilterExpression(currentQuery.advancedFilter),
        sorts: currentQuery.sorts,
        layout,
        pageSize: currentQuery.pageSize,
        search: currentQuery.search,
      },
      advancedFieldIds,
    );
    await persistView(view);
    setActiveViewId(view.id);
  }

  async function applyView(rawView: SavedGridView) {
    const view = sanitizeSavedView(rawView, sanitizeContext);
    const api = gridApiRef.current;
    const resolved = resolveViewApplyQuery(
      view,
      queryRef.current,
      defaultQuery.sorts,
      searchInput,
    );
    suppressGridEventsRef.current = true;
    try {
      setActiveViewId(view.id);
      setSearchInput(resolved.searchDraft);
      if (resolved.restoreSavedFilters) {
        api?.setFilterModel(agFilterModelForSavedView(view.filters, agExcludedFilterFieldIds));
      }
      api?.applyColumnState({
        state: buildAgColumnApplyState(view, sanitizeContext.knownColumnIds),
        applyOrder: true,
      });
      setLayoutRevision((revision) => revision + 1);
      await load(resolved.query);
    } finally {
      suppressGridEventsRef.current = false;
    }
  }

  async function renameView(viewId: string, name: string) {
    if (!savedViewStore) return;
    const view = savedViews.find((item) => item.id === viewId);
    if (!view) return;
    const trimmed = name.trim() || messages.defaultViewName;
    await persistView({ ...view, name: trimmed });
  }

  async function setDefaultView(viewId: string) {
    if (!savedViewStore?.setDefaultViewId) return;
    await savedViewStore.setDefaultViewId(viewId);
    setDefaultViewId(viewId);
  }

  async function restoreSystemDefault() {
    const api = gridApiRef.current;
    suppressGridEventsRef.current = true;
    try {
      setActiveViewId(null);
      setSearchInput("");
      api?.setFilterModel(null);
      if (defaultLayoutRef.current) {
        api?.applyColumnState({
          state: buildAgColumnApplyState(
            {
              id: "default",
              name: "default",
              filters: {},
              sorts: defaultQuery.sorts,
              layout: defaultLayoutRef.current,
              pageSize: defaultQuery.pageSize,
            },
            sanitizeContext.knownColumnIds,
          ),
          applyOrder: true,
        });
      } else {
        api?.resetColumnState();
      }
      await load({ ...defaultQuery, advancedFilter: { conditions: [], connectors: [] } });
    } finally {
      suppressGridEventsRef.current = false;
    }
  }

  async function deleteView(viewId: string) {
    if (!savedViewStore) return;
    await savedViewStore.remove(viewId);
    setSavedViews(await savedViewStore.list());
    if (activeViewId === viewId) {
      setActiveViewId(null);
    }
  }

  async function exportCurrent(format: "csv" | "xlsx") {
    if (loading || error || !getExportRow || exportHeaders.length === 0) return;
    const data = (selected.length > 0 ? selected : rows).map(getExportRow);
    const stamp = new Date().toISOString().slice(0, 10);
    if (format === "csv") {
      await exportRowsToCsv(`${exportFilenameBase}-${stamp}.csv`, exportHeaders, data);
    } else {
      await exportRowsToXlsx(`${exportFilenameBase}-${stamp}.xlsx`, "Sheet1", exportHeaders, data);
    }
  }

  const defaultColDef = useMemo<ColDef<T>>(
    () => ({
      sortable: true,
      filter: true,
      resizable: true,
      minWidth: 72,
      // بدون flex پیش‌فرض: عرض ستون‌ها جمع می‌شود و اسکرول افقی فعال می‌ماند
      // (flex:1 باعث فشرده‌شدن/روی‌هم‌افتادن به‌جای overflow افقی می‌شد).
      filterParams: COLUMN_FILTER_APPLY_PARAMS,
      tooltipValueGetter: (params) => gridTooltipText(params.value, params.valueFormatted),
    }),
    [],
  );

  const gridComponents = useMemo(
    () => ({
      appColumnHeader: AppColumnHeader,
    }),
    [],
  );

  const { pageNumbers, rowFrom, rowTo } = useMemo(
    () => gridPaginationWindow(query.page, query.pageSize, totalPages, total),
    [query.page, query.pageSize, totalPages, total],
  );

  return (
    <div ref={gridShellRef} dir={direction} lang={culture} className="w-full" data-app-grid-shell data-grid-id={gridId}>
      <div data-app-grid-toolbar>
        <div data-app-grid-toolbar-row>
          {capabilities.search ? (
          <div data-app-grid-search-wrap>
            <input
              type="search"
              data-app-grid-search
              value={searchInput}
              onChange={(e) => updateSearchDraft(e.target.value)}
              onKeyDown={onSearchKeyDown}
              placeholder={messages.search}
              aria-label={messages.search}
            />
          </div>
          ) : null}
          {hasActiveFiltering ? (
            <button
              type="button"
              data-app-grid-toolbar-btn
              data-app-grid-clear-filters
              className="inline-flex min-h-9 items-center gap-1.5 rounded-full border px-3 text-sm font-medium"
              onClick={clearAllFilters}
              data-testid="app-grid-clear-all-filters"
            >
              <FilterX className="size-4 shrink-0" aria-hidden />
              {messages.clearAllFilters}
            </button>
          ) : null}
          {capabilities.advancedFilter && advancedFilterColumns.length > 0 ? (
            <button
              type="button"
              className="inline-flex min-h-9 items-center gap-1.5 rounded-full border border-border bg-surface px-3 text-sm hover:bg-secondary"
              onClick={() => setFiltersOpen(true)}
              data-testid="app-grid-advanced-filters"
              aria-label={messages.advancedFilterEntry}
            >
              <Filter className="size-4 shrink-0 text-muted" aria-hidden />
              {messages.advancedFilterEntry}
              {activeFilterCount > 0 ? (
                <span className="rounded-full bg-primary px-1.5 py-0.5 text-xs text-primary-foreground">{activeFilterCount}</span>
              ) : null}
            </button>
          ) : null}
          {capabilities.columnManager ? (
          <button
            type="button"
            className="inline-flex min-h-9 items-center rounded-full border border-border bg-surface px-3 text-sm hover:bg-secondary"
            onClick={() => setColumnsOpen(true)}
            data-testid="app-grid-columns"
          >
            {messages.columns}
          </button>
          ) : null}
          {capabilities.csvExport && getExportRow ? (
            <button
              type="button"
              data-app-grid-toolbar-btn
              className="inline-flex min-h-9 items-center gap-1.5 rounded-full border border-border bg-surface px-3 text-sm font-medium shadow-sm hover:bg-secondary"
              disabled={loading || Boolean(error)}
              onClick={() => void exportCurrent("csv")}
              data-testid="app-grid-export-csv"
            >
              <FileDown className="size-4 shrink-0 text-primary" aria-hidden />
              {messages.exportCsv}
            </button>
          ) : null}
          {capabilities.excelExport && getExportRow ? (
              <button
                type="button"
                data-app-grid-toolbar-btn
                className="inline-flex min-h-9 items-center gap-1.5 rounded-full border border-border bg-surface px-3 text-sm font-medium shadow-sm hover:bg-secondary"
                disabled={loading || Boolean(error)}
                onClick={() => void exportCurrent("xlsx")}
                data-testid="app-grid-export-xlsx"
              >
                <FileSpreadsheet className="size-4 shrink-0 text-primary" aria-hidden />
                {messages.exportExcel}
              </button>
          ) : null}
          {capabilities.rowSelection && selected.length > 0 ? (
            <span className="text-sm text-muted tabular-nums" data-testid="app-grid-selected-count">
              {messages.selectedCount}: {selected.length.toLocaleString(culture)}
            </span>
          ) : null}
          <GridBulkToolbarActions actions={bulkActions} selected={(loading || error) && deselectRowIds !== undefined ? [] : selected} />
        </div>
        {capabilities.savedViews && savedViewStore ? (
          <SavedViewsToolbar
            locale={locale}
            messages={{
              savedViews: messages.savedViews,
              saveView: messages.saveView,
              deleteView: messages.deleteView,
              renameView: messages.renameView,
              restoreDefault: messages.restoreDefault,
              defaultViewName: messages.defaultViewName,
              apply: messages.apply,
              cancel: messages.cancel,
              setDefault: messages.setDefault,
              updateView: messages.updateView,
              systemDefault: messages.systemDefault,
            }}
            savedViews={savedViews}
            activeViewId={activeViewId}
            defaultViewId={defaultViewId}
            isActiveViewDirty={isActiveViewDirty}
            viewModifiedLabel={messages.viewModified}
            onApply={(view) => void applyView(view)}
            onCreate={(name, setAsDefault) => void createSavedView(name, setAsDefault)}
            onUpdate={(viewId) => void updateSavedView(viewId)}
            onRename={(viewId, name) => void renameView(viewId, name)}
            onDelete={(viewId) => void deleteView(viewId)}
            onSetDefault={(viewId) => void setDefaultView(viewId)}
            onRestoreSystemDefault={() => void restoreSystemDefault()}
          />
        ) : null}
        {hasActiveFiltering ? (
          <div className="flex flex-wrap items-center gap-2" data-testid="app-grid-filter-chips">
            {query.search?.trim() ? (
              <button type="button" data-app-grid-chip onClick={clearAppliedSearch}>
                <span>{gridResourcesFor(culture).chrome.searchLabel}: {query.search.trim()}</span>
                <span aria-hidden>×</span>
              </button>
            ) : null}
            {activeFilterEntries.columnEntries.map(([columnId, value]) => (
              <button
                key={columnId}
                type="button"
                data-app-grid-chip
                onClick={() => clearFilter(columnId)}
              >
                <span>{filterChipLabel(columnId, columnLabels[columnId] ?? columnId, value, locale, { enumLabels })}</span>
                <span aria-hidden>×</span>
              </button>
            ))}
            {activeFilterEntries.advancedEntries.map(([conditionId, value, fieldId]) => (
              <button
                key={conditionId}
                type="button"
                data-app-grid-chip
                onClick={() => clearAdvancedCondition(conditionId)}
              >
                <span>{filterChipLabel(fieldId, columnLabels[fieldId] ?? fieldId, value, locale, { enumLabels })}</span>
                <span aria-hidden>×</span>
              </button>
            ))}
          </div>
        ) : null}
      </div>

      <AdvancedFilterDrawer
        nestedModal={popupParent?.tagName === "DIALOG"}
        open={filtersOpen}
        onClose={() => setFiltersOpen(false)}
        title={messages.advancedFilterTitle}
        subtitle={messages.advancedFilterSubtitle}
        headerActions={
          <>
            <button
              type="button"
              className="inline-flex min-h-[2.75rem] items-center gap-1 rounded-ds border border-primary/40 bg-surface px-4 text-sm font-medium text-primary hover:bg-primary/5"
              onClick={addDraftAdvancedCondition}
              data-testid="advanced-filter-add-condition"
            >
              <span aria-hidden>+</span>
              {messages.addCondition}
            </button>
            {hasActiveFiltering ? (
              <button
                type="button"
                className="inline-flex min-h-[2.75rem] items-center gap-1 rounded-ds border border-danger/35 bg-danger/5 px-4 text-sm font-medium text-danger hover:bg-danger/10"
                onClick={clearAllFilters}
                data-testid="advanced-filter-clear-all"
              >
                <span aria-hidden>🗑</span>
                {messages.clearAllFilters}
              </button>
            ) : null}
          </>
        }
        activeSummary={
          draftActiveFilterEntries.length > 0 ? (
            <div className="flex flex-col gap-2">
              <p className="text-sm font-medium">
                {messages.activeFilters} ({draftActiveFilterEntries.length.toLocaleString(culture)})
              </p>
              <div className="flex flex-wrap gap-2">
                {draftActiveFilterEntries.map(([conditionId, value, fieldId]) => (
                  <span key={conditionId} data-app-grid-chip className="inline-flex">
                    {filterChipLabel(fieldId, columnLabels[fieldId] ?? fieldId, value, locale, { enumLabels })}
                  </span>
                ))}
              </div>
            </div>
          ) : null
        }
        footer={
          <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
            <button
              type="button"
              className="inline-flex min-h-[2.75rem] items-center gap-1 text-sm text-muted hover:text-foreground"
              onClick={() => void restoreSystemDefault()}
            >
              ↺ {messages.resetDefault}
            </button>
            <div className="flex flex-wrap gap-2">
              <Button type="button" tone="secondary" onClick={() => setFiltersOpen(false)}>
                {messages.close}
              </Button>
              <Button type="button" tone="primary" onClick={applyDraftAdvancedFilter} data-testid="advanced-filter-apply">
                ⚲ {messages.applyFilters}
              </Button>
            </div>
          </div>
        }
      >
        <AdvancedFilterBuilder
          columns={advancedFilterColumns}
          expression={draftAdvancedFilter}
          onChange={setDraftAdvancedFilter}
          locale={locale}
          andLabel={messages.andConnector}
          orLabel={messages.orConnector}
          removeLabel={messages.deleteCondition}
          fieldLabel={messages.fieldLabel}
          operatorLabel={messages.operatorLabel}
          valueLabel={messages.valueLabel}
        />
      </AdvancedFilterDrawer>

      <ColumnManagerDrawer
        open={columnsOpen}
        onClose={() => setColumnsOpen(false)}
        locale={locale}
        title={messages.columns}
        searchPlaceholder={messages.columnManagerSearch}
        dragLabel={messages.dragColumn}
        closeLabel={messages.close}
        restoreLabel={messages.restoreColumns}
        lockedVisibilityLabel={messages.lockedColumnVisibility}
        columnLabels={columnLabels}
        columnState={columnManagerState}
        onReorder={(fromColId, toColId) => {
          const api = gridApiRef.current;
          if (!api) return;
          const order = columnManagerState.map((col) => col.colId!).filter(Boolean);
          api.applyColumnState({
            state: moveColumn(order, fromColId, toColId).map((colId) => ({ colId })),
            applyOrder: true,
          });
          refreshColumnManagerState();
        }}
        onToggleVisibility={(colId, hide) => {
          gridApiRef.current?.applyColumnState({ state: [{ colId, hide }] });
          refreshColumnManagerState();
        }}
        onRestore={restoreColumns}
      />

      {error ? (
        <div className="rounded-ds border border-danger/30 bg-danger/5 p-4 text-sm">
          <p>{error}</p>
          <button type="button" className="mt-2 underline" onClick={() => void load(query)}>
            {messages.retry}
          </button>
        </div>
      ) : null}

      <div data-app-grid-viewport data-app-grid-autoheight={autoHeight ? "" : undefined} className="ag-theme-quartz ag-theme-tooba w-full">
        <AgGridReact<T>
          theme="legacy"
          domLayout={autoHeight ? "autoHeight" : "normal"}
          rowHeight={rowHeight}
          headerHeight={GRID_HEADER_HEIGHT}
          popupParent={popupParent ?? undefined}
          rowData={loading && deselectRowIds === undefined && dataScopeKey === undefined ? [] : rows}
          columnDefs={columnDefs}
          defaultColDef={defaultColDef}
          components={gridComponents}
          context={gridContext}
          getRowId={(params) => params.data.id}
          localeText={localeText}
          enableRtl={direction === "rtl"}
          tooltipShowMode="whenTruncated"
          ensureDomOrder
          animateRows
          suppressDragLeaveHidesColumns
          rowSelection={
            capabilities.rowSelection
              ? pickerOptions?.single ? { mode: "singleRow", checkboxes: true } : { mode: "multiRow", checkboxes: true, headerCheckbox: pageSelectionOnly }
              : undefined
          }
          selectionColumnDef={
            capabilities.rowSelection
              ? {
                  headerName: "",
                  width: 52,
                  minWidth: 48,
                  maxWidth: 56,
                  cellClass: "app-grid-cell-align-center",
                }
              : undefined
          }
          onGridReady={onGridReady}
          onSortChanged={onSortChanged}
          onFilterChanged={onFilterChanged}
          onColumnResized={() => {
            setLayoutRevision((revision) => revision + 1);
          }}
          onColumnVisible={() => {
            setLayoutRevision((revision) => revision + 1);
            if (columnsOpen) refreshColumnManagerState();
          }}
          onColumnMoved={() => {
            setLayoutRevision((revision) => revision + 1);
            if (columnsOpen) refreshColumnManagerState();
          }}
          onSelectionChanged={(event) => {
            const next = event.api.getSelectedRows();
            setSelected(next);
            onSelectionChanged?.(next);
            if (onUserSelectionChanged && !loading && searchInput.trim() === (query.search ?? "") && ["checkboxSelected","spaceKey","rowClicked","uiSelectAll","uiSelectAllFiltered","uiSelectAllCurrentPage","keyboardSelectAll"].includes(event.source)) {
              const pageRows: T[] = [];
              event.api.forEachNode(node => { if (node.data) pageRows.push(node.data); });
              onUserSelectionChanged(next, pageRows);
            }
          }}
          onRowDataUpdated={(event) => { if (deselectRowIds !== undefined) setSelected(event.api.getSelectedRows()); if (selectedRowIds !== undefined) {
            const ids = new Set(selectedRowIds);
            event.api.forEachNode((node) => {
              if (node.data?.id) node.setSelected(ids.has(node.data.id));
            });
          } }}
          loading={loading}
          overlayLoadingTemplate={`<span class="ag-overlay-loading-center">${messages.loading}</span>`}
          overlayNoRowsTemplate={`<span class="ag-overlay-no-rows-center">${total === 0 && !loading ? messages.empty : messages.emptyFiltered}</span>`}
        />
      </div>

      <AppGridPaginationFooter
        loading={loading}
        query={query}
        totalPages={totalPages}
        pageNumbers={pageNumbers}
        rowFrom={rowFrom}
        rowTo={rowTo}
        total={total}
        rowCountNoun={rowCountNoun}
        fixedPageSize={pickerOptions?.pageSize}
        locale={locale}
        culture={culture}
        messages={messages}
        load={(next) => void load(next)}
      />

      {bulkActionsPlacement === "both" ? <GridBulkFooterActions actions={bulkActions} selected={selected} /> : null}
    </div>
  );
}
