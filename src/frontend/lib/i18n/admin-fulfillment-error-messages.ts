export const FULFILLMENT_OPERATION_ERROR_MESSAGES: Record<string, { fa: string; en: string }> = {
  "fulfillment.tracking.locked_after_dispatch": {
    fa: "پس از ارسال نمی‌توان کد رهگیری را اصلاح کرد.",
    en: "Tracking cannot be corrected after dispatch.",
  },
  "fulfillment.tracking.nothing_to_correct": {
    fa: "ابتدا کد رهگیری را ثبت کنید.",
    en: "Assign tracking before correcting it.",
  },
  "fulfillment.tracking.invalid_state": {
    fa: "اصلاح کد رهگیری در این وضعیت مرسوله مجاز نیست.",
    en: "Tracking correction is not allowed in the current shipment state.",
  },
  "fulfillment.work_queue.cross_seller": {
    fa: "انتخاب چندفروشنده برای عملیات گروهی مجاز نیست.",
    en: "Cross-seller bulk selection is not allowed.",
  },
  "fulfillment.work_queue.incompatible": {
    fa: "انتخاب ناسازگار است؛ همهٔ ردیف‌ها باید همان عملیات مجاز را داشته باشند.",
    en: "Incompatible selection; all rows must share the same allowed action.",
  },
  "fulfillment.work_queue.bulk_unsupported": {
    fa: "این عملیات گروهی پشتیبانی نمی‌شود.",
    en: "This bulk action is not supported.",
  },
  "fulfillment.work_queue.bulk_empty": {
    fa: "هیچ ردیفی برای عملیات گروهی انتخاب نشده است.",
    en: "No rows were selected for the bulk action.",
  },
  "fulfillment.work_queue.bulk_failed": {
    fa: "عملیات گروهی ارسال ناموفق بود.",
    en: "The fulfillment bulk operation failed.",
  },
  "fulfillment.work_queue.shipment_missing": {
    fa: "مرسولهٔ معتبر برای این عملیات یافت نشد.",
    en: "No valid shipment was found for this operation.",
  },
  "fulfillment.work_queue.row_mismatch": {
    fa: "ردیف انتخاب‌شده با دادهٔ سرور هم‌خوان نیست.",
    en: "The selected row does not match server data.",
  },
  "fulfillment.missing": {
    fa: "ارسال یافت نشد.",
    en: "Fulfillment was not found.",
  },
  "fulfillment.order.not_found": {
    fa: "سفارش مرتبط با این ارسال یافت نشد.",
    en: "The seller order behind this fulfillment was not found.",
  },
  "fulfillment.order.payment_not_authorized": {
    fa: "این سفارش هنوز پرداخت/تأمین تأییدشده ندارد؛ آماده‌سازی و ارسال فیزیکی پس از تأیید پرداخت ممکن است.",
    en: "This order has no confirmed payment/supply authorization yet; physical preparation and dispatch require payment confirmation.",
  },
  "fulfillment.dispatch.invalid_state": {
    fa: "ارسال در وضعیت فعلی مرسوله مجاز نیست.",
    en: "Dispatch is not allowed in the current shipment state.",
  },
  "fulfillment.dispatch.tracking_required": {
    fa: "بدون کد رهگیری نمی‌توان ارسال کرد.",
    en: "A tracking reference is required before dispatch.",
  },
  "fulfillment.tracking.duplicate": {
    fa: "این کد رهگیری قبلاً ثبت شده است.",
    en: "This tracking code is already registered.",
  },
  "fulfillment.dispatch.already_dispatched": {
    fa: "این مرسوله قبلاً ارسال شده است.",
    en: "This shipment has already been dispatched.",
  },
  "fulfillment.shipment.void_after_dispatch": {
    fa: "پس از ارسال نمی‌توان مرسوله را ابطال کرد.",
    en: "A shipment cannot be voided after dispatch.",
  },
  "fulfillment.shipment.void_invalid_state": {
    fa: "ابطال مرسوله در این وضعیت مجاز نیست.",
    en: "The shipment cannot be voided in the current state.",
  },
  "fulfillment.nondelivery.reason_required": {
    fa: "دلیل عدم تحویل را انتخاب کنید.",
    en: "Select a non-delivery reason.",
  },
  "fulfillment.nondelivery.reason_invalid": {
    fa: "دلیل عدم تحویل معتبر نیست.",
    en: "The non-delivery reason is not valid.",
  },
  "fulfillment.nondelivery.note_invalid": {
    fa: "توضیح عدم تحویل بیش از حد مجاز است.",
    en: "The non-delivery note is too long.",
  },
  "fulfillment.nondelivery.after_delivered": {
    fa: "برای مرسولهٔ تحویل‌شده عدم تحویل ثبت نمی‌شود.",
    en: "A delivered parcel cannot be marked non-delivered.",
  },
  "fulfillment.nondelivery.invalid_status": {
    fa: "ثبت عدم تحویل در وضعیت فعلی مرسوله مجاز نیست.",
    en: "Non-delivery is not allowed in the current parcel state.",
  },
  "fulfillment.nondelivery.already_returning": {
    fa: "این مرسوله در مسیر برگشت به مبدأ است.",
    en: "This parcel is already returning to origin.",
  },
  "fulfillment.nondelivery.conflict": {
    fa: "این مرسوله پیش‌تر به‌عنوان عدم تحویل ثبت شده است.",
    en: "This parcel is already recorded as non-delivered.",
  },
  "fulfillment.return.invalid_status": {
    fa: "شروع برگشت در وضعیت فعلی مرسوله مجاز نیست.",
    en: "Starting the return is not allowed in the current parcel state.",
  },
  "fulfillment.return.already_received": {
    fa: "دریافت این مرسوله در مبدأ قبلاً تأیید شده است.",
    en: "The origin receipt of this parcel is already confirmed.",
  },
  "fulfillment.return.receipt_invalid_status": {
    fa: "تأیید دریافت در مبدأ در وضعیت فعلی مرسوله مجاز نیست.",
    en: "The origin receipt is not allowed in the current parcel state.",
  },
  "fulfillment.return.receipt_already_recorded": {
    fa: "رسید دریافت این مرسوله قبلاً ثبت شده است.",
    en: "A receipt is already recorded for this parcel.",
  },
  "fulfillment.return.receipt_conflict": {
    fa: "رسید ثبت‌شده با اطلاعات ارسالی هم‌خوان نیست.",
    en: "The recorded receipt does not match the submitted lines.",
  },
  "fulfillment.resend.original_required": {
    fa: "مرسولهٔ مرجوعی برای ارسال مجدد مشخص نیست.",
    en: "The returned original parcel is missing.",
  },
  "fulfillment.resend.original_not_returned": {
    fa: "ارسال مجدد فقط پس از تأیید دریافت در مبدأ ممکن است.",
    en: "A resend requires a confirmed origin receipt.",
  },
  "fulfillment.resend.method_mismatch": {
    fa: "روش ارسال مجدد با روش پذیرفته‌شدهٔ اولیه هم‌خوان نیست.",
    en: "The resend method does not match the original accepted method.",
  },
  "fulfillment.resend.line_foreign": {
    fa: "این قلم در مرسولهٔ مرجوعی وجود ندارد.",
    en: "This line does not belong to the returned parcel.",
  },
  "fulfillment.resend.exceeds_returned": {
    fa: "تعداد ارسال مجدد از مقدار سالم دریافتی بیشتر است.",
    en: "The resend quantity exceeds the usable received quantity.",
  },
  "fulfillment.resend.concurrency_conflict": {
    fa: "ظرفیت برگشتی هم‌زمان تغییر کرد؛ فهرست را تازه‌سازی کنید و دوباره تلاش کنید.",
    en: "The returned capacity changed concurrently; refresh and try again.",
  },
  // TB-263: the damaged-goods decision family. Every code the owning aggregate can answer with must have a
  // concise operator sentence, so a known refusal is never presented as an unknown result.
  "fulfillment.damage.replacement_unavailable": {
    fa: "موجودی سالم این کالا برای جایگزینی کافی نیست؛ تصمیم ثبت شد و با رسیدن موجودی سالم همان تصمیم ادامه می‌یابد.",
    en: "No healthy stock for the replacement right now; the decision is recorded and continues when stock arrives.",
  },
  "fulfillment.damage.original_reservation_missing": {
    fa: "رزرو فروش اصلی این کالا قابل اثبات نیست؛ جایگزینی بدون آن انجام نمی‌شود.",
    en: "The original sale reservation cannot be proven; the replacement does not proceed without it.",
  },
  "fulfillment.damage.reservation_conflict": {
    fa: "رزرو دیگری به این جایگزینی متصل شده است؛ وضعیت مرسوله را تازه‌سازی کنید.",
    en: "Another reservation is already attached to this replacement; refresh the parcel state.",
  },
  "fulfillment.damage.replacement_conflict": {
    fa: "مرسولهٔ جایگزین دیگری به این تصمیم متصل شده است؛ وضعیت مرسوله را تازه‌سازی کنید.",
    en: "Another replacement parcel is already attached to this decision; refresh the parcel state.",
  },
  "fulfillment.damage.resolution_intent_conflict": {
    fa: "این درخواست با تصمیم ثبت‌شدهٔ کالای آسیب‌دیده یکسان نیست؛ همان تصمیم ثبت‌شده را ادامه دهید.",
    en: "This request differs from the recorded damaged-goods decision; continue that recorded decision.",
  },
  "fulfillment.damage.exceeds_outstanding": {
    fa: "مقدار واردشده از مقدار آسیب‌دیدهٔ تعیین‌تکلیف‌نشدهٔ همین مرسوله بیشتر است.",
    en: "The quantity exceeds this parcel line's outstanding damaged quantity.",
  },
  "fulfillment.damage.no_damaged_quantity": {
    fa: "این قلم مرسوله مقدار آسیب‌دیده ندارد.",
    en: "This parcel line carries no damaged quantity.",
  },
  "fulfillment.damage.obligation_already_settled": {
    fa: "این اقلام به مشتری تحویل شده‌اند؛ جایگزینی برای آن‌ها قابل تأمین نیست.",
    en: "These units were delivered to the customer; no replacement can be provided for them.",
  },
  "fulfillment.damage.source_not_returned": {
    fa: "این مرسوله هنوز در مبدأ دریافت فیزیکی نشده است.",
    en: "This parcel has not been physically received back at origin yet.",
  },
  "fulfillment.damage.receipt_missing": {
    fa: "برای این مرسوله رسید دریافت در مبدأ ثبت نشده است.",
    en: "No origin receipt is recorded for this parcel.",
  },
  "fulfillment.damage.line_foreign": {
    fa: "این قلم سفارش به مرسولهٔ انتخاب‌شده تعلق ندارد.",
    en: "This order line does not belong to the selected parcel.",
  },
  "fulfillment.damage.resolution_cancelled": {
    fa: "این تصمیم کالای آسیب‌دیده پیش از ارسال لغو شده است.",
    en: "This damaged-goods decision was cancelled before dispatch.",
  },
  "fulfillment.damage.resolution_not_open": {
    fa: "این تصمیم کالای آسیب‌دیده دیگر باز نیست؛ وضعیت مرسوله را تازه‌سازی کنید.",
    en: "This damaged-goods decision is no longer open; refresh the parcel state.",
  },
  "fulfillment.damage.resolution_not_replacement": {
    fa: "این تصمیم از نوع جایگزینی نیست.",
    en: "This decision is not a replacement.",
  },
  "fulfillment.damage.resolution_not_found": {
    fa: "تصمیم کالای آسیب‌دیده پیدا نشد؛ صفحه را تازه‌سازی کنید.",
    en: "The damaged-goods decision was not found; refresh the page.",
  },
  "fulfillment.damage.replacement_missing": {
    fa: "مرسولهٔ جایگزین متصل به این تصمیم پیدا نشد؛ صفحه را تازه‌سازی کنید.",
    en: "The replacement parcel linked to this decision was not found; refresh the page.",
  },
  "fulfillment.damage.reservation_required": {
    fa: "جایگزینی به رزرو اختصاصی موجودی سالم نیاز دارد.",
    en: "The replacement needs its own healthy-stock reservation.",
  },
  "fulfillment.damage.replacement_source_required": {
    fa: "جایگزینی به مرسولهٔ آسیب‌دیدهٔ مبدأ نیاز دارد.",
    en: "The replacement needs the damaged source parcel.",
  },
  // TB-270-R2: a resend/replacement parcel leaves the warehouse only with its OWN confirmed dispatch plan.
  "fulfillment.dispatch.plan_required": {
    fa: "ابتدا زمان‌بندی این مرسوله را تأیید کنید؛ تا آن زمان ارسال مجاز نیست و موجودی مصرف نمی‌شود.",
    en: "Confirm this parcel's dispatch plan first; until then dispatch is not authorized and no stock is consumed.",
  },
};
