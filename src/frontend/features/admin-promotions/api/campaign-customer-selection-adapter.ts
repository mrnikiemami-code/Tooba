import type { GridServerQuery } from "../../../design-system/data-grid/types.ts";
import type {
  AppGridSelectionFilterSnapshot,
  AppGridServerSelectionAdapter,
  AppGridServerSelectionCommit,
  AppGridServerSelectionSnapshot,
} from "../../../design-system/app-grid-selection/server-selection.ts";
import {
  CampaignCustomerApiError,
  createCampaignCustomerSelectionApi,
  type CampaignCustomerRow,
  type CampaignCustomerSession,
} from "./campaign-customer-selection-api.ts";

type Api = ReturnType<typeof createCampaignCustomerSelectionApi>;
export type CampaignCustomerSelectionCommit = AppGridServerSelectionCommit & {
  campaignRevision: number;
  setRevision: number;
};
type Preview = { matchingCount: number; fingerprint: string };
type Pending = { signature: string; operationId: string };

function filterQuery(filter: AppGridSelectionFilterSnapshot): GridServerQuery {
  return { page: 1, pageSize: 20, sorts: [], search: filter.search,
    filters: filter.filters, advancedFilter: filter.advancedFilter };
}

function snapshot(s: CampaignCustomerSession): AppGridServerSelectionSnapshot {
  // The editing session ID is distinct from the durable selection set ID.
  return { selectionId: s.sessionId, revision: s.revision, selectedCount: s.memberCount,
    state: s.state, expiresAt: s.expiresAt };
}

const conflict = (): never => {
  throw new CampaignCustomerApiError(409, "promotion.authoring.revision_conflict");
};

/** One adapter instance per mounted criterion/owner scope, never shared across criteria.
 * Keep at most one in-flight write and one unresolved operation UUID; never store full member sets.
 * The owner must supply its latest acknowledged campaign/set revision, not silently adopt remote changes. */
