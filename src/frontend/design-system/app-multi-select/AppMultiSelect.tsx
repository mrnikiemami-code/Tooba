"use client";

import { useEffect, useId, useMemo, useRef, useState } from "react";
import { ChevronDown } from "lucide-react";
import { AppMultiSelectServer, type AppMultiSelectServerProps } from "./AppMultiSelectServer.tsx";
export type { AppMultiSelectServerProps } from "./AppMultiSelectServer.tsx";
import {
  filterAppMultiSelectOptions,
  summarizeAppMultiSelectSelection,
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
  /** Maximum number of selected labels shown in the compact vertical summary. */
  selectedPreviewLimit?: number;
  selectedCountLabel: (count: number) => string;
  moreSelectedLabel: (count: number) => string;
  /** Locale-aware number formatting remains owned by the caller. */
  formatCount: (count: number) => string;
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
  selectedPreviewLimit = 4,
  selectedCountLabel,
  moreSelectedLabel,
  formatCount,
}: AppMultiSelectLocalProps) {
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState("");
  const rootRef = useRef<HTMLDivElement>(null);
  const triggerRef = useRef<HTMLButtonElement>(null);
  const searchRef = useRef<HTMLInputElement>(null);
  const listId = useId();

  const selectedValues = useMemo(() => [...new Set(value)], [value]);
  const summary = useMemo(
    () => summarizeAppMultiSelectSelection(options, selectedValues, selectedPreviewLimit),
    [options, selectedValues, selectedPreviewLimit],
  );
  const filteredOptions = useMemo(
    () => filterAppMultiSelectOptions(options, query),
    [options, query],
  );
  const selected = useMemo(() => new Set(selectedValues), [selectedValues]);

  useEffect(() => {
    if (!open) return;
    searchRef.current?.focus();

    const onPointerDown = (event: PointerEvent) => {
      if (event.target instanceof Node && !rootRef.current?.contains(event.target)) {
        setOpen(false);
        setQuery("");
      }
    };
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key !== "Escape") return;
      event.preventDefault();
      setOpen(false);
      setQuery("");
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
        aria-controls={listId}
        disabled={disabled}
        onClick={() => {
          setOpen((current) => !current);
          if (open) setQuery("");
        }}
        data-testid={testId}
        className="flex min-h-11 w-full min-w-0 items-center justify-between gap-2 rounded-ds border border-border bg-surface px-3 text-start text-sm disabled:cursor-not-allowed disabled:opacity-50"
      >
        <span className="min-w-0 truncate">
          {summary.selectedCount > 0 ? selectedCountLabel(summary.selectedCount) : placeholder ?? label}
        </span>
        {summary.selectedCount > 0 ? (
          <span className="shrink-0 rounded-full bg-secondary px-2 py-0.5 text-xs tabular-nums">
            {formatCount(summary.selectedCount)}
          </span>
        ) : null}
        <ChevronDown size={16} className={`shrink-0 transition-transform ${open ? "rotate-180" : ""}`} aria-hidden />
      </button>

      {summary.visible.length > 0 ? (
        <ul
          className="mt-2 grid min-w-0 gap-1"
          aria-label={`${label} selected values`}
          data-testid={testId ? `${testId}-selected-summary` : undefined}
        >
          {summary.visible.map((item) => (
            <li
              key={item.value}
              className="flex min-w-0 items-start gap-2 rounded-ds border border-border/70 bg-secondary/40 px-3 py-2 text-sm"
            >
              <span className="mt-1.5 h-2 w-2 shrink-0 rounded-full bg-primary" aria-hidden="true" />
              <span className="min-w-0 break-words">{item.label}</span>
            </li>
          ))}
          {summary.hiddenCount > 0 ? (
            <li className="px-3 py-1 text-xs text-muted">
              {moreSelectedLabel(summary.hiddenCount)}
            </li>
          ) : null}
        </ul>
      ) : null}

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

          <div className="mt-2 max-h-60 min-w-0 overflow-y-auto overscroll-contain" data-testid={testId ? `${testId}-options` : undefined}>
            {filteredOptions.length > 0 ? (
              <div className="grid w-full gap-1">
                {filteredOptions.map((option) => {
                  const optionDisabled = disabled || Boolean(option.disabled);
                  return (
                    <label
                      key={option.value}
                      className="flex min-h-11 w-full min-w-0 cursor-pointer items-center gap-3 rounded-ds px-3 py-2 text-sm transition-colors hover:bg-secondary/70 has-[:disabled]:cursor-not-allowed has-[:disabled]:opacity-50"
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
