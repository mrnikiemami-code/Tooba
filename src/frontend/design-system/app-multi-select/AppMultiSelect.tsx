"use client";

import { useEffect, useId, useMemo, useRef, useState } from "react";
import { ChevronDown } from "lucide-react";
import { AppMultiSelectServer, type AppMultiSelectServerProps } from "./AppMultiSelectServer.tsx";
export type { AppMultiSelectServerProps } from "./AppMultiSelectServer.tsx";
import {
  filterAppMultiSelectOptions,
  localBulkSelection,
  applyLocalBulkSelection,
  type AppMultiSelectOption,
} from "./model.ts";

export type { AppMultiSelectOption } from "./model.ts";

export type AppMultiSelectLocalProps = {
  mode?: "local";
  options: readonly AppMultiSelectOption[];
  value: readonly string[];
  onChange: (value: string[]) => void;
  label: string;
  placeholder?: string;
  searchLabel: string;
  emptyLabel: string;
  disabled?: boolean;
  testId?: string;
  /** @deprecated No external selected rows are rendered. */
  selectedPreviewLimit?: number;
  selectedCountLabel: (count: number) => string;
  /** @deprecated Retained for source compatibility. */
  moreSelectedLabel?: (count: number) => string;
  /** Caller-provided localized filter labels. */
  filterLabels?: { all: string; selected: string };
  /** Local-mode bulk action labels; filtered actions affect only displayed enabled items. */
  bulkLabels?: { selectAll: string; deselectAll: string; selectVisible: string; deselectVisible: string };
  /** Locale-aware number formatting remains owned by the caller. */
  /** @deprecated selectedCountLabel supplies the entire localized count. */
  formatCount?: (count: number) => string;
};

export type AppMultiSelectProps<T extends { id: string } = { id: string }> =
  AppMultiSelectLocalProps | AppMultiSelectServerProps<T>;

/** One public selector: bounded local options or a server-owned selection session. */
export function AppMultiSelect<T extends { id: string } = { id: string }>(props: AppMultiSelectProps<T>) {
  if (props.mode === "server") return <AppMultiSelectServer {...props} />;
  return <AppMultiSelectLocal {...props} />;
}

