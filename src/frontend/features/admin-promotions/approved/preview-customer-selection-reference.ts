/**
 * Committed direct-customer selection reference carried through hydration, picker UI and workspace save.
 * The reference never carries member IDs; edits are bounded staged operations confirmed by the workspace save.
 */
import type { AppGridSelectionFilterSnapshot } from "../../../design-system/app-grid-selection/server-selection.ts";

export type CustomerSelectionSide = "include" | "exclude";

export type CustomerSelectionMatching = {
  filterSnapshot: AppGridSelectionFilterSnapshot;
  expectedMatchingCount: number;
  fingerprint: string;
};

export type CustomerSelectionStaged = {
  clear: boolean;
  add: readonly string[];
  remove: readonly string[];
  matching?: CustomerSelectionMatching;
  effectiveCount: number;
};

export type OperationalCustomerSelectionReference = {
  kind: "operationalSelection";
  campaignId: string;
  campaignRevision: number;
  actorKey: string;
  ownerKey: string;
  side: CustomerSelectionSide;
  criterionId: string;
  selectionSetId: string | null;
  setRevision: number;
  memberCount: number;
  loadState: "unloaded" | "loaded";
  intentionallyEmpty: boolean;
  staged?: CustomerSelectionStaged;
};

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const FINGERPRINT = /^[0-9a-f]{64}$/i;
export const CUSTOMER_SELECTION_MAXIMUM = 500_000;

export function customerSelectionOwnerKey(owner: { kind: string; sellerPartyId?: string | null }): string {
  const sellerId = owner.sellerPartyId?.trim().toLowerCase();
  return owner.kind === "platform" || !sellerId ? owner.kind : `${owner.kind}:${sellerId}`;
}

export function customerSelectionActorKey(actorKey: string | null | undefined): string {
  return actorKey?.trim() || "actor:default";
}

const isGuid = (value: unknown): value is string => typeof value === "string" && GUID.test(value);
const isNonEmptyText = (value: unknown): value is string => typeof value === "string" && value.trim().length > 0 && value.length <= 512;
const isCount = (value: unknown): value is number =>
  typeof value === "number" && Number.isSafeInteger(value) && value >= 0 && value <= CUSTOMER_SELECTION_MAXIMUM;

export function normalizeCustomerSelectionFilterSnapshot(raw: unknown): AppGridSelectionFilterSnapshot | null {
  if (!raw || typeof raw !== "object" || Array.isArray(raw)) return null;
  const snapshot = raw as { search?: unknown; filters?: unknown; advancedFilter?: unknown };
  if (!snapshot.filters || typeof snapshot.filters !== "object" || Array.isArray(snapshot.filters)) return null;
  if (snapshot.search !== undefined && snapshot.search !== null && typeof snapshot.search !== "string") return null;
  if (snapshot.advancedFilter !== undefined && snapshot.advancedFilter !== null
      && (typeof snapshot.advancedFilter !== "object" || Array.isArray(snapshot.advancedFilter))) return null;
  return {
    search: typeof snapshot.search === "string" && snapshot.search.trim() ? snapshot.search.trim() : undefined,
    filters: snapshot.filters as AppGridSelectionFilterSnapshot["filters"],
    advancedFilter: snapshot.advancedFilter == null
      ? undefined
      : snapshot.advancedFilter as AppGridSelectionFilterSnapshot["advancedFilter"],
  };
}

export function isOperationalCustomerSelectionReference(value: unknown): value is OperationalCustomerSelectionReference {
  return Boolean(value) && typeof value === "object" && !Array.isArray(value)
    && (value as { kind?: unknown }).kind === "operationalSelection";
}

export function customerSelectionEffectiveCount(reference: OperationalCustomerSelectionReference): number {
  return reference.staged ? reference.staged.effectiveCount : reference.memberCount;
}

export function hasCustomerSelectionStaging(reference: OperationalCustomerSelectionReference): boolean {
  const staged = reference.staged;
  return Boolean(staged && (staged.clear || staged.add.length > 0 || staged.remove.length > 0 || staged.matching));
}

export function cloneCustomerSelectionStaged(staged: CustomerSelectionStaged | undefined): CustomerSelectionStaged | undefined {
  if (!staged) return undefined;
  const matching = staged.matching;
  const filterSnapshot = matching?.filterSnapshot;
  return {
    clear: staged.clear,
    add: [...staged.add],
    remove: [...staged.remove],
    effectiveCount: staged.effectiveCount,
    ...(matching ? {
      matching: {
        filterSnapshot: {
          ...filterSnapshot!,
          filters: { ...filterSnapshot!.filters },
          ...(filterSnapshot!.advancedFilter ? {
            advancedFilter: {
              conditions: filterSnapshot!.advancedFilter.conditions.map(condition => ({ ...condition })),
              connectors: [...(filterSnapshot!.advancedFilter.connectors ?? [])],
            },
          } : {}),
        },
        expectedMatchingCount: matching.expectedMatchingCount,
        fingerprint: matching.fingerprint,
      },
    } : {}),
  };
}

export function cloneCustomerSelectionReference(reference: OperationalCustomerSelectionReference): OperationalCustomerSelectionReference {
  return { ...reference, staged: cloneCustomerSelectionStaged(reference.staged) };
}

