"use client";
import dayjs from "dayjs";
import { Field, Input, Select } from "../../../../design-system";
import { fromPersianDigits, toPersianDigits } from "../../../../lib/persian-digits";
import { JalaliDatePicker } from "../../../../design-system/app-data-grid/jalali-date-picker";
import { OwnerReferencePicker } from "./preview-owner-reference-picker.tsx";
import type { OwnerOperator, OwnerRef } from "./preview-owner-conditions.ts";

export type Locale = "fa" | "en";
const operatorLabels: Record<OwnerOperator, readonly [string, string]> = {
  eq: ["برابر با","Equals"], ne: ["برابر نباشد با","Not equal"],
  any: ["شامل یکی از موارد باشد","Includes any"], all: ["شامل همه موارد باشد","Includes all"],
  none: ["شامل هیچ‌کدام نباشد","Excludes all"], gt: ["بزرگ‌تر از","Greater than"],
  gte: ["بزرگ‌تر یا مساوی","Greater or equal"], lt: ["کوچک‌تر از","Less than"],
  lte: ["کوچک‌تر یا مساوی","Less or equal"], between: ["بین دو مقدار","Between"],
};
export function OwnerOperatorSelect({value, options, locale, onChange}: {value:OwnerOperator;options:readonly OwnerOperator[];locale:Locale;onChange:(value:OwnerOperator)=>void}) {
  const label = locale === "fa" ? "عملگر" : "Operator";
  return <label className="grid min-w-0 gap-1 text-sm"><span>{label}</span>
    <Select aria-label={label} value={value} onChange={event=>onChange(event.target.value as OwnerOperator)}>
      {options.map(op=><option key={op} value={op}>{operatorLabels[op][locale==="fa"?0:1]}</option>)}
    </Select>
  </label>;
}
export function OwnerDecimalInput({label,value,locale,onChange,whole=false}: {label:string;value:string;locale:Locale;onChange:(value:string)=>void;whole?:boolean}) {
  const fa=locale==="fa";
  return <label className="grid min-w-0 gap-1 text-sm"><span>{label}</span>
    <Input inputMode={whole?"numeric":"decimal"} dir="ltr" value={fa?toPersianDigits(value).replace(".", "٫"):value} onChange={event=>{
      const next=fromPersianDigits(event.target.value).replace(/٫/g,".");
      if((whole?/^\d*$/:/^\d*(?:\.\d*)?$/).test(next)) onChange(next);
    }}/>
  </label>;
}
export function OwnerNumericBounds({operator,from,to,locale,whole,onChange}: {operator:OwnerOperator;from:string;to:string;locale:Locale;whole?:boolean;onChange:(from:string,to:string)=>void}) {
  const fa=locale==="fa";
  return <div className="grid min-w-0 gap-3 sm:grid-cols-2">
    <OwnerDecimalInput label={operator==="between"?(fa?"از مقدار":"From"):(fa?"مقدار":"Value")} value={from} locale={locale} whole={whole} onChange={next=>onChange(next,to)}/>
    {operator==="between"?<OwnerDecimalInput label={fa?"تا مقدار":"To"} value={to} locale={locale} whole={whole} onChange={next=>onChange(from,next)}/>:null}
  </div>;
}
export function OwnerCurrencyPicker({value,locale,onChange}: {value:OwnerRef|null;locale:Locale;onChange:(value:OwnerRef|null)=>void}) {
  return <OwnerReferencePicker kind="currency" single label={locale==="fa"?"ارز مبنای مقایسه":"Comparison currency"} locale={locale} value={value?[value]:[]} onChange={rows=>onChange(rows[0]??null)}/>;
}
export function OwnerDateInput({id,label,value,locale,onChange}: {id:string;label:string;value:string;locale:Locale;onChange:(value:string)=>void}) {
  return locale==="fa" ? <div className="grid min-w-0 gap-1 text-sm"><span>{label}</span><JalaliDatePicker locale="fa" ariaLabel={label} value={value ? dayjs(value + "T00:00:00").toISOString() : undefined} onChange={iso=>onChange(iso ? dayjs(iso).format("YYYY-MM-DD") : "")}/></div> :
    <Field id={id} label={label}><Input type="date" value={value} onChange={event=>onChange(event.target.value)}/></Field>;
}