/** Local mode is reserved for small reference lists, not customer/catalog collections. */
function AppMultiSelectLocal({
  options,
  value,
  onChange,
  label,
  placeholder,
  searchLabel,
  emptyLabel,
  disabled = false,
  testId,
  selectedCountLabel,
  filterLabels,
  bulkLabels,
}: AppMultiSelectLocalProps) {
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState("");
  const [selectedOnly, setSelectedOnly] = useState(false);
  const rootRef = useRef<HTMLDivElement>(null);
  const triggerRef = useRef<HTMLButtonElement>(null);
  const searchRef = useRef<HTMLInputElement>(null);
  const listId = useId();

  const selectedValues = useMemo(() => [...new Set(value)], [value]);
  const selected = useMemo(() => new Set(selectedValues), [selectedValues]);
  const filteredOptions = useMemo(
    () => filterAppMultiSelectOptions(options, query).filter((option) => !selectedOnly || selected.has(option.value)),
    [options, query, selectedOnly, selected],
  );

  const bulk = useMemo(() => localBulkSelection(filteredOptions, selected), [filteredOptions, selected]);
  const scoped = query.trim().length > 0 || selectedOnly;
  const bulkLabel = bulkLabels && (bulk.allSelected
    ? (scoped ? bulkLabels.deselectVisible : bulkLabels.deselectAll)
    : (scoped ? bulkLabels.selectVisible : bulkLabels.selectAll));

  useEffect(() => {
    if (!open) return;
    searchRef.current?.focus();

    const onPointerDown = (event: PointerEvent) => {
      if (event.target instanceof Node && !rootRef.current?.contains(event.target)) {
        setOpen(false);
        setQuery("");
        setSelectedOnly(false);
      }
    };
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key !== "Escape") return;
      event.preventDefault();
      setOpen(false);
      setQuery("");
      setSelectedOnly(false);
      triggerRef.current?.focus();
    };

    document.addEventListener("pointerdown", onPointerDown);
    document.addEventListener("keydown", onKeyDown);
    return () => {
      document.removeEventListener("pointerdown", onPointerDown);
      document.removeEventListener("keydown", onKeyDown);
    };
  }, [open]);

  const toggleValue = (option: AppMultiSelectOption, checked: boolean) => {
    if (disabled || option.disabled) return;
    const next = new Set(selectedValues);
    if (checked) next.add(option.value);
    else next.delete(option.value);
    onChange([...next]);
  };

  return (
    <div ref={rootRef} className="relative min-w-0 w-full">
      <button
        ref={triggerRef}
        type="button"
        aria-label={label}
        aria-expanded={open}
        aria-controls={open ? listId : undefined}
        aria-describedby={`${listId}-summary`}
        disabled={disabled}
        onClick={() => {
          setOpen((current) => !current);
          if (open) { setQuery(""); setSelectedOnly(false); }
        }}
        data-testid={testId}
        className="flex h-11 w-full min-w-0 items-center justify-between gap-2 rounded-ds border border-border bg-surface px-3 text-start text-sm disabled:cursor-not-allowed disabled:opacity-50"
      >
        <span id={`${listId}-summary`} className="min-w-0 flex-1 truncate" aria-live="polite">
          {selectedValues.length > 0 ? selectedCountLabel(selectedValues.length) : placeholder ?? label}
        </span>
        <ChevronDown size={16} className={`shrink-0 transition-transform ${open ? "rotate-180" : ""}`} aria-hidden />
      </button>

      {open ? (
        <div
          id={listId}
          role="group"
          aria-label={label}
          className="absolute inset-x-0 top-full z-[var(--z-overlay)] mt-1 min-w-0 rounded-ds border border-border bg-surface-elevated p-2 shadow-ds"
          data-testid={testId ? `${testId}-dropdown` : undefined}
        >
          <input
            ref={searchRef}
            type="search"
            aria-label={searchLabel}
            placeholder={searchLabel}
            autoComplete="off"
            value={query}
            onChange={(event) => setQuery(event.target.value)}
            data-testid={testId ? `${testId}-search` : undefined}
            className="min-h-11 w-full rounded-ds border border-border bg-surface px-3 text-sm outline-none focus-visible:ring-2 focus-visible:ring-primary"
          />

          {filterLabels ? (
            <div className="mt-2 grid grid-cols-2 gap-1 rounded-ds bg-secondary/50 p-1" role="group" aria-label={label}>
              {([false, true] as const).map((only) => (
                <button key={String(only)} type="button" aria-pressed={selectedOnly === only}
                  disabled={disabled} onClick={() => setSelectedOnly(only)}
                  data-testid={testId ? `${testId}-filter-${only ? "selected" : "all"}` : undefined}
                  className={`min-h-9 min-w-0 rounded-ds px-2 py-1 text-sm focus-visible:ring-2 focus-visible:ring-primary ${selectedOnly === only ? "bg-surface text-primary font-medium shadow-sm" : "text-muted hover:bg-surface/70"}`}>
                  {only ? filterLabels.selected : filterLabels.all}
                </button>
              ))}
            </div>
          ) : null}
          {bulkLabel ? (
            <button
              type="button"
              data-testid={testId ? `${testId}-bulk-toggle` : undefined}
              disabled={disabled || bulk.eligible.length === 0}
              onClick={() => onChange(applyLocalBulkSelection(selectedValues, bulk.eligible, !bulk.allSelected))}
              className="mt-2 flex min-h-9 w-full items-center rounded-ds border-b border-border px-3 text-start text-sm font-medium text-primary hover:bg-secondary/50 focus-visible:ring-2 focus-visible:ring-primary disabled:cursor-not-allowed disabled:opacity-50"
            >
              {bulkLabel}
            </button>
          ) : null}
          <div className="mt-2 max-h-60 min-w-0 overflow-y-auto overscroll-contain" data-testid={testId ? `${testId}-options` : undefined}>
            {filteredOptions.length > 0 ? (
              <div className="grid w-full gap-1">
                {filteredOptions.map((option) => {
                  const optionDisabled = disabled || Boolean(option.disabled);
                  return (
                    <label
                      key={option.value}
                      className={`flex min-h-11 w-full min-w-0 cursor-pointer items-center gap-3 rounded-ds px-3 py-2 text-sm transition-colors hover:bg-secondary/70 has-[:disabled]:cursor-not-allowed has-[:disabled]:opacity-50 ${selected.has(option.value) ? "bg-secondary/40" : ""}`}
                    >
                      <input
                        type="checkbox"
                        checked={selected.has(option.value)}
                        disabled={optionDisabled}
                        onChange={(event) => toggleValue(option, event.target.checked)}
                        className="h-4 w-4 shrink-0 accent-primary"
                      />
                      <span className="min-w-0 break-words">{option.label}</span>
                    </label>
                  );
                })}
              </div>
            ) : (
              <p className="px-3 py-3 text-sm text-muted" role="status">{emptyLabel}</p>
            )}
          </div>
        </div>
      ) : null}
    </div>
  );
}
