/**
 * Server-mode adapter over the owner assignment contract.
 * One bounded page of identities is materialized at a time (at most 20); explicit page edits are written
 * immediately with authoritative revisions through POST /assignments, and "select all matching" carries
 * only the frozen predicate through the owner bulk preview -> prepare -> commit fingerprints.
 */
import type { GridServerPage, GridServerQuery } from "../../../design-system/data-grid/types.ts";
import {
  APP_GRID_SELECTION_MAX_DELTA_IDS,
  chunkAppGridSelectionDelta,
  type AppGridSelectionFilterSnapshot,
  type AppGridServerSelectionAdapter,
  type AppGridServerSelectionSnapshot,
} from "../../../design-system/app-grid-selection/server-selection.ts";
import { AudienceApiError, type AudienceAction } from "./audience-api.ts";
import type { BulkPreview } from "./audience-bulk-api.ts";
import type { AudienceCustomerRow } from "./audience-population.ts";

export type AudienceWriteResult = { changedCount: number };
type CurrentMember = { customerUserId: string; revision: number };

const PAGE_SIZE = 20;
const conflict = (): never => { throw new AudienceApiError(409, "customer-audience.conflict"); };

function filterQuery(filter: AppGridSelectionFilterSnapshot): GridServerQuery {
  if (Object.keys(filter.filters ?? {}).length || filter.advancedFilter?.conditions.length) {
    throw new RangeError("unsupported-audience-bulk-predicate");
  }
  return { page: 1, pageSize: PAGE_SIZE, sorts: [], filters: {}, search: filter.search?.trim() || undefined };
}

