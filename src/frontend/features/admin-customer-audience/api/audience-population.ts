/**
 * Anchored candidate population for the assignment picker: the Order-owned page in normal order,
 * plus the identities already belonging to the reference, so the dialog reflects real membership.
 */
import type { GridServerPage, GridServerQuery } from "../../../design-system/data-grid/types.ts";
import type { AudienceMemberRow, AudienceMemberPage } from "./audience-api.ts";
import type { AudienceCandidateApi, AudienceCandidateRow } from "./audience-candidate-api.ts";

const PAGE_SIZE = 20;

export type AudienceCustomerRow = AudienceCandidateRow & { memberRevision: number | null };

export function createAudiencePopulation(options: {
  candidates: AudienceCandidateApi;
  members: (page: number, search: string) => Promise<AudienceMemberPage>;
}) {
  const { candidates, members } = options;
  /** The dialog's visible page: candidate rows showing the real membership revision where one exists. */
  async function page(query: GridServerQuery): Promise<GridServerPage<AudienceCustomerRow>> {
    if (query.sorts.length || Object.keys(query.filters ?? {}).length || query.advancedFilter?.conditions.length) {
      throw new RangeError("unsupported-audience-predicate");
    }
    const search = query.search?.trim() ?? "";
    const [candidate, member] = await Promise.all([candidates.page(query), members(query.page, search)]);
    const byId = new Map<string, AudienceMemberRow>(member.rows.map(row => [row.customerUserId, row]));
    const rows = candidate.rows.map(row => ({ ...row, memberRevision: byId.get(row.customerUserId)?.revision ?? null }));
    return { rows, total: candidate.total };
  }
  /** Current members carrying their classification revision (the authoritative classification identity). */
  async function currentMembers(): Promise<Array<{ customerUserId: string; revision: number }>> {
    const collected: Array<{ customerUserId: string; revision: number }> = [];
    for (let pageNumber = 1; ; pageNumber += 1) {
      const result = await members(pageNumber, "");
      collected.push(...result.rows.map(row => ({ customerUserId: row.customerUserId, revision: row.revision })));
      if (result.rows.length === 0 || pageNumber * PAGE_SIZE >= result.total) return collected;
    }
  }
  /**
   * Membership rows for the given identities, keyed by customer. The owner does not expose a
   * customer-id filter, so this is a bounded search over the visible names; an identity absent
   * from the result is a genuine conflict, never a local guess.
   */
  async function resolveMembers(rows: ReadonlyArray<{ id: string; displayName: string }>): Promise<Map<string, AudienceMemberRow>> {
    const names = [...new Set(rows.map(row => row.displayName).filter(name => name.trim().length > 0))];
    const found = new Map<string, AudienceMemberRow>();
    for (const name of names.slice(0, PAGE_SIZE)) {
      const result = await members(1, name);
      for (const member of result.rows) found.set(member.customerUserId, member);
    }
    return found;
  }
  return { page, currentMembers, resolveMembers };
}
