import type { GridFilterValue, GridServerPage, GridServerQuery } from "../data-grid/types.ts";

export const APP_GRID_SELECTION_MAX_DELTA_IDS = 200;

export type AppGridSelectionFilterSnapshot = {
  search?: string;
  filters: GridServerQuery["filters"];
  advancedFilter?: GridServerQuery["advancedFilter"];
};

export type AppGridServerSelectionSnapshot = {
  selectionId: string;
  revision: number;
  selectedCount: number;
  state: "editing" | "confirmed" | "cancelled" | "expired";
  expiresAt?: string;
  /** A restored staged matching predicate must be cleared before further edits. */
  matchingSnapshotLocked?: boolean;
};

export type AppGridServerSelectionCommit = {
  selectionId: string;
  selectedCount: number;
};

export type AppGridServerSelectionAdapter<T extends { id: string }> = {
  /** Opens a temporary edit session over the current saved selection. */
  begin: () => Promise<AppGridServerSelectionSnapshot>;
  /** Reads only one page of selected records; never returns the full selection. */
  readSelectedPage: (selectionId: string, query: GridServerQuery) => Promise<GridServerPage<T>>;
  /** Resolves selection state for the current visible page only (maximum 20 IDs). */
  probe: (selectionId: string, ids: readonly string[]) => Promise<readonly string[]>;
  /** Applies a bounded delta; add.length + remove.length must not exceed 200. */
  applyDelta: (
    selectionId: string,
    expectedRevision: number,
    add: readonly string[],
    remove: readonly string[],
  ) => Promise<AppGridServerSelectionSnapshot>;
  /** Optional authoritative preview, obtained before the user confirms a frozen predicate. */
  previewMatching?: (selectionId: string, expectedRevision: number, filter: AppGridSelectionFilterSnapshot) => Promise<number>;
  /** Some backends only support stable identity order for the selected page. */
  selectedSortSupported?: boolean;
  /** Adds the immutable server-side snapshot of all records matching this query. */
  selectAllMatching: (
    selectionId: string,
    expectedRevision: number,
    filter: AppGridSelectionFilterSnapshot,
    idempotencyKey: string,
  ) => Promise<AppGridServerSelectionSnapshot>;
  /** Clears the temporary selection without returning member IDs. */
  clear: (selectionId: string, expectedRevision: number) => Promise<AppGridServerSelectionSnapshot>;
  /** Commits the temporary selection and returns only its reference and count. */
  commit: (selectionId: string, expectedRevision: number) => Promise<AppGridServerSelectionCommit>;
  /** Discards an uncommitted temporary selection. */
  cancel: (selectionId: string, expectedRevision: number) => Promise<void>;
};

export type AppGridServerSelectionLabels = {
  selectAllMatchingLabel: string;
  resultCountLabel: (count: number) => string;
  description: (count: number, hasFilters: boolean) => string;
  confirmationTitle: string;
  confirmationDescription: (count: number, hasFilters: boolean) => string;
  confirmLabel: string;
  cancelLabel: string;
  processingLabel: string;
  completedLabel: (count: number) => string;
  clearLabel: string;
  errorLabel: string;
  sessionErrorLabel: string;
  /** Optional localized typed error and explicit retry label. */
  resolveError?: (error: unknown) => string;
  retryLabel?: string;
};

function cloneFilterValue(value: GridFilterValue): GridFilterValue {
  switch (value.kind) {
    case "text":
      return { ...value };
    case "number":
      return { ...value };
    case "money":
      return { ...value, money: { ...value.money } };
    case "date":
      return { ...value };
    case "enum":
    case "status":
      return { ...value, values: [...value.values] };
    case "boolean":
      return { ...value };
    case "entity":
      return { ...value, ids: [...value.ids] };
  }
}

/**
 * Copies only the predicate. Page, page size and sort are deliberately excluded
 * so bulk selection always targets the complete matching set, not the visible page.
 */
