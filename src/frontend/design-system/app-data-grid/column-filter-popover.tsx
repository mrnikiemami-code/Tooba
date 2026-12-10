"use client";

import { useEffect, useId, useRef, useState, type ReactNode } from "react";
import { Portal } from "../primitives/Portal";

/** پنل شناور app-owned — خارج از AG Grid popup/menu؛ anchor به دکمهٔ header. */
export function ColumnFilterPopover({
  open,
  onClose,
  anchorRef,
  title,
  children,
  width = 400,
  testId = "column-filter-popover",
}: {
  open: boolean;
  onClose: () => void;
  anchorRef: React.RefObject<HTMLElement | null>;
  title: string;
  children: ReactNode;
  width?: number;
  testId?: string;
}) {
  const panelRef = useRef<HTMLDivElement>(null);
  const titleId = useId();
  const [style, setStyle] = useState<{ top: number; left: number; width: number; maxHeight?: number }>({ top: 0, left: 0, width });
  // A body portal cannot receive input behind a native modal. Resolve the actual
  // owner from the trigger, never from the first globally open dialog.
  const portalContainer = open ? anchorRef.current?.closest<HTMLDialogElement>("dialog[open]") ?? null : null;

  useEffect(() => {
    if (!open) return;
    const anchor = anchorRef.current;
    if (!anchor) return;

    function reposition() {
      const rect = anchor!.getBoundingClientRect();
      const ownerRect = portalContainer?.getBoundingClientRect();
      const minX = Math.max(8, (ownerRect?.left ?? 0) + 8);
      const maxX = Math.min(window.innerWidth - 8, (ownerRect?.right ?? window.innerWidth) - 8);
      const minY = Math.max(8, (ownerRect?.top ?? 0) + 8);
      const maxY = Math.min(window.innerHeight - 8, (ownerRect?.bottom ?? window.innerHeight) - 8);
      const panelWidth = Math.max(1, Math.min(width, maxX - minX));
      const maxHeight = Math.max(1, maxY - minY);
      const panelHeight = Math.min(panelRef.current?.offsetHeight || 320, maxHeight);
      const rtl = getComputedStyle(anchor!).direction === "rtl";
      const preferredLeft = rtl ? rect.right - panelWidth : rect.left;
      const left = Math.max(minX, Math.min(preferredLeft, maxX - panelWidth));
      const below = rect.bottom + 8;
      const above = rect.top - 8 - panelHeight;
      const top = Math.max(minY, Math.min(below + panelHeight <= maxY ? below : above, maxY - panelHeight));
      setStyle(previous => previous.top === top && previous.left === left && previous.width === panelWidth && previous.maxHeight === maxHeight
        ? previous : { top, left, width: panelWidth, maxHeight });
    }

    reposition();
    const frame = window.requestAnimationFrame(reposition);
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== "Escape") return;
      // A nested calendar gets the first Escape, without cancelling its owning native dialog.
      if (document.querySelector("[data-jalali-picker-panel]")) { event.preventDefault(); return; }
      event.preventDefault();
      event.stopPropagation();
      onClose();
    };
    const onDoc = (event: MouseEvent) => {
      const target = event.target as Node;
      if (panelRef.current?.contains(target)) return;
      if (anchorRef.current?.contains(target)) return;
      if ((event.target as HTMLElement | null)?.closest?.("[data-jalali-picker-panel]")) return;
      onClose();
    };
    window.addEventListener("resize", reposition);
    window.addEventListener("scroll", reposition, true);
    document.addEventListener("keydown", onKey, true);
    document.addEventListener("mousedown", onDoc);
    return () => {
      window.removeEventListener("resize", reposition);
      window.removeEventListener("scroll", reposition, true);
      window.cancelAnimationFrame(frame);
      document.removeEventListener("keydown", onKey, true);
      document.removeEventListener("mousedown", onDoc);
    };
  }, [open, onClose, anchorRef, width, portalContainer]);

  useEffect(() => {
    if (!open) return;
    const frame = window.requestAnimationFrame(() => {
      panelRef.current?.querySelector<HTMLElement>("input,select,button")?.focus();
    });
    return () => window.cancelAnimationFrame(frame);
  }, [open]);

  if (!open) return null;

  const isMobile = typeof window !== "undefined" && window.innerWidth < 768;

  if (isMobile) {
    return (
      <Portal container={portalContainer}>
        <div className="fixed inset-0 z-[var(--z-popover)] flex flex-col justify-end bg-foreground/35" data-testid={testId}>
          <button type="button" className="absolute inset-0" aria-label="بستن" onClick={onClose} />
          <div
            ref={panelRef}
            role="dialog"
            aria-labelledby={titleId}
            className="relative max-h-[85vh] overflow-y-auto rounded-t-2xl border border-border bg-surface-elevated p-4 shadow-ds"
            data-app-filter-panel
          >
            <div className="mb-3 flex items-center justify-between gap-2">
              <h3 id={titleId} className="text-base font-semibold">
                {title}
              </h3>
              <button type="button" className="rounded-ds px-2 py-1 text-lg text-muted hover:bg-secondary" onClick={onClose} aria-label="بستن">
                ×
              </button>
            </div>
            {children}
          </div>
        </div>
      </Portal>
    );
  }

  return (
    <Portal container={portalContainer}>
      <div
        ref={panelRef}
        role="dialog"
        aria-labelledby={titleId}
        className="fixed z-[var(--z-popover)] overflow-y-auto overscroll-contain rounded-2xl border border-border bg-surface-elevated p-4 shadow-ds"
        style={{ top: style.top, left: style.left, width: style.width, maxHeight: style.maxHeight }}
        data-testid={testId}
        data-app-filter-panel
      >
        <div className="mb-3 flex items-center justify-between gap-2">
          <h3 id={titleId} className="text-base font-semibold">
            {title}
          </h3>
          <button type="button" className="rounded-ds px-2 py-1 text-lg text-muted hover:bg-secondary" onClick={onClose} aria-label="بستن">
            ×
          </button>
        </div>
        {children}
      </div>
    </Portal>
  );
}
