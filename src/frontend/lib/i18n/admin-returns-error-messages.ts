export const RETURN_OPERATION_ERROR_MESSAGES: Record<string, { fa: string; en: string }> = {
  "return.receipt.state_invalid": {
    fa: "وثوق فیزیکی این مرجوعی بسته شده است؛ ثبت رسید تازه مجاز نیست.",
    en: "Receiving for this return is closed; a new receipt is not allowed.",
  },
  "return.receipt.line_invalid": {
    fa: "مقدار یا وضعیت یکی از اقلام رسید معتبر نیست.",
    en: "A receipt line quantity or inspection value is not valid.",
  },
  "return.receipt.unit_quantity_invalid": {
    fa: "مقدار ثبت‌شده با واحد همین قلم هم‌خوان نیست؛ برای واحدهای شمارشی فقط عدد صحیح و برای واحدهای وزنی حداکثر همان رقم اعشارِ واحد مجاز است.",
    en: "The quantity does not match this line's unit: whole pieces accept only whole numbers, and weighed units accept only their own decimal places.",
  },
  "return.receipt.actor_required": {
    fa: "ثبت‌کننده رسید مشخص نشده است. دوباره وارد شوید.",
    en: "The receiving operator is not identified. Sign in again.",
  },
  "return.recovery.receiving_required": {
    fa: "تا تکمیل دریافت و بازرسی کالا، این مرحله قابل انجام نیست.",
    en: "This step needs the customer's goods received and inspected first.",
  },
  "return.recovery.evidence_conflict": {
    fa: "اطلاعات ثبت‌شده با درخواست هم‌خوان نیست؛ نیاز به بررسی دارد.",
    en: "The stored evidence contradicts the request and needs review.",
  },
  "return.recovery.stock_binding_required": {
    fa: "برای برگشت این کالا به موجودی، اتصال انبار ثبت نشده است.",
    en: "This line has no owning stock binding, so it cannot be restocked.",
  },
  "return.recovery.physical_resolution_required": {
    fa: "کالای دریافت‌شده در این پرونده باید تعیین تکلیف شود.",
    en: "The goods received on this case still owe a physical resolution.",
  },
  "return.recovery.attempt_unbound": {
    fa: "تلاش بازگشت وجه معتبر و یکتا برای این پرونده پیدا نشد.",
    en: "No single coherent refund attempt is bound to this case.",
  },
  "return.recovery.attempt_mismatch": {
    fa: "تلاش بازگشت وجه انتخاب‌شده با پرونده هم‌خوان نیست.",
    en: "The reviewed refund attempt does not match this case.",
  },
  "return.recovery.reason_required": {
    fa: "برای رد مرجوعی، دلیل آن را بنویسید.",
    en: "A rejection requires a reason.",
  },
  "return.recovery.reason_conflict": {
    fa: "دلیل ثبت‌شده با این تصمیم هم‌خوان نیست.",
    en: "The recorded reason does not match this decision.",
  },
  // TB-276: every code the connected reviewed workflow can answer with is localized, so a refusal reaches the
  // operator as a Persian sentence instead of a generic failure or a raw machine token.
  "return.not_owner": {
    fa: "این مرجوعی به سفارش شما تعلق ندارد.",
    en: "This return does not belong to your order.",
  },
  "return.line_missing": {
    fa: "قلم انتخاب‌شده در این مرجوعی پیدا نشد.",
    en: "The selected line is not part of this return.",
  },
  "return.quantity_precision": {
    fa: "تعداد باید بزرگ‌تر از صفر و حداکثر با ۶ رقم اعشار باشد.",
    en: "The quantity must be positive with at most 6 decimal places.",
  },
  "return.duplicate_line": {
    fa: "هر قلم سفارش فقط یک بار در یک مرجوعی ثبت می‌شود.",
    en: "Each order line can appear only once in a return.",
  },
  "return.idempotency_required": {
    fa: "شناسهٔ یکتای این اقدام مشخص نشده است.",
    en: "The unique occurrence key of this action is missing.",
  },
  "return.idempotency_conflict": {
    fa: "این شناسهٔ اقدام قبلاً برای درخواست دیگری استفاده شده است.",
    en: "This occurrence key was already used for a different request.",
  },
  "return.rejection_reason_required": {
    fa: "برای رد مرجوعی، دلیل آن را بنویسید.",
    en: "A rejection requires a reason.",
  },
  "return.decision.reason_conflict": {
    fa: "دلیل ثبت‌شده با تصمیم قبلی این پرونده هم‌خوان نیست.",
    en: "The recorded reason differs from this case's existing decision.",
  },
  "return.reject.invalid_state": {
    fa: "در وضعیت فعلی این پرونده، رد مرجوعی مجاز نیست.",
    en: "Rejecting is not allowed in the current state of this case.",
  },
  "return.receipt.occurrence_required": {
    fa: "شناسهٔ این دریافت مشخص نشده است.",
    en: "The occurrence key of this receipt is missing.",
  },
  "return.receipt.origin_invalid": {
    fa: "ثبت دریافت برای این نوع مرجوعی مجاز نیست.",
    en: "Receiving is not allowed for this kind of return.",
  },
  "return.receipt.over_received": {
    fa: "مقدار ثبت‌شده از مقدار درخواستی این قلم بیشتر است.",
    en: "The recorded quantity exceeds the quantity requested for this line.",
  },
  "return.receipt.conflict": {
    fa: "این دریافت قبلاً با اطلاعات دیگری ثبت شده است.",
    en: "This receipt was already recorded with different details.",
  },
  "return.receiving.incomplete": {
    fa: "دریافت و بازرسی همهٔ اقلام این مرجوعی کامل نشده است.",
    en: "Receiving and inspection of every line on this return is not complete.",
  },
  "return.recovery.kind_invalid": {
    fa: "نوع اقدام پیگیری مشخص یا معتبر نیست.",
    en: "The recovery action kind is missing or not valid.",
  },
  "return.recovery.state_mismatch": {
    fa: "وضعیت این پرونده با اقدام انتخاب‌شده هم‌خوان نیست.",
    en: "The case state does not match the selected action.",
  },
  "return.recovery.transaction_owned": {
    fa: "این اقدام در وضعیت تراکنشی ناایمن اجرا شد و ثبت نشد.",
    en: "The action ran inside an unsafe transaction and was not applied.",
  },
  // TB-279 / TB-279-R2: the operator correction, per-portion resolution, custody, allocation and budget refusals.
  // TB-280: the same refusals said in shop language — no "plan", "version" or implementation nouns.
  "return.resolution.required": {
    fa: "برای این پرونده هنوز بررسی کالاها ثبت نشده است.",
    en: "No reviewed item resolution has been published for this case yet.",
  },
  "return.resolution.incomplete": {
    fa: "بررسی هنوز همهٔ اقلام را پوشش نمی‌دهد.",
    en: "The reviewed resolution does not cover every line yet.",
  },
  "return.resolution.invalid": {
    fa: "بررسی کالاها معتبر نیست؛ مقدار پذیرفته‌شده و رد‌شده را بازبینی کنید.",
    en: "The item resolution is not valid; review the accepted and rejected portions.",
  },
  "return.resolution.received_exceeded": {
    fa: "مقدار پذیرفته‌شده از مقدار دریافت‌شدهٔ همان وضعیت بیشتر است.",
    en: "The accepted quantity exceeds the received quantity of that condition.",
  },
  "return.resolution.state_invalid": {
    fa: "وضعیت این پرونده اجازهٔ ثبت یا تغییر بررسی را نمی‌دهد.",
    en: "The case state does not allow publishing or changing a resolution.",
  },
  "return.resolution.version_stale": {
    fa: "بررسی پس از بازبینی شما تغییر کرده است؛ صفحه را تازه کنید.",
    en: "The resolution changed after you reviewed it; refresh the page.",
  },
  "return.resolution.actor_required": {
    fa: "برای ثبت بررسی، هویت کاربر اپراتور لازم است.",
    en: "An operator identity is required to publish a resolution.",
  },
  "return.resolution.item_invalid": {
    fa: "یکی از اقلام بررسی به این پرونده تعلق ندارد یا نامعتبر است.",
    en: "A resolution line does not belong to this case or is not valid.",
  },
  "return.resolution.portion_required": {
    fa: "برای هر قلم باید مقدار پذیرفته‌شده و رد‌شدهٔ هر وضعیت مشخص شود.",
    en: "Every line must declare its accepted and rejected portions per condition.",
  },
  "return.resolution.portion_invalid": {
    fa: "یکی از بخش‌های اعلام‌شده با مقدار دریافت‌شدهٔ همان وضعیت هم‌خوان نیست.",
    en: "A declared portion does not match the received quantity of that condition.",
  },
  "return.resolution.review_version_required": {
    fa: "اطلاعات بازبینی‌شده همراه درخواست نبود؛ اقدامی انجام نشد.",
    en: "The reviewed resolution version was missing from the request; nothing was applied.",
  },
  "return.correction.not_applicable": {
    fa: "برای این پرونده بازگشایی برای بررسی دوباره مجاز نیست.",
    en: "Reopening for review is not applicable to this case.",
  },
  "return.correction.state_invalid": {
    fa: "وضعیت فعلی پرونده اجازهٔ بازگشایی برای بررسی دوباره را نمی‌دهد.",
    en: "The current case state does not allow reopening for review.",
  },
  "return.correction.financial_effect_recorded": {
    fa: "برای این پرونده اثر مالی ثبت شده است و بازگشایی تصمیم مجاز نیست.",
    en: "A financial effect is recorded on this case, so the decision cannot be reopened.",
  },
  "return.correction.custody_recorded": {
    fa: "برای این پرونده تحویل کالای رد‌شده ثبت شده است و بازگشایی مجاز نیست.",
    en: "A rejected-goods handback is recorded, so reopening is not allowed.",
  },
  "return.correction.physical_effect_recorded": {
    fa: "اثر فیزیکی (تعیین تکلیف کالا) ثبت شده است و بازگشایی مجاز نیست.",
    en: "A physical effect is recorded, so reopening is not allowed.",
  },
  "return.correction.source_effect_recorded": {
    fa: "اثر منبع (مرجوعی از سمت شرکت حمل) ثبت شده است و بازگشایی مجاز نیست.",
    en: "A source-side effect is recorded, so reopening is not allowed.",
  },
  "return.correction.source_unsupported": {
    fa: "بازگشایی برای مرجوعی‌های سمت شرکت حمل پشتیبانی نمی‌شود.",
    en: "Reopening is not supported for courier-origin returns.",
  },
  "return.correction.capacity_conflict": {
    fa: "ظرفیت مرجوعی این اقلام پیش از این توسط پروندهٔ دیگری مصرف شده است.",
    en: "The return capacity of these lines was already consumed by another case.",
  },
  "return.correction.actor_required": {
    fa: "برای بازگشایی تصمیم، هویت کاربر اپراتور لازم است.",
    en: "An operator identity is required to reopen a decision.",
  },
  "return.correction.reason_required": {
    fa: "دلیل بازبینی دوباره باید نوشته شود.",
    en: "A reviewed reason is required.",
  },
  "return.correction.version_stale": {
    fa: "تصمیم این پرونده پس از بازبینی شما تغییر کرده است؛ صفحه را تازه کنید.",
    en: "The decision changed after you reviewed it; refresh the page.",
  },
  "return.correction.occurrence_conflict": {
    fa: "این رخداد قبلاً با دلیل دیگری ثبت شده است.",
    en: "This occurrence was already recorded with a different reason.",
  },
  "return.custody.item_invalid": {
    fa: "قلم انتخاب‌شده برای تحویل به این پرونده تعلق ندارد.",
    en: "The selected item does not belong to this case.",
  },
  "return.custody.quantity_invalid": {
    fa: "مقدار تحویل با دقت واحد قلم یا باقی‌ماندهٔ رد‌شدهٔ همان وضعیت هم‌خوان نیست.",
    en: "The handback quantity does not match the unit precision or the rejected remainder of that condition.",
  },
  "return.custody.proof_required": {
    fa: "شاهد تحویل (شمارهٔ رسید یا صورت‌جلسه) لازم است.",
    en: "A handback proof reference is required.",
  },
  "return.custody.recipient_invalid": {
    fa: "تحویل‌گیرندهٔ ثبت‌شده معتبر نیست.",
    en: "The recorded recipient is not valid.",
  },
  "return.custody.over_handed": {
    fa: "مقدار تحویل از باقی‌ماندهٔ رد‌شدهٔ همان وضعیت بیشتر است.",
    en: "The handback exceeds the rejected remainder of that condition.",
  },
  "return.custody.state_invalid": {
    fa: "وضعیت این پرونده اجازهٔ ثبت تحویل کالای رد‌شده را نمی‌دهد.",
    en: "The case state does not allow recording a rejected-goods handback.",
  },
  "return.custody.occurrence_conflict": {
    fa: "این رخداد تحویل قبلاً با اطلاعات دیگری ثبت شده است.",
    en: "This handback occurrence was already recorded with different details.",
  },
  "return.custody.actor_required": {
    fa: "برای ثبت تحویل، هویت کاربر اپراتور لازم است.",
    en: "An operator identity is required to record a handback.",
  },
  "return.custody.proof_kind_required": {
    fa: "نوع شاهد تحویل مشخص نشده است.",
    en: "The handback proof kind is missing.",
  },
  "return.custody.proof_kind_unavailable": {
    fa: "شاهد «تحویل توسط شرکت حمل» در دسترس نیست؛ فقط تأیید اپراتور پذیرفته می‌شود.",
    en: "The carrier delivered-back proof is not available; only an operator attestation is accepted.",
  },
  "return.allocation.required": {
    fa: "این مرجوعی به سهم تحویل مشخصی متصل نشده است.",
    en: "This return is not bound to a concrete delivery slice.",
  },
  "return.allocation.exceeded": {
    fa: "مقدار این مرجوعی از ظرفیت باقی‌ماندهٔ سهم تحویل بیشتر است.",
    en: "This return exceeds the remaining capacity of the delivery slice.",
  },
  "return.allocation.stale": {
    fa: "سهم تحویل این مرجوعی منقضی یا تغییر کرده است.",
    en: "The delivery slice of this return expired or changed.",
  },
  "return.allocation.legacy_ambiguous": {
    fa: "سهم تحویل این پروندهٔ قدیمی به‌طور قطعی قابل تشخیص نیست؛ برای جلوگیری از تخصیص حدسی اقدامی انجام نشد.",
    en: "The delivery slice of this legacy case cannot be proven; nothing was allocated rather than guessed.",
  },
  "return.refund.budget_exceeded": {
    fa: "مجموع بازگشت وجه‌های این پرداخت از مبلغ پرداخت‌شده بیشتر می‌شود.",
    en: "The refunds on this payment would exceed the amount that was paid.",
  },
  "return.refund.budget_binding_invalid": {
    fa: "اتصال این بازگشت وجه به پرداخت صاحب پرونده معتبر نیست.",
    en: "This refund is not lawfully bound to the case's owning payment.",
  },
  "return.refund.review_version_required": {
    fa: "اطلاعات بازبینی‌شدهٔ تصمیم همراه درخواست نبود؛ اقدامی انجام نشد.",
    en: "The reviewed decision version was missing from the request; nothing was applied.",
  },
  "return.approved_amount.conflict": {
    fa: "مبلغ تأییدشدهٔ ثبت‌شده با بررسی بازبینی‌شده هم‌خوان نیست.",
    en: "The stored approved amount does not match the reviewed resolution.",
  },
};