export function createCampaignCustomerSelectionAdapter(
  api: Api,
  expected: () => { campaignRevision: number; setRevision: number },
  newId: () => string = () => crypto.randomUUID(),
) {
  let active: CampaignCustomerSession | undefined;
  let pending: Pending | undefined;
  let busy = false;
  let confirming = false;
  let cancelling = false;
  let matching: { key: string; revision: number; preview: Preview } | undefined;

  async function write<T>(run: () => Promise<T>): Promise<T> {
    if (busy) return conflict();
    busy = true;
    try { return await run(); } finally { busy = false; }
  }

  function requireEditing(id: string, revision?: number): CampaignCustomerSession {
    if (!active || active.sessionId !== id || active.state !== "editing"
        || (revision !== undefined && active.revision !== revision)) return conflict();
    return active;
  }

  // Retry only the identical logical write if its outcome was ambiguous.
  // A different operation is refused until the previous outcome is resolved.
  async function idempotent<T>(signature: string, run: (id: string) => Promise<T>): Promise<T> {
    if (pending && pending.signature !== signature) return conflict();
    pending ??= { signature, operationId: newId() };
    try {
      const result = await run(pending.operationId);
      pending = undefined;
      return result;
    } catch (error) {
      if (error instanceof CampaignCustomerApiError && error.status >= 400 && error.status < 500) pending = undefined;
      throw error;
    }
  }

  function advance(next: CampaignCustomerSession, prior: CampaignCustomerSession) {
    if (next.sessionId !== prior.sessionId || next.selectionSetId !== prior.selectionSetId
        || next.baseCampaignRevision !== prior.baseCampaignRevision || next.baseSetRevision !== prior.baseSetRevision
        || next.revision < prior.revision || next.state !== "editing") return conflict();
    active = next;
    matching = undefined;
    return snapshot(next);
  }

  async function readPage(id: string, query: GridServerQuery, selectedOnly: boolean) {
    const session = requireEditing(id);
    if (busy || pending || confirming || cancelling) return conflict();
    // Selected paging uses the backend's stable UserId ordering.
    // Do not silently ignore a requested sort.
    if (selectedOnly && query.sorts.length) throw new RangeError("unsupported-selected-customer-sort");
    const page = await api.page(id, session.revision, query, selectedOnly);
    requireEditing(id, session.revision);
    return page;
  }

  async function previewMatchingReceipt(id: string, revision: number, filter: AppGridSelectionFilterSnapshot): Promise<Preview> {
    const s = requireEditing(id, revision);
    if (busy || pending || confirming || cancelling) return conflict();
    const query = filterQuery(filter);
    const result = await api.preview(query);
    requireEditing(s.sessionId, s.revision);
    if (busy || pending || confirming || cancelling) return conflict();
    matching = { key: JSON.stringify(query), revision, preview: result };
    return result;
  }

  async function previewMatching(id: string, revision: number, filter: AppGridSelectionFilterSnapshot) {
    const result = await previewMatchingReceipt(id, revision, filter);
    return result.matchingCount;
  }

  const adapter: AppGridServerSelectionAdapter<CampaignCustomerRow> = {
    previewMatching,
    selectedSortSupported: false,
    begin: () => write(async () => {
      if (active?.state === "editing" || confirming || cancelling) return conflict();
      const base = expected();
      const s = await idempotent(JSON.stringify(["begin", base]), id => api.begin(id, base.campaignRevision, base.setRevision));
      if (s.state !== "editing" || s.baseCampaignRevision !== base.campaignRevision
          || s.baseSetRevision !== base.setRevision) return conflict();
      active = s;
      matching = undefined;
      return snapshot(s);
    }),
    readSelectedPage: (id, query) => readPage(id, query, true),
    probe: async (id, ids) => {
      const session = requireEditing(id);
      if (busy || pending || confirming || cancelling) return conflict();
      const result = await api.probe(id, session.revision, ids);
      requireEditing(id, session.revision);
      return result;
    },
    applyDelta: (id, revision, add, remove) => write(async () => {
      const s = requireEditing(id, revision);
      if (confirming || cancelling) return conflict();
      const signature = JSON.stringify(["delta", id, revision, add, remove]);
      return advance(await idempotent(signature, op => api.delta(id, revision, op, add, remove)), s);
    }),
    selectAllMatching: (id, revision, filter, _key) => write(async () => {
      const s = requireEditing(id, revision);
      if (confirming || cancelling) return conflict();
      const query = filterQuery(filter);
      if (!matching || matching.revision !== revision || matching.key !== JSON.stringify(query)) return conflict();
      const preview = matching.preview;
      const signature = JSON.stringify(["select-all", id, revision, query, preview]);
      return advance(await idempotent(signature, op => api.selectAll(id, revision, op, query, preview)), s);
    }),
    clear: (id, revision) => write(async () => {
      const s = requireEditing(id, revision);
      if (confirming || cancelling) return conflict();
      return advance(await idempotent(JSON.stringify(["clear", id, revision]),
        op => api.clear(id, revision, op)), s);
    }),
    commit: (id, revision) => write(async (): Promise<CampaignCustomerSelectionCommit> => {
      const s = requireEditing(id, revision);
      if (pending || cancelling) return conflict();
      // Resolve a lost confirm response using this exact session, never a fresh write on a new revision.
      let result: CampaignCustomerSession;
      if (confirming) {
        const known = await api.get(id);
        if (known.state === "confirmed") result = known;
        else if (known.state === "editing" && known.revision === revision) result = await api.confirm(id, revision);
        else return conflict();
      } else {
        confirming = true;
        try { result = await api.confirm(id, revision); }
        catch (error) {
          if (error instanceof CampaignCustomerApiError && error.status >= 400 && error.status < 500) confirming = false;
          throw error;
        }
      }
      if (result.selectionSetId !== s.selectionSetId || result.baseCampaignRevision !== s.baseCampaignRevision
          || result.baseSetRevision !== s.baseSetRevision || result.state !== "confirmed" || result.committedCampaignRevision === undefined
          || result.committedSetRevision === undefined) return conflict();
      active = result;
      confirming = false;
      matching = undefined;
      return { selectionId: result.selectionSetId, selectedCount: result.memberCount,
        campaignRevision: result.committedCampaignRevision, setRevision: result.committedSetRevision };
    }),
    cancel: (id, revision) => write(async () => {
      const s = requireEditing(id, revision);
      if (confirming) return conflict();
      // Cancel may recover an ambiguous staged operation or a lost cancel response.
      // Never accept an unknown committed state as a successful cancel.
      const known = await api.get(id);
      if (known.selectionSetId !== s.selectionSetId || known.baseCampaignRevision !== s.baseCampaignRevision
          || known.baseSetRevision !== s.baseSetRevision) return conflict();
      if (known.state !== "cancelled" && known.state !== "expired") {
        if (known.state !== "editing") return conflict();
        cancelling = true;
        await api.cancel(id, known.revision);
      }
      cancelling = false;
      pending = undefined;
      active = undefined;
      matching = undefined;
    }),
  };

  return {
    adapter,
    /** Bind candidate reads to the active session, not a separate unscoped directory. */
    queryAdapter: (query: GridServerQuery) => active
      ? readPage(active.sessionId, query, false)
      : Promise.reject(new CampaignCustomerApiError(409, "promotion.authoring.revision_conflict")),
    /** Call BEFORE presenting the confirmation and keep its exact predicate/count frozen.
     * Shared dialog wiring is required; never call this implicitly after user confirmation. */
    previewMatching,
    previewMatchingReceipt,
  };
}