export function createAudienceAssignmentAdapter(options: {
  bulk: {
    preview: (action: AudienceAction, referenceId: string | null, page: number, search?: string) => Promise<BulkPreview>;
    prepare: (selection: { operationId: string; action: AudienceAction; referenceId: string | null; preview: BulkPreview },
      page: number, search?: string) => Promise<{ operationId: string; revision: number; expiresAt: string; matchedCount: number }>;
    commit: (selection: { operationId: string; action: AudienceAction; referenceId: string | null; preview: BulkPreview },
      expectedRevision: number, page: number, search?: string) => Promise<{ operationId: string; changedCount: number }>;
    cancel: (selection: { operationId: string; action: AudienceAction; referenceId: string | null; preview: BulkPreview },
      expectedRevision: number) => Promise<unknown>;
  };
  action: AudienceAction;
  /** ClearLevel has no reference; every other action targets the opened reference. */
  referenceId: string | null;
  /** The bounded candidate population page for the dialog's visible page. */
  candidates: (query: GridServerQuery) => Promise<GridServerPage<AudienceCustomerRow>>;
  /** The customers currently belonging to the reference with their classification revision. */
  currentMembers: () => Promise<CurrentMember[]>;
  /** The visible candidate rows resolved with their authoritative membership rows. */
  resolveMembers: (rows: ReadonlyArray<{ id: string; displayName: string }>) => Promise<Map<string, { revision: number }>>;
  /** Writes one explicit, revision-checked delta (the client chunks at 200 identities). */
  writeExplicit: (customers: readonly { customerUserId: string; revision: number }[]) => Promise<AudienceWriteResult>;
}) {
  const { bulk, action, referenceId, candidates, currentMembers, resolveMembers, writeExplicit } = options;
  // A prepared owner operation exists only while "select all matching" is in force.
  let operation: { operationId: string; revision: number; preview: BulkPreview; search: string } | undefined;
  let selectionId = "";
  let revision = 1;
  // Visible-page knowledge only: membership identity, its revision, and whether removed in this session.
  let known = new Map<string, { member: boolean; revision: number }>();
  let visibleRow = new Map<string, AudienceCustomerRow>();
  let membershipSnapshot = new Map<string, { revision: number }>();
  // Bounded display-name knowledge from the candidate page; without it a removal has no revision source.
  let knownName = new Map<string, string>();

  function requireSession(id: string, expectedRevision: number) {
    if (!selectionId || selectionId !== id || revision !== expectedRevision) return conflict();
    if (operation && (operation.operationId !== id || operation.revision !== expectedRevision)) return conflict();
  }

  async function membership(): Promise<Map<string, CurrentMember>> {
    return new Map((await currentMembers()).map(member => [member.customerUserId.toLowerCase(), member]));
  }

  /** The visible rows carry real names; hidden members are only names already known from the binary search. */
  async function anchor(query: GridServerQuery, rows: readonly AudienceCustomerRow[]) {
    const search = query.search?.trim().toLocaleLowerCase() ?? "";
    visibleRow = new Map(rows.map(row => [row.customerUserId, row]));
    const visible = new Map<string, { revision: number }>();
    for (const row of rows) if (row.memberRevision !== null) visible.set(row.customerUserId, { revision: row.memberRevision });
    const all = await membership();
    const unmatched = [...all.values()].filter(member => !visible.has(member.customerUserId)
      && (!search || member.customerUserId.toLowerCase().includes(search)));
    if (unmatched.length > 0) {
      const hidden = await resolveMembers(unmatched.map(member => ({
        id: member.customerUserId, displayName: knownName.get(member.customerUserId) ?? "" })));
      for (const member of unmatched) visible.set(member.customerUserId, { revision: hidden.get(member.customerUserId)?.revision ?? member.revision });
    }
    membershipSnapshot = visible;
  }

  // A fresh session starts without stale names: the candidate page re-fills them.
  const reset = () => { selectionId = crypto.randomUUID(); revision = 1; operation = undefined; known = new Map(); knownName = new Map(); };

  const adapter: AppGridServerSelectionAdapter<AudienceCustomerRow> = {
    selectedSortSupported: true,
    begin: async () => {
      reset();
      return editing(selectionId, revision);
    },
    // The selected perspective: rows already know their membership revision from the candidate page.
    readSelectedPage: async (id, query) => {
      requireSession(id, revision);
      if (query.sorts.length) throw new RangeError("unsupported-selected-sort");
      const members = await membership();
      const visible = await candidates(query);
      for (const row of visible.rows) knownName.set(row.customerUserId, row.displayName);
      await anchor(query, visible.rows);
      const rows: AudienceCustomerRow[] = [];
      for (const row of visible.rows) {
        const member = members.get(row.customerUserId)
          ?? (known.get(row.customerUserId)?.member ? { customerUserId: row.customerUserId, revision: known.get(row.customerUserId)!.revision } : undefined);
        if (member) rows.push({ ...row, memberRevision: member.revision });
      }
      return { rows, total: visible.total };
    },
    // Membership of the page: every requested identity is resolved to its authoritative classification.
    probe: async (id, ids) => {
      requireSession(id, revision);
      if (ids.length > PAGE_SIZE) throw new RangeError("invalid-probe-page");
      const members = await membership();
      return ids.filter(candidate => members.has(candidate.toLowerCase()) || known.get(candidate.toLowerCase())?.member === true);
    },
    // Explicit page edits are durable writes with authoritative revisions, never a staging set.
    applyDelta: async (id, expectedRevision, add, remove) => {
      requireSession(id, expectedRevision);
      const current = await membership();
      if (action === "ClearLevel" && (add.length > 0 || remove.length === 0)) conflict();
      const customers: Array<{ customerUserId: string; revision: number }> = [];
      for (const batch of chunkAppGridSelectionDelta(add, remove, APP_GRID_SELECTION_MAX_DELTA_IDS)) {
        for (const candidate of batch.remove) {
          const key = candidate.toLowerCase();
          const member = current.get(key) ?? (known.get(key)?.member ? { customerUserId: key, revision: known.get(key)!.revision } : conflict());
          customers.push({ customerUserId: member.customerUserId, revision: member.revision });
          current.delete(key);
        }
        if (batch.add.length === 0) continue;
        const keys = batch.add.map(candidate => candidate.toLowerCase());
        const resolved = new Map<string, { revision: number }>();
        for (const [existing, member] of current) resolved.set(existing.toLowerCase(), { revision: member.revision });
        for (const key of keys) {
          const previous = known.get(key);
          if (!resolved.has(key) && previous?.member) resolved.set(key, { revision: previous.revision });
        }
        if (keys.length > 0) {
          // Member display names are the only owner-exposed bridge from an identity to its revision.
          const matches = await resolveMembers(keys.flatMap(key => {
            const visible = visibleRow.get(key);
            const name = visible?.displayName ?? knownName.get(key);
            return name ? [{ id: key, displayName: name }] : [];
          }));
          for (const key of keys) {
            if (resolved.has(key)) continue;
            const member = matches.get(key);
            if (!member) continue;
            resolved.set(key, { revision: member.revision });
          }
        }
        for (const key of keys) {
          const member = resolved.get(key);
          if (!member) conflict();
          customers.push({ customerUserId: key, revision: member!.revision });
        }
      }
      if (customers.length === 0) conflict();
      await writeExplicit(customers);
      const receipt = new Map(customers.map(customer => [customer.customerUserId.toLowerCase(), customer.revision]));
      const adding = action !== "RemoveGroup" && action !== "ClearLevel";
      for (const key of add.map(id => id.toLowerCase())) {
        if (adding) known.set(key, { member: true, revision: receipt.get(key) ?? known.get(key)?.revision ?? 0 });
      }
      for (const key of remove.map(id => id.toLowerCase())) known.delete(key);
      revision += 1;
      selectionId = crypto.randomUUID();
      return { selectionId, revision, selectedCount: known.size, state: "editing" };
    },
    previewMatching: async (id, expectedRevision, filter) => {
      requireSession(id, expectedRevision);
      const query = filterQuery(filter);
      return (await bulk.preview(action, referenceId, query.page, query.search ?? "")).matchedCount;
    },
    selectAllMatching: async (id, expectedRevision, filter) => {
      requireSession(id, expectedRevision);
      const query = filterQuery(filter);
      const preview = await bulk.preview(action, referenceId, query.page, query.search ?? "");
      const preparation = await bulk.prepare({ operationId: crypto.randomUUID(), action, referenceId, preview }, query.page, query.search ?? "");
      operation = { operationId: preparation.operationId, revision: preparation.revision, preview, search: query.search ?? "" };
      selectionId = preparation.operationId;
      revision = preparation.revision;
      known = new Map();
      return { selectionId, revision, selectedCount: preparation.matchedCount, state: "editing", expiresAt: preparation.expiresAt };
    },
    clear: async (id, expectedRevision) => {
      requireSession(id, expectedRevision);
      if (operation) {
        await bulk.cancel({ operationId: operation.operationId, action, referenceId, preview: operation.preview }, operation.revision).catch(() => undefined);
        operation = undefined;
      }
      revision += 1; selectionId = crypto.randomUUID(); known = new Map();
      return editing(selectionId, revision);
    },
    cancel: async (id, expectedRevision) => {
      requireSession(id, expectedRevision);
      if (operation) {
        await bulk.cancel({ operationId: operation.operationId, action, referenceId, preview: operation.preview }, operation.revision);
        operation = undefined;
      }
    },
    commit: async (id, expectedRevision) => {
      requireSession(id, expectedRevision);
      if (!operation) {
        // Explicit page edits already reached the owner with their revisions; a later confirm is a no-op.
        revision += 1;
        return { selectionId, selectedCount: known.size };
      }
      const { operationId, revision: operationRevision, preview, search } = operation;
      const receipt = await bulk.commit({ operationId, action, referenceId, preview }, operationRevision, 1, search);
      operation = undefined;
      revision += 1;
      return { selectionId: receipt.operationId, selectedCount: receipt.changedCount };
    },
  };

  return {
    adapter,
    /** The dialog's visible page is the Order-owned candidate population anchored by membership. */
    queryAdapter: async (query: GridServerQuery): Promise<GridServerPage<AudienceCustomerRow>> => {
      const page = await candidates(query);
      for (const row of page.rows) knownName.set(row.customerUserId, row.displayName);
      if (selectionId) await anchor(query, page.rows);
      return page;
    },
  };
}

const editing = (selectionId: string, revision: number): AppGridServerSelectionSnapshot =>
  ({ selectionId, revision, selectedCount: 0, state: "editing" });

export const AUDIENCE_SELECTION_PAGE_SIZE = PAGE_SIZE;