function parseMatching(raw: unknown): CustomerSelectionMatching | string {
  if (!raw || typeof raw !== "object" || Array.isArray(raw)) return "customer.select-all-invalid";
  const entry = raw as Record<string, unknown>;
  const filterSnapshot = normalizeCustomerSelectionFilterSnapshot(entry.filterSnapshot);
  if (!filterSnapshot || !isCount(entry.expectedMatchingCount)
      || typeof entry.fingerprint !== "string" || !FINGERPRINT.test(entry.fingerprint)) {
    return "customer.select-all-invalid";
  }
  return {
    filterSnapshot,
    expectedMatchingCount: entry.expectedMatchingCount,
    fingerprint: entry.fingerprint,
  };
}

function parseStaged(raw: unknown, committedSelectionSetId: string | null):
  { ok: true; staged: CustomerSelectionStaged } | { ok: false; issue: string } {
  if (!raw || typeof raw !== "object" || Array.isArray(raw)) return { ok: false, issue: "customer.staged-invalid" };
  const entry = raw as Record<string, unknown>;
  if (typeof entry.clear !== "boolean" || !Array.isArray(entry.add) || !Array.isArray(entry.remove)) {
    return { ok: false, issue: "customer.staged-invalid" };
  }
  const add = entry.add;
  const remove = entry.remove;
  if (add.length > CUSTOMER_SELECTION_MAXIMUM || remove.length > CUSTOMER_SELECTION_MAXIMUM
      || !add.every(isGuid) || !remove.every(isGuid)) return { ok: false, issue: "customer.staged-invalid" };
  const addIds = add.map(id => id.toLowerCase());
  const removeIds = remove.map(id => id.toLowerCase());
  const addSet = new Set(addIds);
  const removeSet = new Set(removeIds);
  if (addSet.size !== addIds.length || removeSet.size !== removeIds.length
      || addIds.some(id => removeSet.has(id))) return { ok: false, issue: "customer.staged-invalid" };
  if ((entry.clear && removeIds.length > 0) || (!committedSelectionSetId && removeIds.length > 0)) {
    return { ok: false, issue: "customer.staged-invalid" };
  }
  const parsedMatching = entry.matching === undefined || entry.matching === null ? null : parseMatching(entry.matching);
  if (typeof parsedMatching === "string") return { ok: false, issue: parsedMatching };
  if (!entry.clear && addIds.length === 0 && removeIds.length === 0 && !parsedMatching) {
    return { ok: false, issue: "customer.staged-invalid" };
  }
  if (!isCount(entry.effectiveCount)) return { ok: false, issue: "customer.staged-invalid" };
  return {
    ok: true,
    staged: {
      clear: entry.clear,
      add: addIds,
      remove: removeIds,
      effectiveCount: entry.effectiveCount,
      ...(parsedMatching ? { matching: parsedMatching } : {}),
    },
  };
}

export function parseCustomerSelectionReference(
  value: unknown,
  expected: { side?: CustomerSelectionSide; criterionId?: string } = {},
): { ok: true; reference: OperationalCustomerSelectionReference } | { ok: false; issue: string } {
  if (!isOperationalCustomerSelectionReference(value)) return { ok: false, issue: "customer.invalid-value" };
  const entry = value as unknown as Record<string, unknown>;
  const campaignRevision = entry.campaignRevision;
  const setRevision = entry.setRevision;
  const memberCount = entry.memberCount;
  const selectionSetId = entry.selectionSetId;
  if (!isGuid(entry.campaignId)
      || typeof campaignRevision !== "number" || !Number.isSafeInteger(campaignRevision) || campaignRevision < 1
      || !isNonEmptyText(entry.actorKey) || !isNonEmptyText(entry.ownerKey)
      || (entry.side !== "include" && entry.side !== "exclude")
      || (expected.side && entry.side !== expected.side)
      || !isGuid(entry.criterionId)
      || (expected.criterionId && entry.criterionId.toLowerCase() !== expected.criterionId.toLowerCase())
      || (selectionSetId !== null && (!isGuid(selectionSetId) || selectionSetId === "00000000-0000-0000-0000-000000000000"))
      || typeof setRevision !== "number" || !Number.isSafeInteger(setRevision) || setRevision < 0
      || !isCount(memberCount)
      || (selectionSetId === null && (setRevision !== 0 || memberCount !== 0))
      || (selectionSetId !== null && setRevision < 1)
      || (entry.loadState !== "unloaded" && entry.loadState !== "loaded")
      || typeof entry.intentionallyEmpty !== "boolean") {
    return { ok: false, issue: "customer.reference-invalid" };
  }
  const normalizedSelectionSetId = typeof selectionSetId === "string" ? selectionSetId.toLowerCase() : null;
  const parsedStaged = entry.staged === undefined || entry.staged === null
    ? null
    : parseStaged(entry.staged, normalizedSelectionSetId);
  if (parsedStaged && !parsedStaged.ok) return parsedStaged;
  const staged = parsedStaged?.staged;
  const effectiveCount = staged ? staged.effectiveCount : memberCount;
  if (entry.intentionallyEmpty && effectiveCount !== 0) return { ok: false, issue: "customer.reference-invalid" };
  return {
    ok: true,
    reference: {
      kind: "operationalSelection",
      campaignId: entry.campaignId.toLowerCase(),
      campaignRevision,
      actorKey: entry.actorKey,
      ownerKey: entry.ownerKey,
      side: entry.side,
      criterionId: entry.criterionId.toLowerCase(),
      selectionSetId: normalizedSelectionSetId,
      setRevision,
      memberCount,
      loadState: entry.loadState,
      intentionallyEmpty: entry.intentionallyEmpty,
      ...(staged ? { staged } : {}),
    },
  };
}
