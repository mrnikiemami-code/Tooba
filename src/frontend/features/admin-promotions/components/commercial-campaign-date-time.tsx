"use client";

import dayjs from "dayjs";
import { Field, Input } from "../../../design-system";
import { JalaliDatePicker } from "../../../design-system/app-data-grid/jalali-date-picker";
import { useRegistryLocale } from "../../../lib/i18n/locale-context";
import { promotionCustomerMessagesFor } from "../../../lib/i18n/promotion-customer-messages.ts";

export function CommercialCampaignDateTime({ id, label, value, onChange, disabled }: {
  id: string; label: string; value: string; onChange: (value: string) => void; disabled: boolean;
}) {
  const { locale } = useRegistryLocale();
  const copy = promotionCustomerMessagesFor(locale.culture);
  const date = dayjs(value);
  const valid = Boolean(value) && date.isValid();
  if (locale.calendar !== "jalali") return <Field id={id} label={label}><Input type="datetime-local"
    disabled={disabled} value={valid ? date.format("YYYY-MM-DDTHH:mm") : ""} onChange={event => {
      const next = dayjs(event.target.value);
      onChange(event.target.value && next.isValid() ? next.toISOString() : "");
    }} /></Field>;
  return <fieldset disabled={disabled} className="min-w-0 space-y-1" data-testid={id}>
    <legend className="text-sm font-medium">{label}</legend>
    <div className="grid min-w-0 grid-cols-[minmax(0,1fr)_minmax(0,6.5rem)] gap-2">
      <JalaliDatePicker value={valid ? value : undefined} locale="fa" ariaLabel={label} onChange={iso => {
        if (disabled) return;
        if (!iso) { onChange(""); return; }
        const next = dayjs(iso).hour(valid ? date.hour() : 0).minute(valid ? date.minute() : 0).second(0).millisecond(0);
        onChange(next.isValid() ? next.toISOString() : "");
      }} />
      <Input type="time" dir="ltr" aria-label={label + " — " + copy.commercialCampaignTime} disabled={disabled || !valid}
        value={valid ? date.format("HH:mm") : ""} onChange={event => {
          const [hour, minute] = event.target.value.split(":").map(Number);
          if (valid && event.target.value && Number.isFinite(hour) && Number.isFinite(minute))
            onChange(date.hour(hour).minute(minute).second(0).millisecond(0).toISOString());
        }} />
    </div>
  </fieldset>;
}
