"use client";

import { FileDown, FileSpreadsheet } from "lucide-react";
import { exportRowsToCsv, exportRowsToXlsx } from "./export";

type Props<T> = {
  csv: boolean;
  excel: boolean;
  disabled: boolean;
  rows: readonly T[];
  selected: readonly T[];
  getExportRow?: (row: T) => string[];
  headers: string[];
  filenameBase: string;
  labels: { exportCsv: string; exportExcel: string };
};

/** Shared export controls keep data-scope/loading checks at the canonical grid boundary. */
export function GridExportToolbarActions<T>({ csv, excel, disabled, rows, selected, getExportRow,
  headers, filenameBase, labels }: Props<T>) {
  if (!getExportRow) return null;
  const exportCurrent = async (format: "csv" | "xlsx") => {
    if (disabled || headers.length === 0) return;
    const data = (selected.length > 0 ? selected : rows).map(getExportRow);
    const stamp = new Date().toISOString().slice(0, 10);
    if (format === "csv") await exportRowsToCsv(`${filenameBase}-${stamp}.csv`, headers, data);
    else await exportRowsToXlsx(`${filenameBase}-${stamp}.xlsx`, "Sheet1", headers, data);
  };
  const className = "inline-flex min-h-9 items-center gap-1.5 rounded-full border border-border bg-surface px-3 text-sm font-medium shadow-sm hover:bg-secondary";
  return <>
    {csv ? <button type="button" data-app-grid-toolbar-btn className={className}
      disabled={disabled} onClick={() => void exportCurrent("csv")} data-testid="app-grid-export-csv">
      <FileDown className="size-4 shrink-0 text-primary" aria-hidden />
      {labels.exportCsv}
    </button> : null}
    {excel ? <button type="button" data-app-grid-toolbar-btn className={className}
      disabled={disabled} onClick={() => void exportCurrent("xlsx")} data-testid="app-grid-export-xlsx">
      <FileSpreadsheet className="size-4 shrink-0 text-primary" aria-hidden />
      {labels.exportExcel}
    </button> : null}
  </>;
}
