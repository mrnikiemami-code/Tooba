"use client";

import { useEffect, useLayoutEffect, useRef, useState } from "react";
import {
  formatMoneyInput,
  moneyCaretDigitCount,
  moneyCaretForDigitCount,
  parseMoneyInput,
} from "../../lib/i18n/money-input.ts";

function canonicalOf(value: number | null | undefined): string {
  if (value === null || value === undefined || !Number.isFinite(value)) return "";
  if (Number.isInteger(value)) return String(value);
  const text = String(value);
  if (!/e/i.test(text)) return text.replace(/0+$/, "").replace(/\.$/, "");
  const fixed = value.toFixed(8).replace(/0+$/, "").replace(/\.$/, "");
  return fixed;
}

/**
 * Central registry-aware monetary input.
 *
 * Displays grouping separators and native digits for the active culture while editing and on blur; the
 * stored value stays a canonical number with the currency's trusted decimal precision. Invalid text is
 * kept visibly invalid and never emits another amount (`onChange(previous, false)`).
 */
export function MoneyInput({
  value,
  onChange,
  culture,
  decimalPlaces,
  testId,
  ariaLabel,
  placeholder = "0",
  className = "",
  disabled = false,
  suffix,
  invalidText,
  onInvalidTextChange,
}: {
  value: number | null | undefined;
  onChange: (value: number | null, valid: boolean, canonical: string) => void;
  culture: string;
  decimalPlaces: number;
  testId: string;
  ariaLabel?: string;
  placeholder?: string;
  className?: string;
  disabled?: boolean;
  suffix?: string;
  /** Controlled invalid text so malformed input survives pagination/unmount and keeps blocking validation. */
  invalidText?: string | null;
  onInvalidTextChange?: (text: string | null) => void;
}) {
  const initial = canonicalOf(value);
  const controlled = invalidText !== undefined;
  const [text, setText] = useState(() => controlled && invalidText ? invalidText : formatMoneyInput(initial, culture));
  const [invalid, setInvalid] = useState(() => Boolean(controlled && invalidText));
  const input = useRef<HTMLInputElement>(null);
  const pendingCaret = useRef<number | null>(null);
  const emittedCanonical = useRef(initial);
  const lastValid = useRef<number | null>(value ?? null);
  const trustedDisplay = useRef(true);

  useEffect(() => {
    const external = canonicalOf(value);
    if (external !== emittedCanonical.current) {
      emittedCanonical.current = external;
      lastValid.current = value ?? null;
      setText(formatMoneyInput(external, culture));
      setInvalid(false);
      trustedDisplay.current = true;
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [value]);

  useEffect(() => {
    if (invalid) return;
    setText(formatMoneyInput(emittedCanonical.current, culture));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [culture]);

  useEffect(() => {
    if (!controlled) return;
    if (invalidText) {
      setText(invalidText);
      setInvalid(true);
    } else {
      setInvalid(false);
      setText(formatMoneyInput(emittedCanonical.current, culture));
    }
    // Controlled invalid text is the external source of truth for this field.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [invalidText]);

  useLayoutEffect(() => {
    const anchor = pendingCaret.current;
    pendingCaret.current = null;
    const element = input.current;
    if (anchor === null || element === null) return;
    const caret = moneyCaretForDigitCount(text, anchor);
    element.setSelectionRange(caret, caret);
  }, [text]);

  return (
    <span className={suffix
      ? `inline-flex w-full min-w-0 items-center gap-2 rounded-lg border bg-surface px-2 focus-within:ring-2 focus-within:ring-primary ${invalid ? "border-danger" : "border-border"}`
      : "relative inline-flex min-w-0 items-center"}>
      <input
        ref={input}
        type="text"
        inputMode={decimalPlaces > 0 ? "decimal" : "numeric"}
        dir="ltr"
        className={`min-h-11 w-full min-w-0 text-sm text-foreground ${suffix ? "flex-1 border-0 bg-transparent p-0 !outline-none !ring-0 [text-align:match-parent]" : "rounded-lg border border-border bg-surface px-2 aria-[invalid=true]:border-danger"} ${className}`}
        value={text}
        placeholder={placeholder}
        disabled={disabled}
        aria-label={ariaLabel}
        aria-invalid={invalid}
        data-testid={testId}
        onChange={(event) => {
          const element = event.target;
          const raw = element.value;
          const caret = element.selectionStart ?? raw.length;
          const digitsBefore = moneyCaretDigitCount(raw, caret);
          const inputType = (event.nativeEvent as InputEvent | undefined)?.inputType ?? "";
          const strict = /insertFromPaste|insertFromPasteAsQuotation|insertFromDrop|insertReplacementText/.test(inputType);
          const parsed = parseMoneyInput(raw, culture, decimalPlaces, { trustedGrouping: trustedDisplay.current && !strict });
          trustedDisplay.current = parsed.valid;
          pendingCaret.current = digitsBefore;
          if (parsed.valid) {
            emittedCanonical.current = parsed.canonical;
            const numeric = parsed.canonical === "" ? null : Number(parsed.canonical);
            lastValid.current = numeric;
            setText(formatMoneyInput(parsed.canonical, culture));
            setInvalid(false);
            onInvalidTextChange?.(null);
            onChange(numeric, true, parsed.canonical);
          } else {
            setText(raw);
            setInvalid(true);
            onInvalidTextChange?.(raw);
            onChange(lastValid.current, false, emittedCanonical.current);
          }
        }}
        onBlur={() => {
          if (!invalid) setText(formatMoneyInput(emittedCanonical.current, culture));
        }}
      />
      {suffix ? <span aria-hidden className="pointer-events-none max-w-[45%] shrink-0 break-words text-[11px] text-muted" title={suffix}>{suffix}</span> : null}
    </span>
  );
}
