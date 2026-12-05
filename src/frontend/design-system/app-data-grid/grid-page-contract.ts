import type { GridServerPage } from "../data-grid/types.ts";

/**
 * Runtime counterpart of GridQueryAdapter<T>'s compile-time row contract.
 *
 * A malformed page is rejected as a whole before rows reach AG Grid/getRowId.
 * Invalid rows are never filtered, coerced, or assigned synthetic identities.
 */
export function assertGridServerPage<T extends { id: string }>(value: unknown): GridServerPage<T> {
  if (!value || typeof value !== "object" || Array.isArray(value)) {
    throw new Error("app-data-grid-page-invalid");
  }

  const page = value as { rows?: unknown; total?: unknown };
  if (!Array.isArray(page.rows)) {
    throw new Error("app-data-grid-rows-invalid");
  }
  if (!Number.isSafeInteger(page.total) || (page.total as number) < 0) {
    throw new Error("app-data-grid-total-invalid");
  }

  const invalidIndex = page.rows.findIndex((row) => {
    if (!row || typeof row !== "object" || Array.isArray(row)) return true;
    const id = (row as { id?: unknown }).id;
    return typeof id !== "string" || id.trim().length === 0;
  });

  if (invalidIndex >= 0) {
    throw new Error(`app-data-grid-row-id-invalid:${invalidIndex}`);
  }

  return {
    rows: page.rows as T[],
    total: page.total as number,
  };
}