export function createAppGridSelectionFilterSnapshot(
  query: GridServerQuery,
): AppGridSelectionFilterSnapshot {
  const conditions = query.advancedFilter?.conditions ?? [];
  return {
    search: query.search?.trim() || undefined,
    filters: Object.fromEntries(
      Object.entries(query.filters ?? {}).map(([field, value]) => [field, cloneFilterValue(value)]),
    ),
    advancedFilter: conditions.length > 0
      ? {
          conditions: conditions.map((condition) => ({
            ...condition,
            value: cloneFilterValue(condition.value),
          })),
          connectors: [...(query.advancedFilter?.connectors ?? [])],
        }
      : undefined,
  };
}

/** Computes changes for the current page only; IDs from other pages are untouched. */
export function getAppGridSelectionPageDelta<T extends { id: string }>(
  currentSelectedPageIds: readonly string[],
  nextSelectedRows: readonly T[],
  pageRows: readonly T[],
): { add: string[]; remove: string[] } {
  const pageIds = new Set(pageRows
    .map((row) => row?.id)
    .filter((id): id is string => typeof id === "string" && id.trim().length > 0));
  const current = new Set(currentSelectedPageIds.filter((id) => pageIds.has(id)));
  const next = new Set(nextSelectedRows
    .map((row) => row?.id)
    .filter((id): id is string => typeof id === "string" && pageIds.has(id)));
  return {
    add: [...next].filter((id) => !current.has(id)),
    remove: [...current].filter((id) => !next.has(id)),
  };
}

/** Splits explicit changes into API-safe batches without exceeding the shared 200-ID contract. */
export function chunkAppGridSelectionDelta(
  add: readonly string[],
  remove: readonly string[],
  maximum = APP_GRID_SELECTION_MAX_DELTA_IDS,
): Array<{ add: string[]; remove: string[] }> {
  if (!Number.isInteger(maximum) || maximum < 1 || maximum > APP_GRID_SELECTION_MAX_DELTA_IDS) {
    throw new RangeError("invalid-selection-delta-limit");
  }
  const uniqueAdd = [...new Set(add.filter((id) => typeof id === "string" && id.trim()))];
  const uniqueRemove = [...new Set(remove.filter((id) => typeof id === "string" && id.trim()))];
  const removeSet = new Set(uniqueRemove);
  const addSet = new Set(uniqueAdd);
  const safeAdd = uniqueAdd.filter((id) => !removeSet.has(id));
  const safeRemove = uniqueRemove.filter((id) => !addSet.has(id));
  const batches: Array<{ add: string[]; remove: string[] }> = [];
  let addIndex = 0;
  let removeIndex = 0;
  while (addIndex < safeAdd.length || removeIndex < safeRemove.length) {
    const nextAdd = safeAdd.slice(addIndex, addIndex + maximum);
    addIndex += nextAdd.length;
    const remaining = maximum - nextAdd.length;
    const nextRemove = safeRemove.slice(removeIndex, removeIndex + remaining);
    removeIndex += nextRemove.length;
    batches.push({ add: nextAdd, remove: nextRemove });
  }
  return batches;
}

/** Stable retry key for the same session revision and normalized predicate. */
export function createAppGridSelectionOperationKey(
  selectionId: string,
  revision: number,
  filter: AppGridSelectionFilterSnapshot,
): string {
  const input = JSON.stringify({ selectionId, revision, filter });
  let hash = 2166136261;
  for (let index = 0; index < input.length; index += 1) {
    hash = Math.imul(hash ^ input.charCodeAt(index), 16777619);
  }
  return `selection:${selectionId}:${revision}:${(hash >>> 0).toString(36)}`;
}

export function hasAppGridSelectionFilters(filter: AppGridSelectionFilterSnapshot): boolean {
  return Boolean(filter.search?.trim())
    || Object.keys(filter.filters).length > 0
    || Boolean(filter.advancedFilter?.conditions.length);
}
