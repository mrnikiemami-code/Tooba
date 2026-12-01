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
}: AppMultiSelectProps) {
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState("");
  const selected = useMemo(() => new Set(value), [value]);
  const selectedLabels = options.filter((option) => selected.has(option.value)).map((option) => option.label);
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
        <span className="min-w-0 truncate">{selectedLabels.length > 0 ? selectedLabels.join("، ") : placeholder ?? label}</span>
        {selectedLabels.length > 0 ? <span className="shrink-0 rounded-full bg-secondary px-1.5 text-[10px] tabular-nums">{selectedLabels.length}</span> : null}
        <ChevronDown size={14} className="shrink-0" aria-hidden />
      </button>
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
