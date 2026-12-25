import type { GridColumnDef, GridServerQuery } from "../data-grid/types.ts";
import type { AppGridSelectionFilterSnapshot, AppGridServerSelectionAdapter, AppGridServerSelectionCommit, AppGridServerSelectionLabels } from "./server-selection.ts";

export type AppGridSelectionSnapshot = {
  selectionId: string;
  selectedCount: number;
  filterSnapshot: AppGridSelectionFilterSnapshot;
};

export type AppGridSelectionConfirmation<T> = {
  rows: readonly T[];
  allMatching?: AppGridSelectionSnapshot;
};

export type AppGridSelectionAllMatchingAction = {
  label: string;
  resultCountLabel: (count: number) => string;
  description: (count: number) => string;
  confirmationTitle: string;
  confirmationDescription: (count: number) => string;
  confirmLabel: string;
  cancelLabel: string;
  processingLabel: string;
  completedLabel: (count: number) => string;
  previewOnlyLabel: string;
  errorLabel: string;
  clearLabel: string;
  onSelect: (filterSnapshot: AppGridSelectionFilterSnapshot, total: number) => Promise<{ selectionId: string; selectedCount: number }>;
};

export type AppGridSelectionDialogProps<T extends { id: string }> = {
  open: boolean;
  onClose: () => void;
  onConfirm: (rows: readonly T[]) => void;
  onConfirmSelection?: (selection: AppGridSelectionConfirmation<T>) => void;
  title: string;
  description?: string;
  columns: GridColumnDef<T>[];
  queryAdapter: (query: GridServerQuery) => Promise<{ rows: T[]; total: number }>;
  initialSelected?: readonly T[];
  initialAllMatchingSelection?: AppGridSelectionSnapshot | null;
  locale?: "fa" | "en";
  /** Registry metadata is independent of the available text-resource fallback. */
  direction?: "rtl" | "ltr";
  culture?: string;
  gridId: string;
  testId: string;
  allLabel: string;
  selectedLabel: string;
  confirmLabel: string;
  cancelLabel: string;
  emptyLabel: string;
  invalidInitialSelectionLabel?: (count: number) => string;
  rowNoun?: { fa: string; en: string };
  /** Opt-in bounded reference picker. Other existing dialogs keep their original defaults. */
  pickerOptions?: { pageSize: number; single?: boolean; searchDebounceMs: number };
  clearLabel?: string;
  /** Read-only matched viewer: no tabs, checkboxes, select-all, clear or confirm; close only. */
  readOnly?: { closeLabel?: string; countLabel?: (total: number) => string; refreshToken?: number };
  selectedPageResolver?: (rows: readonly T[]) => Promise<readonly T[]>;
  validateSelection?: (rows: readonly T[]) => string | null;
  /** Explicit bounded reference rows only (never customer populations). Selection is local until confirm. */
  boundedMatching?: {
    maximum: number; label: string; limitLabel: string; errorLabel: string;
    read: (query: GridServerQuery, total: number) => Promise<readonly T[]>;
  };
  /** Legacy preview-only all-matching action. Prefer serverSelection for real large selections. */
  allMatchingAction?: AppGridSelectionAllMatchingAction;
  /** Generic server-owned selection session. The dialog never downloads the complete selected ID set. */
  serverSelection?: {
    adapter: AppGridServerSelectionAdapter<T>;
    labels: AppGridServerSelectionLabels;
    explicitLimit?: { maximum: number; label: string };
    lockMatchingSnapshot?: boolean;
    /** Candidate rows are independent of staged membership. Keep the current page on ordinary checkbox deltas. */
    stableCandidatePage?: boolean;
  };
  /** Receives only the committed server selection reference and count, never all selected rows. */
  onConfirmServerSelection?: (selection: AppGridServerSelectionCommit) => void | Promise<void>;
};

