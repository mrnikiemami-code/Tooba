"use client";

import { Calendar, Clock } from "lucide-react";
import { formatJalaliDate } from "../../design-system/app-data-grid/jalali.ts";
import { DateChipStrip } from "./storefront-shipping-date-chips.tsx";
import type { StorefrontShippingGroupSchedule, StorefrontShippingGroupSelection } from "./storefront-shipping-group-schedule.ts";

/** روش‌های همین گروه: هزینهٔ گروه = هزینهٔ روش همان گروه (از سرور، بدون محاسبهٔ کلاینت). */
export function GroupSchedulePicker({
  schedule,
  selection,
  identity,
  onSelectDate,
  onSelectWindow,
}: {
  schedule: StorefrontShippingGroupSchedule | null;
  selection: StorefrontShippingGroupSelection | undefined;
  identity: string;
  onSelectDate: (value: string) => void;
  onSelectWindow: (value: string) => void;
}) {
  const deliveryDate = selection?.deliveryDate ?? "";
  const deliveryTime = selection?.deliveryTime ?? "";

  if (!schedule?.resolved) {
    return (
      <p
        className="mt-3 text-[11px] text-gray-500 bg-surface border border-dashed border-gray-200 rounded-xl p-3"
        data-testid={`shipping-group-schedule-pending-${identity}`}
      >
        زمان تحویل این گروه در دسترس نیست؛ مقصد یا روش این گروه را بررسی کنید. هیچ تاریخی به‌جای پاسخ
        سرور ساخته نمی‌شود.
      </p>
    );
  }

  return (
    <div className="mt-3 border-t border-dashed border-gray-200 pt-3" data-testid={`shipping-group-schedule-${identity}`}>
      <p className="text-[11px] md:text-xs font-bold text-gray-700 mb-1 flex items-center gap-1.5">
        <Calendar className="w-3.5 h-3.5 text-primary" />
        زمان تحویل این گروه (مستقل)
      </p>
      {schedule.minimumDeliveryDate ? (
        <p className="text-[11px] text-gray-500 mb-2">
          اولین نوبت ممکن:{" "}
          <span className="font-bold text-gray-800">
            {formatJalaliDate(`${schedule.minimumDeliveryDate}T12:00:00`, "fa")}
          </span>
        </p>
      ) : null}
      <DateChipStrip
        dates={schedule.dates}
        identity={identity}
        testIdPrefix="shipping-group-date"
        active={deliveryDate}
        disabledBefore={schedule.minimumDeliveryDate}
        onPick={onSelectDate}
      />
      <div className="mt-3">
        <p className="text-[11px] md:text-xs font-bold text-gray-700 mb-2">بازهٔ ساعت تحویل همین گروه</p>
        <div
          className="flex flex-wrap gap-2"
          data-testid={`shipping-group-time-${identity}`}
          role="radiogroup"
          aria-label="ساعت تحویل این گروه"
        >
          {schedule.timeWindows.map((t) => {
            const selected = deliveryTime === t.value;
            return (
              <button
                key={t.value}
                type="button"
                role="radio"
                aria-checked={selected}
                onClick={() => onSelectWindow(t.value)}
                className={`inline-flex items-center gap-2 rounded-2xl border-2 px-3 py-2.5 text-xs font-bold transition-all ${
                  selected
                    ? "border-primary bg-primary/5 text-primary"
                    : "border-gray-200 bg-gray-50 text-gray-600 hover:border-gray-300"
                }`}
                data-testid={`shipping-group-window-${identity}-${t.value}`}
              >
                <Clock className="size-3.5 shrink-0" />
                {t.label}
              </button>
            );
          })}
        </div>
      </div>
    </div>
  );
}

