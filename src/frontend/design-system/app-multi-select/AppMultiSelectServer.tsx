"use client";

import { useRef, useState } from "react";
import { ChevronDown } from "lucide-react";
import {
  AppGridSelectionDialog,
  type AppGridSelectionDialogProps,
  type AppGridServerSelectionCommit,
} from "../app-grid-selection/AppGridSelectionDialog.tsx";

/**
 * The caller owns the durable selection reference and supplies its scoped adapter.
 * On reopen, adapter.begin must start an edit over that saved reference.
 * No local option array, selected IDs, or row-returning confirmation is accepted.
 */
export type AppMultiSelectServerProps<T extends { id: string }> = {
  mode: "server";
  value: AppGridServerSelectionCommit | null;
  onChange: (value: AppGridServerSelectionCommit) => void;
  label: string;
  placeholder?: string;
  disabled?: boolean;
  testId?: string;
  selectedCountLabel: (count: number) => string;
  formatCount: (count: number) => string;
  dialog: Pick<AppGridSelectionDialogProps<T>,
    "description" | "columns" | "queryAdapter" | "locale" | "direction" |
    "culture" | "gridId" | "testId" | "allLabel" | "selectedLabel" |
    "confirmLabel" | "cancelLabel" | "emptyLabel" | "rowNoun"
  > & {
    serverSelection: NonNullable<AppGridSelectionDialogProps<T>["serverSelection"]>;
  };
};

/** Internal large-selection presentation; reuse the canonical grid dialog and its session lifecycle. */
export function AppMultiSelectServer<T extends { id: string }>({
  value, onChange, label, placeholder, disabled = false, testId,
  selectedCountLabel, formatCount, dialog,
}: AppMultiSelectServerProps<T>) {
  const [open, setOpen] = useState(false);
  const trigger = useRef<HTMLButtonElement>(null);
  const count = value?.selectedCount ?? 0;
  const close = () => {
    setOpen(false);
    trigger.current?.focus();
  };

  return (
    <div className="relative min-w-0 w-full">
      <button
        ref={trigger}
        type="button"
        aria-label={label}
        aria-haspopup="dialog"
        aria-expanded={open}
        disabled={disabled}
        onClick={() => setOpen(true)}
        data-testid={testId}
        className="flex min-h-11 w-full min-w-0 items-center justify-between gap-2 rounded-ds border border-border bg-surface px-3 text-start text-sm disabled:cursor-not-allowed disabled:opacity-50"
      >
        <span className="min-w-0 truncate">
          {count > 0 ? selectedCountLabel(count) : placeholder ?? label}
        </span>
        {count > 0 ? (
          <span className="shrink-0 rounded-full bg-secondary px-2 py-0.5 text-xs tabular-nums">
            {formatCount(count)}
          </span>
        ) : null}
        <ChevronDown size={16} className="shrink-0" aria-hidden />
      </button>
      <AppGridSelectionDialog<T>
        {...dialog}
        open={open}
        title={label}
        onClose={close}
        pickerOptions={{ pageSize: 20, single: false, searchDebounceMs: 250 }}
        onConfirm={() => { throw new Error("server-selection-requires-reference"); }}
        onConfirmServerSelection={onChange}
      />
    </div>
  );
}
