"use client";

import { useMemo, useState } from "react";
import { Checkbox, Input } from "../primitives/core";
import { ChevronDown } from "lucide-react";

export type AppMultiSelectOption = {
  value: string;
  label: string;
  searchText?: string;
};

export type AppMultiSelectProps = {
  options: readonly AppMultiSelectOption[];
  value: readonly string[];
  onChange: (value: string[]) => void;
  label: string;
  placeholder?: string;
  searchLabel: string;
  emptyLabel: string;
  disabled?: boolean;
  testId?: string;
  /** Maximum number of selected labels shown in the compact vertical summary. */
  selectedPreviewLimit?: number;
  selectedCountLabel?: (count: number) => string;
  moreSelectedLabel?: (count: number) => string;
};

/** Public searchable multi-select with a stable value array; reusable outside the condition builder. */
export function AppMultiSelect({
  options,
  value,
  onChange,
  label,
  placeholder,
  searchLabel,
  emptyLabel,
  disabled = false,
  testId,
  selectedPreviewLimit = 4,
  selectedCountLabel = (count) => `${count} selected`,
  moreSelectedLabel = (count) => `+ ${count} more`,
}: AppMultiSelectProps) {
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState("");
  const selected = useMemo(() => new Set(value), [value]);
  const selectedLabels = options.filter((option) => selected.has(option.value)).map((option) => option.label);
  const visibleSelectedLabels = selectedLabels.slice(0, Math.max(0, selectedPreviewLimit));
  const hiddenSelectedCount = Math.max(0, selectedLabels.length - visibleSelectedLabels.length);
  const filtered = options.filter((option) => (option.searchText ?? option.label).toLocaleLowerCase().includes(query.trim().toLocaleLowerCase()));

  return (
    <div
      className="relative min-w-0 w-full"
      onBlur={(event) => { if (!event.currentTarget.contains(event.relatedTarget as Node | null)) setOpen(false); }}
    >
      <button
        type="button"
        aria-label={label}
        aria-haspopup="listbox"
        aria-expanded={open}
        disabled={disabled}
        onClick={() => setOpen((current) => !current)}
        data-testid={testId}
        className="flex min-h-9 w-full min-w-0 items-center justify-between gap-2 rounded-ds border border-border bg-surface px-2 text-start text-xs disabled:opacity-50"
      >
        <span className="min-w-0 truncate">{selected.size > 0 ? selectedCountLabel(selected.size) : placeholder ?? label}</span>
        {selected.size > 0 ? <span className="shrink-0 rounded-full bg-secondary px-1.5 text-[10px] tabular-nums">{selected.size}</span> : null}
        <ChevronDown size={14} className="shrink-0" aria-hidden />
      </button>
      {visibleSelectedLabels.length > 0 ? (
        <ul className="mt-2 grid min-w-0 gap-1" aria-label={label + " selected values"} data-testid={testId ? `${testId}-selected-summary` : undefined}>
          {visibleSelectedLabels.map((selectedLabel, index) => (
            <li key={selectedLabel + "-" + index} className="flex min-w-0 items-start gap-2 rounded-ds border border-border/70 bg-secondary/40 px-2 py-1.5 text-xs">
              <span className="mt-1 h-1.5 w-1.5 shrink-0 rounded-full bg-primary" aria-hidden="true" />
              <span className="min-w-0 break-words">{selectedLabel}</span>
            </li>
          ))}
          {hiddenSelectedCount > 0 ? (
            <li className="px-2 py-1 text-xs text-muted">{moreSelectedLabel(hiddenSelectedCount)}</li>
          ) : null}
        </ul>
      ) : null}
      {open ? (
        <div role="listbox" aria-label={label} className="absolute inset-x-0 top-full z-[var(--z-overlay)] mt-1 min-w-48 rounded-ds border border-border bg-surface-elevated p-2 shadow-ds">
          <Input
            type="search"
            aria-label={searchLabel}
            placeholder={searchLabel}
            value={query}
            onChange={(event) => setQuery(event.target.value)}
            data-testid={testId ? `${testId}-search` : undefined}
          />
          <div className="mt-2 max-h-52 overflow-y-auto">
            {filtered.map((option) => (
              <Checkbox
                key={option.value}
                label={option.label}
                checked={selected.has(option.value)}
                disabled={disabled}
                onChange={(event) => onChange(event.target.checked ? [...value, option.value] : value.filter((item) => item !== option.value))}
              />
            ))}
            {filtered.length === 0 ? <p className="px-2 py-1 text-xs text-muted">{emptyLabel}</p> : null}
          </div>
        </div>
      ) : null}
    </div>
  );
}
