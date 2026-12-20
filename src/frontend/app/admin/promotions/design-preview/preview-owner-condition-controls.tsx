"use client";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionPreviewOwnerText } from "../../../../lib/i18n/promotion-preview-owner-messages.ts";
import dayjs from "dayjs";
import { AppConditionOperator, Field, Input } from "../../../../design-system";
import { formatMoneyWhole, localizeDigits, moneyLocaleDigits, toAsciiNumberDigits } from "../../../../lib/i18n/money-input.ts";
import { JalaliDatePicker } from "../../../../design-system/app-data-grid/jalali-date-picker";
import { OwnerReferencePicker } from "./preview-owner-reference-picker.tsx";
import type { OwnerOperator, OwnerRef } from "./preview-owner-conditions.ts";

export type Locale = string;
const operatorLabelsKeys = { eq: "operatorLabelEq", ne: "operatorLabelNe", any: "operatorLabelAny", all: "operatorLabelAll", none: "operatorLabelNone", gt: "operatorLabelGt", gte: "operatorLabelGte", lt: "operatorLabelLt", lte: "operatorLabelLte", between: "operatorLabelBetween" } as const;
export function OwnerOperatorSelect({value, options, locale, onChange, disabled}: {value:OwnerOperator;options:readonly OwnerOperator[];locale:Locale;onChange:(value:OwnerOperator)=>void;disabled?:boolean}) {
  return <AppConditionOperator label={promotionPreviewOwnerText(locale, "operator")} value={value} disabled={disabled}
    options={options.map(op=>({value:op,label:promotionPreviewOwnerText(locale, operatorLabelsKeys[op])}))} onChange={onChange}/>;
}
export function OwnerDecimalInput({label,value,onChange,whole=false}: {label:string;value:string;locale:Locale;onChange:(value:string)=>void;whole?:boolean}) {
  const {culture}=useRegistryLocale().locale;
  const {group,decimal}=moneyLocaleDigits(culture);
  const [integer="",fraction]=value.split(".");
  const display=formatMoneyWhole(integer,culture)+(fraction===undefined?"":decimal+localizeDigits(fraction,culture));
  return <label className="grid min-w-0 gap-1 text-sm"><span>{label}</span>
    <Input inputMode={whole?"numeric":"decimal"} dir="ltr" value={display} onChange={event=>{
      const next=toAsciiNumberDigits(event.target.value).split(group).join("").replace(decimal,".").replace(/٫/g,".");
      if((whole?/^\d*$/:/^\d*(?:\.\d*)?$/).test(next)) onChange(next);
    }}/>
  </label>;
}
export function OwnerNumericBounds({operator,from,to,locale,whole,onChange}: {operator:OwnerOperator;from:string;to:string;locale:Locale;whole?:boolean;onChange:(from:string,to:string)=>void}) {
  return <div className="grid min-w-0 gap-3 sm:grid-cols-2">
    <OwnerDecimalInput label={operator==="between"?(promotionPreviewOwnerText(locale, "from")):(promotionPreviewOwnerText(locale, "value"))} value={from} locale={locale} whole={whole} onChange={next=>onChange(next,to)}/>
    {operator==="between"?<OwnerDecimalInput label={promotionPreviewOwnerText(locale, "to")} value={to} locale={locale} whole={whole} onChange={next=>onChange(from,next)}/>:null}
  </div>;
}
export function OwnerCurrencyPicker({value,locale,onChange}: {value:OwnerRef|null;locale:Locale;onChange:(value:OwnerRef|null)=>void}) {
  return <OwnerReferencePicker kind="currency" single label={promotionPreviewOwnerText(locale, "comparisonCurrency")} locale={locale} value={value?[value]:[]} onChange={rows=>onChange(rows[0]??null)}/>;
}
export function OwnerDateInput({id,label,value,locale,onChange}: {id:string;label:string;value:string;locale:Locale;onChange:(value:string)=>void}) {
  const { calendar } = useRegistryLocale().locale;
  return calendar === "jalali" ? <div className="grid min-w-0 gap-1 text-sm"><span>{label}</span><JalaliDatePicker locale="fa" ariaLabel={label} value={value ? dayjs(value + "T00:00:00").toISOString() : undefined} onChange={iso=>onChange(iso ? dayjs(iso).format("YYYY-MM-DD") : "")}/></div> :
    <Field id={id} label={label}><Input type="date" value={value} onChange={event=>onChange(event.target.value)}/></Field>;
}
