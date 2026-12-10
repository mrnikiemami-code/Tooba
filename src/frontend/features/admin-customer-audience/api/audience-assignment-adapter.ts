/** Bounded pending action targets, not existing membership. Explicit writes happen only on confirm;
 * all matching is an immutable owner-prepared operation, never an enumerated customer list. */
import type { GridServerPage, GridServerQuery } from "../../../design-system/data-grid/types.ts";
import { APP_GRID_SELECTION_MAX_DELTA_IDS, type AppGridSelectionFilterSnapshot, type AppGridServerSelectionAdapter, type AppGridServerSelectionSnapshot } from "../../../design-system/app-grid-selection/server-selection.ts";
import { AudienceApiError, type AudienceAction } from "./audience-api.ts";
import type { BulkPreparation, BulkPreview, BulkReceipt, BulkSelection } from "./audience-bulk-api.ts";
import type { AudienceCustomerRow } from "./audience-population.ts";
export const AUDIENCE_EXPLICIT_LIMIT = APP_GRID_SELECTION_MAX_DELTA_IDS;
export const AUDIENCE_SELECTION_PAGE_SIZE = 20;
type Target = { row: AudienceCustomerRow; revision: number };
type Prepared = BulkPreparation;
const isAmbiguous = (error: unknown) => !(error instanceof AudienceApiError) || error.status === 0 || error.status >= 500;
const conflict = (): never => { throw new AudienceApiError(409, "customer-audience.conflict"); };
function searchOf(filter: AppGridSelectionFilterSnapshot) {
  if (Object.keys(filter.filters ?? {}).length || filter.advancedFilter?.conditions.length) throw new RangeError("unsupported-audience-bulk-predicate");
  return filter.search?.trim() ?? "";
}
export function createAudienceAssignmentAdapter(options: {
  bulk: {
    preview: (action: AudienceAction, referenceId: string | null, page: number, search?: string) => Promise<BulkPreview>;
    prepare: (selection: BulkSelection, page: number, search?: string) => Promise<Prepared>;
    commit: (selection: BulkSelection, expectedRevision: number, page: number, search?: string) => Promise<BulkReceipt>;
    cancel: (selection: BulkSelection, expectedRevision: number) => Promise<BulkPreparation>;
  };
  action: AudienceAction; referenceId: string | null;
  candidates: (query: GridServerQuery) => Promise<GridServerPage<AudienceCustomerRow>>;
  readTargets: (ids: readonly string[]) => Promise<Target[]>;
  writeExplicit: (customers: readonly { customerUserId: string; revision: number }[]) => Promise<{ changedCount: number }>;
  onUnknownOutcome?: () => void;
  onBulkReceipt?: (receipt: BulkReceipt) => void;
}) {
  const { bulk, action, referenceId, candidates, readTargets, writeExplicit } = options;
  let selectionId = "", revision = 1, selected = new Map<string, Target>();
  let previewed: { search: string; preview: BulkPreview; revision: number } | undefined;
  let operation: { key: string; search: string; selection: BulkSelection; prepared?: Prepared; uncertainPrepare?: boolean } | undefined;
  let ambiguous = false;
  let receipt: { selectionId: string; selectedCount: number } | undefined;
  const requireSession = (id: string, expected = revision) => {
    if (!selectionId || id !== selectionId || expected !== revision) conflict();
  };
  const mutable = () => { if (operation || ambiguous || receipt) conflict(); };
  const snapshot = (): AppGridServerSelectionSnapshot => ({
    selectionId, revision, selectedCount: operation?.prepared?.matchedCount ?? selected.size, state: "editing",
    ...(operation?.prepared ? { expiresAt: operation.prepared.expiresAt } : {}),
  });
  const advance = () => { revision++; previewed = undefined; return snapshot(); };
  async function prepareExact() {
    if (!operation) return conflict();
    const pending = operation;
    if (!pending.prepared) {
      let result: Prepared;
      try {
        result = await bulk.prepare(pending.selection, 1, pending.search);
      } catch (error) {
        if (isAmbiguous(error)) pending.uncertainPrepare = true;
        else if (!pending.uncertainPrepare && operation === pending) operation = undefined;
        throw error;
      }
      if (result.operationId !== pending.selection.operationId || result.matchedCount !== pending.selection.preview.matchedCount) {
        pending.uncertainPrepare = true; return conflict();
      }
      if (result.status === "Expired" || result.status === "Cancelled") {
        if (operation === pending) operation = undefined;
        return conflict();
      }
      if (result.status !== "Prepared") { pending.uncertainPrepare = true; return conflict(); }
      pending.prepared = result;
    }
    return pending.prepared;
  }
  async function discardPrepared() {
    if (!operation) return;
    const pending = operation;
    const prepared = await prepareExact();
    const cancelled = await bulk.cancel(pending.selection, prepared.revision);
    if (cancelled.operationId !== pending.selection.operationId || (cancelled.status !== "Cancelled" && cancelled.status !== "Expired")) return conflict();
    if (operation === pending) operation = undefined;
  }
  const adapter: AppGridServerSelectionAdapter<AudienceCustomerRow> = {
    selectedSortSupported: false,
    begin: async () => {
      if (operation && !receipt) await discardPrepared();
      if (ambiguous) options.onUnknownOutcome?.();
      selectionId = crypto.randomUUID(); revision = 1; selected = new Map();
      previewed = undefined; operation = undefined; ambiguous = false; receipt = undefined; return snapshot();
    },
    readSelectedPage: async (id, query) => {
      requireSession(id);
      if (operation || query.pageSize < 1 || query.pageSize > 20 || query.page < 1 || query.sorts.length || Object.keys(query.filters ?? {}).length || query.advancedFilter?.conditions.length) return conflict();
      const search = query.search?.trim().toLocaleLowerCase() ?? "";
      const rows = [...selected.values()].map(t => t.row).filter(row => !search || row.displayName.toLocaleLowerCase().includes(search));
      return { rows: rows.slice((query.page - 1) * query.pageSize, query.page * query.pageSize), total: rows.length };
    },
    probe: async (id, ids) => {
      requireSession(id);
      if (ids.length > 20 || operation) return conflict();
      return ids.filter(key => selected.has(key.toLowerCase()));
    },
    applyDelta: async (id, expected, add, remove) => {
      requireSession(id, expected); mutable();
      const additions = [...new Set(add.map(x => x.toLowerCase()))], removals = new Set(remove.map(x => x.toLowerCase()));
      if (additions.length + removals.size > AUDIENCE_EXPLICIT_LIMIT || additions.some(x => removals.has(x))) return conflict();
      const next = new Map(selected);
      for (const key of removals) next.delete(key);
      const fresh = additions.filter(key => !next.has(key));
      if (next.size + fresh.length > AUDIENCE_EXPLICIT_LIMIT) throw new RangeError("audience-explicit-limit");
      for (let i = 0; i < fresh.length; i += 20) {
        const ids = fresh.slice(i, i + 20), targets = await readTargets(ids);
        if (targets.length !== ids.length || new Set(targets.map(t => t.row.id)).size !== ids.length ||
            targets.some(t => !ids.includes(t.row.id) || !Number.isSafeInteger(t.revision) || t.revision < 0)) return conflict();
        for (const target of targets) next.set(target.row.id, target);
      }
      selected = next; return advance();
    },
    previewMatching: async (id, expected, filter) => {
      requireSession(id, expected); mutable();
      const search = searchOf(filter), preview = await bulk.preview(action, referenceId, 1, search);
      previewed = { search, preview, revision }; return preview.matchedCount;
    },
    selectAllMatching: async (id, expected, filter, key) => {
      requireSession(id, expected);
      if (receipt || ambiguous) return conflict();
      const search = searchOf(filter);
      if (operation) {
        if (operation.key !== key || operation.search !== search) return conflict();
      } else {
        if (!previewed || previewed.search !== search || previewed.revision !== revision || previewed.preview.matchedCount <= 0) return conflict();
        operation = { key, search, selection: { operationId: crypto.randomUUID(), action, referenceId, preview: previewed.preview } };
      }
      await prepareExact(); selected.clear(); return advance();
    },
    clear: async (id, expected) => {
      requireSession(id, expected);
      if (ambiguous || receipt) return conflict();
      await discardPrepared(); selected.clear(); return advance();
    },
    cancel: async (id, expected) => {
      requireSession(id, expected);
      if (receipt) return;
      await discardPrepared();
      if (ambiguous) options.onUnknownOutcome?.();
      selected.clear(); previewed = undefined;
    },
    commit: async (id, expected) => {
      requireSession(id, expected);
      if (receipt) return receipt;
      if (operation) {
        if (!operation.prepared) return conflict();
        const pending = operation;
        try {
          const result = await bulk.commit(pending.selection, pending.prepared!.revision, 1, pending.search);
          if (result.operationId !== pending.selection.operationId || result.matchedCount !== pending.selection.preview.matchedCount ||
              result.selectionFingerprint.toLowerCase() !== pending.selection.preview.selectionFingerprint.toLowerCase()) {
            throw new AudienceApiError(0, "admin.invalid-response");
          }
          receipt = { selectionId: result.operationId, selectedCount: result.changedCount };
          options.onBulkReceipt?.(result);
        } catch (error) {
          if (ambiguous || isAmbiguous(error)) { ambiguous = true; options.onUnknownOutcome?.(); }
          throw error;
        }
      } else {
        const targets = [...selected.values()].map(t => ({ customerUserId: t.row.customerUserId, revision: t.revision }));
        if (!targets.length) return { selectionId, selectedCount: 0 };
        try {
          const result = await writeExplicit(targets);
          receipt = { selectionId, selectedCount: result.changedCount };
        } catch (error) {
          if (ambiguous || isAmbiguous(error)) {
            ambiguous = true; options.onUnknownOutcome?.();
          }
          throw error;
        }
      }
      return receipt;
    },
  };
  return { adapter, queryAdapter: candidates };
}
