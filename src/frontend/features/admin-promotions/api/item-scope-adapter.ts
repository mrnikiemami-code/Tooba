import type { GridServerQuery } from "../../../design-system/data-grid/types.ts";
import type {
  AppGridSelectionFilterSnapshot,
  AppGridServerSelectionAdapter,
  AppGridServerSelectionCommit,
  AppGridServerSelectionSnapshot,
} from "../../../design-system/app-grid-selection/server-selection.ts";
import type { OwnerRef } from "../../../app/admin/promotions/design-preview/preview-owner-conditions.ts";
import {
  ItemScopeRequestError, toItemScopeSelectionQuery, toItemScopeSelectionQueryFromFilter,
  type ItemScopeSelectionApi, type ItemScopeSelectionSession,
} from "./item-scope-api.ts";

type Pending = { signature: string; operationId: string };
export type ItemScopeSelectionCommit = AppGridServerSelectionCommit & { setRevision: number; kind: "offer" | "product" | "variant" };

const conflict = (): never => { throw new ItemScopeRequestError(409, "promotion.authoring.revision_conflict"); };

/** One adapter per mounted item-scope picker; browser sees <=20 IDs per page and server counts only. */
export function createItemScopeSelectionAdapter(
  api: ItemScopeSelectionApi,
  params: { selectionSetId?: string | null; expectedSetRevision?: number | null; kind: "offer" | "product" | "variant"; currency: string },
  resolveRows: (ids: readonly string[]) => Promise<OwnerRef[]>,
  newId: () => string = () => crypto.randomUUID(),
) {
  let active: ItemScopeSelectionSession | undefined;
  let pending: Pending | undefined;
  let busy = false;
  let confirming = false;
  let cancelling = false;
  let matching: { key: string; revision: number; matchingCount: number; fingerprint: string } | undefined;

  const snapshot = (s: ItemScopeSelectionSession): AppGridServerSelectionSnapshot => ({
    selectionId: s.sessionId, revision: s.revision, selectedCount: s.memberCount, state: s.state, expiresAt: s.expiresAt,
  });

  async function write<T>(run: () => Promise<T>): Promise<T> {
    if (busy) return conflict();
    busy = true;
    try { return await run(); } finally { busy = false; }
  }
  function requireEditing(id: string, revision?: number): ItemScopeSelectionSession {
    if (!active || active.sessionId !== id || active.state !== "editing"
        || (revision !== undefined && active.revision !== revision)) return conflict();
    return active;
  }
  async function idempotent<T>(signature: string, run: (operationId: string) => Promise<T>): Promise<T> {
    if (pending && pending.signature !== signature) return conflict();
    pending ??= { signature, operationId: newId() };
    try {
      const result = await run(pending.operationId);
      pending = undefined;
      return result;
    } catch (error) {
      if (error instanceof ItemScopeRequestError && error.status >= 400 && error.status < 500) pending = undefined;
      throw error;
    }
  }
  function advance(next: ItemScopeSelectionSession, prior: ItemScopeSelectionSession) {
    if (next.sessionId !== prior.sessionId || (next.selectionSetId ?? null) !== (prior.selectionSetId ?? null)
        || next.baseSetRevision !== prior.baseSetRevision || next.revision < prior.revision || next.state !== "editing") return conflict();
    active = next;
    matching = undefined;
    return snapshot(next);
  }
  async function readPage(sessionId: string, query: GridServerQuery, selectedOnly: boolean) {
    const session = requireEditing(sessionId);
    if (busy || pending || confirming || cancelling) return conflict();
    if (selectedOnly && query.sorts.length) throw new RangeError("unsupported-selected-sort");
    const serverQuery = toItemScopeSelectionQuery(query);
    const page = selectedOnly
      ? await api.selected(sessionId, session.revision, serverQuery)
      : await api.candidates(sessionId, session.revision, serverQuery);
    requireEditing(sessionId, session.revision);
    if (page.revision !== session.revision) return conflict();
    const rows = await resolveRows(page.ids);
    return { rows, total: page.totalCount };
  }

  const adapter: AppGridServerSelectionAdapter<OwnerRef> = {
    selectedSortSupported: false,
    begin: () => write(async () => {
      if (active?.state === "editing" || confirming || cancelling) return conflict();
      const signature = JSON.stringify(["begin", params.kind, params.currency, params.selectionSetId ?? null, params.expectedSetRevision ?? null]);
      const session = await idempotent(signature, requestId => api.begin(requestId, params));
      if (session.state !== "editing") return conflict();
      active = session;
      matching = undefined;
      return snapshot(session);
    }),
    previewMatching: async (sessionId, revision, filter: AppGridSelectionFilterSnapshot) => {
      const session = requireEditing(sessionId, revision);
      if (busy || pending || confirming || cancelling) return conflict();
      const serverQuery = toItemScopeSelectionQueryFromFilter(filter);
      const result = await api.previewMatching(sessionId, revision, serverQuery);
      requireEditing(sessionId, session.revision);
      matching = { key: JSON.stringify(serverQuery), revision, ...result };
      return result.matchingCount;
    },
    readSelectedPage: (sessionId, query) => readPage(sessionId, query, true),
    probe: async (sessionId, ids) => {
      const session = requireEditing(sessionId);
      if (busy || pending || confirming || cancelling) return conflict();
      const result = await api.probe(sessionId, session.revision, ids);
      requireEditing(sessionId, session.revision);
      return result;
    },
    applyDelta: (sessionId, revision, add, remove) => write(async () => {
      const session = requireEditing(sessionId, revision);
      if (confirming || cancelling) return conflict();
      if (add.length + remove.length === 0 || add.length + remove.length > 200) return conflict();
      const signature = JSON.stringify(["delta", sessionId, revision, add, remove]);
      return advance(await idempotent(signature, operationId => api.delta(sessionId, revision, operationId, add, remove)), session);
    }),
    selectAllMatching: (sessionId, revision, filter, _key) => write(async () => {
      const session = requireEditing(sessionId, revision);
      if (confirming || cancelling) return conflict();
      const serverQuery = toItemScopeSelectionQueryFromFilter(filter);
      const key = JSON.stringify(serverQuery);
      if (!matching || matching.revision !== revision || matching.key !== key) return conflict();
      const preview = matching;
      const signature = JSON.stringify(["select-all", sessionId, revision, serverQuery, preview.matchingCount, preview.fingerprint]);
      return advance(await idempotent(signature, operationId =>
        api.selectAll(sessionId, revision, operationId, serverQuery, preview.matchingCount, preview.fingerprint)), session);
    }),
    clear: (sessionId, revision) => write(async () => {
      const session = requireEditing(sessionId, revision);
      if (confirming || cancelling) return conflict();
      return advance(await idempotent(JSON.stringify(["clear", sessionId, revision]),
        operationId => api.clear(sessionId, revision, operationId)), session);
    }),
    commit: (sessionId, revision) => write(async (): Promise<ItemScopeSelectionCommit> => {
      const session = requireEditing(sessionId, revision);
      if (pending || cancelling) return conflict();
      let result: ItemScopeSelectionSession;
      if (confirming) {
        const known = await api.getSession(sessionId);
        if (known.state === "confirmed") result = known;
        else if (known.state === "editing" && known.revision === revision) result = await api.confirm(sessionId, revision);
        else return conflict();
      } else {
        confirming = true;
        try { result = await api.confirm(sessionId, revision); }
        catch (error) {
          if (error instanceof ItemScopeRequestError && error.status >= 400 && error.status < 500) confirming = false;
          throw error;
        }
      }
      if (result.state !== "confirmed" || !result.selectionSetId || result.committedSetRevision == null) return conflict();
      active = result;
      confirming = false;
      matching = undefined;
      return { selectionId: result.selectionSetId, selectedCount: result.memberCount, setRevision: result.committedSetRevision, kind: params.kind };
    }),
    cancel: (sessionId, revision) => write(async () => {
      const session = requireEditing(sessionId, revision);
      if (confirming) return conflict();
      const known = await api.getSession(sessionId);
      if (known.state !== "cancelled" && known.state !== "expired") {
        if (known.state !== "editing") return conflict();
        cancelling = true;
        await api.cancel(sessionId, known.revision);
      }
      cancelling = false;
      pending = undefined;
      active = undefined;
      matching = undefined;
      void session;
    }),
  };

  return {
    adapter,
    queryAdapter: (query: GridServerQuery) => active
      ? readPage(active.sessionId, query, false)
      : Promise.reject(new ItemScopeRequestError(409, "promotion.authoring.revision_conflict")),
  };
}
