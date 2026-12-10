/** Read one candidate page, and exact revisions for selected identities only. */
import type { GridServerQuery } from "../../../design-system/data-grid/types.ts";
import { AudienceApiError, type AudienceAssignmentPage } from "./audience-api.ts";
import type { AudienceCandidateApi, AudienceCandidateRow } from "./audience-candidate-api.ts";
export type AudienceCustomerRow = AudienceCandidateRow;
export function createAudiencePopulation(options: {
  candidates: AudienceCandidateApi;
  assignments: (id: string) => Promise<AudienceAssignmentPage>;
}) {
  return {
    page: (query: GridServerQuery) => options.candidates.page(query),
    async readTargets(ids: readonly string[]) {
      if (ids.length > 20 || new Set(ids).size !== ids.length) throw new RangeError("invalid-target-page");
      if (!ids.length) return [];
      const rows = await options.candidates.hydrate(ids);
      const byId = new Map(rows.map(row => [row.customerUserId, row]));
      if (byId.size !== ids.length || ids.some(id => !byId.has(id))) throw new AudienceApiError(409, "customer-audience.conflict");
      return Promise.all(ids.map(async id => ({ row: byId.get(id)!, revision: (await options.assignments(id)).revision })));
    },
  };
}
