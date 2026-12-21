import type { GridServerQuery } from "../../../design-system/data-grid/types.ts";
import type {
  AppGridSelectionFilterSnapshot,
  AppGridServerSelectionAdapter,
  AppGridServerSelectionCommit,
  AppGridServerSelectionSnapshot,
} from "../../../design-system/app-grid-selection/server-selection.ts";
import {
  BenefitOfferSelectionApiError, toBenefitOfferSelectionQuery, toBenefitOfferSelectionQueryFromFilter,
  type BenefitOfferSelectionApi, type BenefitOfferSelectionSession,
} from "./benefit-offer-selection-api.ts";

/** Row shape resolved from a real offer reference; operational feature code never imports the isolated design preview. */
export type BenefitOfferSelectionRow = {
  id: string;
  label: string;
  source: "reference" | "sample" | "unavailable";
  price?: { amount: number | null; currency: string; sellerId: string };
  offer?: { productTitle?: string; variantLabel?: string; sellerLabel?: string };
};
type Pending = { signature: string; operationId: string };
export type BenefitOfferSelectionCommit = AppGridServerSelectionCommit & { setRevision: number };

const conflict = (): never => { throw new BenefitOfferSelectionApiError(409, "promotion.authoring.revision_conflict"); };

/**
 * One adapter per mounted benefit picker/open. It owns at most one in-flight write and one pending
 * operation UUID; the browser only ever sees <=20 IDs per page and server counts.
 */
export function createBenefitOfferSelectionAdapter(
  api: BenefitOfferSelectionApi,
  params: { selectionSetId?: string | null; expectedSetRevision?: number | null; currency: string; specialPriceMinor: number },
  resolveRows: (ids: readonly string[]) => Promise<BenefitOfferSelectionRow[]>,
  newId: () => string = () => crypto.randomUUID(),
) {
  let active: BenefitOfferSelectionSession | undefined;
  let pending: Pending | undefined;
  let busy = false;
  let confirming = false;
  let cancelling = false;
  let matching: { key: string; revision: number; matchingCount: number; fingerprint: string } | undefined;

  const snapshot = (s: BenefitOfferSelectionSession): AppGridServerSelectionSnapshot => ({
    selectionId: s.sessionId, revision: s.revision, selectedCount: s.memberCount, state: s.state, expiresAt: s.expiresAt,
  });

  async function write<T>(run: () => Promise<T>): Promise<T> {
    if (busy) return conflict();
    busy = true;
    try { return await run(); } finally { busy = false; }
  }

  function requireEditing(id: string, revision?: number): BenefitOfferSelectionSession {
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
      if (error instanceof BenefitOfferSelectionApiError && error.status >= 400 && error.status < 500) pending = undefined;
      throw error;
    }
  }

  function advance(next: BenefitOfferSelectionSession, prior: BenefitOfferSelectionSession) {
    if (next.sessionId !== prior.sessionId || (next.selectionSetId ?? null) !== (prior.selectionSetId ?? null)
        || next.baseSetRevision !== prior.baseSetRevision || next.revision < prior.revision || next.state !== "editing") return conflict();
    active = next;
    matching = undefined;
    return snapshot(next);
  }

  async function readPage(sessionId: string, query: GridServerQuery, selectedOnly: boolean) {
    const session = requireEditing(sessionId);
    if (busy || pending || confirming || cancelling) return conflict();
    if (selectedOnly && query.sorts.length) throw new RangeError("unsupported-selected-offer-sort");
    const serverQuery = toBenefitOfferSelectionQuery(query);
    const page = selectedOnly
      ? await api.selected(sessionId, session.revision, serverQuery)
      : await api.candidates(sessionId, session.revision, serverQuery);
    requireEditing(sessionId, session.revision);
    if (page.revision !== session.revision) return conflict();
    const rows = await resolveRows(page.offerIds);
    return { rows, total: page.totalCount };
  }

  const adapter: AppGridServerSelectionAdapter<BenefitOfferSelectionRow> = {
    selectedSortSupported: false,
    begin: () => write(async () => {
      if (active?.state === "editing" || confirming || cancelling) return conflict();
      const signature = JSON.stringify(["begin", params.currency, params.specialPriceMinor, params.selectionSetId ?? null, params.expectedSetRevision ?? null]);
      const session = await idempotent(signature, (requestId) => api.begin(requestId, params));
      if (session.state !== "editing") return conflict();
      active = session;
      matching = undefined;
      return snapshot(session);
    }),
    previewMatching: async (sessionId, revision, filter: AppGridSelectionFilterSnapshot) => {
      const session = requireEditing(sessionId, revision);
      if (busy || pending || confirming || cancelling) return conflict();
      const serverQuery = toBenefitOfferSelectionQueryFromFilter(filter);
      const result = await api.preview(sessionId, revision, serverQuery);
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
      return advance(await idempotent(signature, (operationId) => api.delta(sessionId, revision, operationId, add, remove)), session);
    }),
    selectAllMatching: (sessionId, revision, filter, _key) => write(async () => {
      const session = requireEditing(sessionId, revision);
      if (confirming || cancelling) return conflict();
      const serverQuery = toBenefitOfferSelectionQueryFromFilter(filter);
      const key = JSON.stringify(serverQuery);
      if (!matching || matching.revision !== revision || matching.key !== key) return conflict();
      const preview = matching;
      const signature = JSON.stringify(["select-all", sessionId, revision, serverQuery, preview.matchingCount, preview.fingerprint]);
      return advance(await idempotent(signature, (operationId) =>
        api.selectAll(sessionId, revision, operationId, serverQuery, preview.matchingCount, preview.fingerprint)), session);
    }),
    clear: (sessionId, revision) => write(async () => {
      const session = requireEditing(sessionId, revision);
      if (confirming || cancelling) return conflict();
      return advance(await idempotent(JSON.stringify(["clear", sessionId, revision]),
        (operationId) => api.clear(sessionId, revision, operationId)), session);
    }),
    commit: (sessionId, revision) => write(async (): Promise<BenefitOfferSelectionCommit> => {
      const session = requireEditing(sessionId, revision);
      if (pending || cancelling) return conflict();
      let result: BenefitOfferSelectionSession;
      if (confirming) {
        const known = await api.getSession(sessionId);
        if (known.state === "confirmed") result = known;
        else if (known.state === "editing" && known.revision === revision) result = await api.confirm(sessionId, revision);
        else return conflict();
      } else {
        confirming = true;
        try { result = await api.confirm(sessionId, revision); }
        catch (error) {
          if (error instanceof BenefitOfferSelectionApiError && error.status >= 400 && error.status < 500) confirming = false;
          throw error;
        }
      }
      if (result.state !== "confirmed" || !result.selectionSetId || result.committedSetRevision == null) return conflict();
      active = result;
      confirming = false;
      matching = undefined;
      return {
        selectionId: result.selectionSetId, selectedCount: result.memberCount, setRevision: result.committedSetRevision,
      };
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
    }),
  };

  return {
    adapter,
    /** Candidate reads are bound to the active session; never an unscoped directory. */
    queryAdapter: (query: GridServerQuery) => active
      ? readPage(active.sessionId, query, false)
      : Promise.reject(new BenefitOfferSelectionApiError(409, "promotion.authoring.revision_conflict")),
  };
}
