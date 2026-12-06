import type { GridServerQuery } from "../../../design-system/data-grid";
import { queryAdminCustomersGrid, type AdminCustomerRow } from "./customers-api.ts";

/** Customer query must remain server-owned; empty, denied and failed results are never replaced by a client-side full-list fallback. */
export async function queryCustomerSelectionPage(query: GridServerQuery): Promise<{ rows: AdminCustomerRow[]; total: number }> {
  const result = await queryAdminCustomersGrid(query);
  if (result.source === "error") {
    throw new Error(result.message ?? "admin-customer-grid-query-failed");
  }
  if (!Array.isArray(result.page.rows)) {
    throw new Error("admin-customer-grid-rows-invalid");
  }
  const invalidIndex = result.page.rows.findIndex((row) =>
    !row || typeof row.id !== "string" || row.id.trim().length === 0,
  );
  if (invalidIndex >= 0) {
    throw new Error(`admin-customer-grid-row-id-invalid:${invalidIndex}`);
  }
  return { rows: result.page.rows, total: result.page.total };
}

