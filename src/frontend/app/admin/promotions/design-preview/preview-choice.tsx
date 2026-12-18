"use client";

/**
 * TOOBA-PROMOTION-P0 — انتخاب‌گر مشترک و محدود (پیش‌نمایش طراحی).
 *
 * فقط از `SearchableSelect` مشترک استفاده می‌کند و هیچ ورودی «شناسه با کاما» ندارد:
 * گزینه‌ها از کاتالوگ نمونهٔ صریح می‌آیند و انتخاب‌شده‌ها به شکل چیپ نمایش داده می‌شوند.
 * شناسه‌های فنی داخلی می‌مانند و برچسب خوانا به کاربر نشان داده می‌شود.
 */

import { promotionPreviewOwnerText } from "../../../../lib/i18n/promotion-preview-owner-messages.ts";
import { Button, SearchableSelect, type SearchableSelectOption } from "../../../../design-system";
import { resolveRegistryFixtureLabel, type RegistryLocaleState } from "../../../../lib/i18n/registry-locale-model.ts";
import { previewLocaleLanguageId, type PreviewLocale, type PreviewLocalizedText } from "./preview-model.ts";
import type { PreviewMessages } from "./preview-i18n.ts";

export type PreviewChoiceEntry = { id: string; labels: PreviewLocalizedText };

export function previewChoiceOptions(
  entries: readonly PreviewChoiceEntry[],
  locale: PreviewLocale,
): SearchableSelectOption[] {
  const languageId = previewLocaleLanguageId(locale);
  return entries.map((entry) => {
    const label = entry.labels[languageId] ?? entry.labels["lang-fa"] ?? entry.id;
    return { value: entry.id, label, searchText: `${label} ${entry.labels["lang-fa"] ?? ""} ${entry.labels["lang-en"] ?? ""} ${entry.id}` };
  });
}

/** Registry-aware path for sample choices; legacy callers are preserved until their own migration. */
export function previewRegistryChoiceOptions(entries: readonly PreviewChoiceEntry[], registry: RegistryLocaleState): SearchableSelectOption[] {
  return entries.map(entry => {
    const label = resolveRegistryFixtureLabel(entry.labels, registry, entry.id);
    return { value: entry.id, label, searchText: [label, ...Object.values(entry.labels), entry.id].join(" ") };
  });
}

export function PreviewMultiChoice({
  label,
  values,
  options,
  locale,
  messages,
  onChange,
  testId,
}: {
  label: string;
  values: readonly string[];
  options: SearchableSelectOption[];
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (values: string[]) => void;
  testId?: string;
}) {
  const selected = options.filter((option) => values.includes(option.value));
  const available = options.filter((option) => !values.includes(option.value));
  return (
    <div className="min-w-0 space-y-1.5" data-testid={testId}>
      <SearchableSelect
        label={label}
        placeholder={messages.choiceSearch}
        searchLabel={promotionPreviewOwnerText(locale, "searchNameOrCode")}
        emptyLabel={messages.choiceEmpty}
        fitViewport
        value=""
        options={available}
        onChange={(id) => {
          if (id && !values.includes(id)) onChange([...values, id]);
        }}
        testId={testId ? `${testId}-select` : undefined}
      />
      {selected.length > 0 ? (
        <div className="flex flex-wrap gap-1" role="list" aria-label={messages.choiceSelected}>
          {selected.map((option) => (
            <Button
              key={option.value}
              type="button"
              tone="secondary"
              className="px-2 text-xs"
              onClick={() => onChange(values.filter((value) => value !== option.value))}
            >
              {option.label} ×
            </Button>
          ))}
        </div>
      ) : null}
      <div className="flex flex-wrap items-center gap-2">
        {selected.length > 0 ? (
          <>
            <span className="text-[11px] text-muted">{messages.choiceSelectedCount.replace("{count}", String(selected.length))}</span>
            <Button type="button" tone="ghost" className="px-2 text-[11px]" onClick={() => onChange([])}>
              {messages.choiceClear}
            </Button>
          </>
        ) : null}
      </div>
      <p className="text-[11px] text-muted">{messages.choiceMockNote}</p>
    </div>
  );
}
