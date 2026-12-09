/**
 * نگاشت پایدار کد خطای Admin به پیام انسان‌خوان fa/en.
 * متن خام HTTP / Bad Request / stack هرگز به UI برنمی‌گردد.
 */

import { FULFILLMENT_OPERATION_ERROR_MESSAGES } from "../../lib/i18n/admin-fulfillment-error-messages.ts";
import { RETURN_OPERATION_ERROR_MESSAGES } from "../../lib/i18n/admin-returns-error-messages.ts";
import { CONTENT_MEDIA_ERROR_MESSAGES, CONTENT_EDITOR_ERROR_MESSAGES } from "../../lib/i18n/admin-content-error-messages.ts";
import { LANDING_ERROR_MESSAGES } from "../../lib/i18n/admin-landing-error-messages.ts";

export type AdminErrorLocale = "fa" | "en";

const UNKNOWN_FA = "خطایی رخ داد. لطفاً دوباره تلاش کنید.";
const UNKNOWN_EN = "Something went wrong. Please try again.";

/** پیام‌های شناخته‌شده — کلید = errorCode پایدار Host. */
const ADMIN_ERROR_MESSAGES: Record<string, { fa: string; en: string }> = {
  "catalog.attribute.name.duplicate": {
    fa: "ویژگی‌ای با این نام قبلاً وجود دارد.",
    en: "An attribute with this name already exists.",
  },
  "catalog.attribute.code.duplicate": {
    fa: "این کد ویژگی قبلاً استفاده شده است.",
    en: "This attribute code is already in use.",
  },
  "catalog.attribute.invalid": {
    fa: "اطلاعات واردشده معتبر نیست.",
    en: "The submitted information is not valid.",
  },
  "catalog.attribute.variant_axis.value_kind.invalid": {
    fa: "این نوع ویژگی برای ساخت تنوع مناسب نیست.",
    en: "This attribute type cannot be used for variants.",
  },
  "catalog.attribute.variant_axis.capability_disabled": {
    fa: "امکان استفاده از این ویژگی برای تنوع در تعریف اصلی آن فعال نشده است.",
    en: "Variant axis capability is not enabled on this attribute definition.",
  },
  "catalog.attribute.variant_axis.in_use": {
    fa: "این ویژگی در تنوع‌های فعال استفاده می‌شود.",
    en: "This attribute is used in active variants.",
  },
  "catalog.category.attribute.invalid": {
    fa: "اطلاعات واردشده معتبر نیست.",
    en: "The submitted information is not valid.",
  },
  "catalog.schema.invalid": {
    fa: "تنظیم ویژگی برای این دسته معتبر نیست.",
    en: "This attribute setting is not valid for the category.",
  },
  "catalog.schema.duplicate-inherited": {
    fa: "این ویژگی از قبل از دسته والد به ارث رسیده است. در صورت نیاز تنظیمات استفاده آن را برای این دسته تغییر دهید.",
    en: "This attribute is already inherited from a parent category. Customize its usage for this category if needed.",
  },
  "catalog.facet.invalid": {
    fa: "تنظیم فیلتر معتبر نیست. ویژگی باید برای این دسته قابل فیلتر باشد.",
    en: "Filter settings are not valid. The attribute must be filterable for this category.",
  },
  "catalog.facet.missing": {
    fa: "تنظیم فیلتر یافت نشد.",
    en: "Filter settings were not found.",
  },
  "catalog.category.invalid": {
    fa: "اطلاعات واردشده معتبر نیست.",
    en: "The submitted information is not valid.",
  },
  "catalog.category.depth.exceeded": {
    fa: "عمیق‌تر از سطح سوم برای دسته‌بندی مجاز نیست.",
    en: "Categories deeper than level 3 are not allowed.",
  },
  "catalog.category.assignment.duplicate": {
    fa: "این دسته قبلاً به محصول اضافه شده است.",
    en: "This category is already assigned to the product.",
  },
  "catalog.category.assignment.duplicate_primary": {
    fa: "این دسته هم‌اکنون دسته اصلی محصول است.",
    en: "This category is already the product's primary category.",
  },
  "catalog.category.assignment.cannot_remove_primary": {
    fa: "دسته اصلی را نمی‌توان مستقیم حذف کرد؛ ابتدا دسته اصلی دیگری انتخاب کنید.",
    en: "The primary category cannot be removed directly; choose another primary first.",
  },
  "catalog.category.assignment.missing": {
    fa: "پیوند دسته برای این محصول یافت نشد.",
    en: "Category assignment was not found for this product.",
  },
  "catalog.category.assignment.invalid": {
    fa: "اختصاص دسته معتبر نیست.",
    en: "Category assignment is not valid.",
  },
  "catalog.category.assignment.level.invalid": {
    fa: "محصول باید به یک دسته‌بندی سطح سوم اختصاص داده شود.",
    en: "A product must be assigned to a level-3 category.",
  },
  "catalog.category.assignment.stale": {
    fa: "این مورد را کاربر دیگری تغییر داده است. نسخهٔ تازه را بارگذاری کنید.",
    en: "Someone else changed this record. Reload the latest version.",
  },
  "catalog.category.slug.duplicate": {
    fa: "این نامک برای یک دسته‌بندی دیگر استفاده شده است. یک نامک متفاوت انتخاب کنید.",
    en: "This slug is already used by another category. Choose a different slug.",
  },
  "catalog.product.category.level.invalid": {
    fa: "محصول باید به یک دسته‌بندی سطح سوم اختصاص داده شود.",
    en: "A product must be assigned to a level-3 category.",
  },
  "workspace.product.category.level.invalid": {
    fa: "محصول باید به یک دسته‌بندی سطح سوم اختصاص داده شود.",
    en: "A product must be assigned to a level-3 category.",
  },
  "workspace.product.category.invalid": {
    fa: "ردهٔ انتخاب‌شده معتبر نیست.",
    en: "The selected category is not valid.",
  },
  "workspace.product.category.schema-impact": {
    fa: "تغییر دسته بر ویژگی‌ها یا تنوع‌ها اثر می‌گذارد؛ تأیید صریح لازم است.",
    en: "Changing category affects attributes or variants; explicit confirmation is required.",
  },
  "catalog.variant.invalid": {
    fa: "تنظیم تنوع معتبر نیست.",
    en: "Variant settings are not valid.",
  },
  "catalog.variant.preview.invalid": {
    fa: "پیش‌نمایش تنوع‌ها معتبر نیست.",
    en: "Variant preview is not valid.",
  },
  "catalog.variant.apply.invalid": {
    fa: "اعمال تنوع‌ها انجام نشد.",
    en: "Could not apply variant changes.",
  },
  "catalog.variant.readiness.invalid": {
    fa: "وضعیت آمادگی تنوع‌ها معتبر نیست.",
    en: "Variant readiness is not valid.",
  },
  "catalog.variant_axes.invalid": {
    fa: "ویژگی تنوع انتخاب‌شده معتبر نیست.",
    en: "The selected variant attribute is not valid.",
  },
  "catalog.variant.editor.parse": {
    fa: "بارگذاری ویرایشگر تنوع‌ها ناموفق بود.",
    en: "Could not load the variant editor.",
  },
  "catalog.variant.preview.parse": {
    fa: "پیش‌نمایش تنوع‌ها ناموفق بود.",
    en: "Could not preview variants.",
  },
  "catalog.variant.apply.parse": {
    fa: "ذخیره تنوع‌ها ناموفق بود.",
    en: "Could not save variants.",
  },
  "workspace.variant.axes.missing": {
    fa: "ویژگی تنوع انتخاب نشده است.",
    en: "No variant attribute is selected.",
  },
  "workspace.variant.create.rejected": {
    fa: "ساخت تنوع انجام نشد.",
    en: "Variant creation was rejected.",
  },
  "workspace.variant.missing": {
    fa: "تنوع یافت نشد.",
    en: "Variant was not found.",
  },
  "workspace.variant.status.invalid": {
    fa: "وضعیت تنوع معتبر نیست.",
    en: "Variant status is not valid.",
  },
  "workspace.product.category.assign.rejected": {
    fa: "اختصاص دسته انجام نشد.",
    en: "Category assignment was rejected.",
  },
  "workspace.product.category-failed": {
    fa: "اختصاص دسته انجام نشد.",
    en: "Category assignment failed.",
  },
  "workspace.product.brand.invalid": {
    fa: "برند انتخاب‌شده معتبر نیست.",
    en: "The selected brand is not valid.",
  },
  "workspace.product.brand-failed": {
    fa: "انتساب برند انجام نشد.",
    en: "Brand assignment failed.",
  },
  "workspace.catalog.stale": {
    fa: "این مورد را کاربر دیگری تغییر داده است. نسخهٔ تازه را بارگذاری کنید.",
    en: "Someone else changed this record. Reload the latest version.",
  },
  "workspace.permission.denied": {
    fa: "دسترسی مجاز نیست.",
    en: "You are not allowed to perform this action.",
  },
  "workspace.product.missing": {
    fa: "محصول یافت نشد.",
    en: "Product was not found.",
  },
  "workspace.host.unreachable": {
    fa: "اتصال به سرویس برقرار نیست. لطفاً دوباره تلاش کنید.",
    en: "Could not reach the service. Please try again.",
  },
  "workspace.product.create-failed": {
    fa: "ایجاد محصول ناموفق بود.",
    en: "Product creation failed.",
  },
  "workspace.product.core-failed": {
    fa: "ذخیرهٔ اطلاعات محصول ناموفق بود.",
    en: "Saving product details failed.",
  },
  "workspace.physical_specification.rejected": {
    fa: "مشخصات فیزیکی نامعتبر است. وزن باید عدد صحیح گرم باشد؛ ابعاد (سانتی‌متر) در صورت ورود باید مثبت باشند.",
    en: "Physical specification is invalid. Weight must be a whole number of grams; dimensions (cm) must be positive when provided.",
  },
  "workspace.quantity.rejected": {
    fa: "سیاست مقدار نامعتبر است.",
    en: "Quantity policy is invalid.",
  },
  "admin.authorization.denied": {
    fa: "دسترسی مجاز نیست.",
    en: "You are not allowed to perform this action.",
  },
  // TB-276: the two auth/contract refusals the connected reviewed workflow can actually receive.
  "admin.actor.missing": {
    fa: "هویت اپراتور مشخص نشده است. دوباره وارد شوید.",
    en: "The operator identity is missing. Sign in again.",
  },
  "validation.failed": {
    fa: "اطلاعات این درخواست کامل یا معتبر نیست.",
    en: "This request's data is incomplete or not valid.",
  },
  "order.operation.denied": {
    fa: "مجوز انجام این عملیات وجود ندارد.",
    en: "You are not allowed to perform this order operation.",
  },
  "order.operation.invalid": {
    fa: "این عملیات در وضعیت فعلی سفارش مجاز نیست.",
    en: "This operation is not valid for the current order state.",
  },
  "admin.order.missing": {
    fa: "سفارشی با این شناسه پیدا نشد. ممکن است حذف شده باشد یا نشانی آن درست نباشد.",
    en: "No order was found with this identifier; it may have been removed or the address is wrong.",
  },
  "order.operation.failed": {
    fa: "انجام عملیات سفارش ناموفق بود.",
    en: "The order operation could not be completed.",
  },
  "order.shipment.accepted_group_required": {
    fa: "قبل از ایجاد مرسوله باید گروه ارسال پذیرفته‌شده را مشخص کنید.",
    en: "Select an accepted delivery group before creating a parcel.",
  },
  "order.shipment.accepted_group_unavailable": {
    fa: "این سفارش شاهد گروه ارسال پذیرفته‌شده ندارد؛ ایجاد مرسوله در دسترس نیست.",
    en: "This order has no accepted delivery-group evidence; parcel create is unavailable.",
  },
  "order.shipment.accepted_group_foreign": {
    fa: "گروه ارسال انتخاب‌شده متعلق به این سفارش فروشنده نیست.",
    en: "The selected delivery group does not belong to this seller order.",
  },
  "order.shipment.accepted_group_method_mismatch": {
    fa: "روش ارسال نمی‌تواند با تعهد پذیرفته‌شدهٔ تحویل متفاوت باشد.",
    en: "Shipping method cannot differ from the accepted delivery commitment.",
  },
  "fulfillment.shipment.shipping_group_method_mismatch": {
    fa: "روش ارسال با گروه پذیرفته‌شدهٔ این سفارش یکی نیست.",
    en: "Shipping method does not match this order's accepted delivery group.",
  },
  "order.shipment.accepted_group_line_foreign": {
    fa: "یک یا چند قلم خارج از گروه ارسال پذیرفته‌شده است.",
    en: "One or more lines are outside the accepted delivery group.",
  },
  "order.shipment.accepted_group_quantity_excess": {
    fa: "تعداد درخواستی از مقدار بسته‌بندی‌شدهٔ باقی‌ماندهٔ این گروه بیشتر است.",
    en: "Requested quantity exceeds remaining packed quantity for this group.",
  },
  "order.shipment.accepted_group_not_executable": {
    fa: "در وضعیت فعلی سفارش، ایجاد مرسوله برای این گروه ارسال ممکن نیست.",
    en: "This delivery group cannot create a parcel in the current order state.",
  },
  "order.shipment.carrier_api_use_dedicated_path": {
    fa: "این گروه حامل API است؛ ایجاد مرسوله فقط از پنل اجرای حامل همین گروه مجاز است.",
    en: "This group uses carrier API; create the parcel only from the group carrier execution panel.",
  },
  "fulfillment.shipping.post.recipient_required": {
    fa: "ارسال پستی نیازمند نام گیرنده است.",
    en: "Postal shipping requires a recipient name.",
  },
  "fulfillment.shipping.post.address_required": {
    fa: "ارسال پستی نیازمند نشانی گیرنده است.",
    en: "Postal shipping requires a destination address.",
  },
  "fulfillment.shipping.courier.address_required": {
    fa: "پیک آنلاین نیازمند نشانی مبدأ و مقصد معتبر است؛ مبدأ را در تنظیمات مبدأ/فرستنده تکمیل کنید.",
    en: "Online courier requires both origin and destination addresses; complete the seller origin/sender setup.",
  },
  "fulfillment.shipping.pickup.location_required": {
    fa: "تحویل حضوری نیازمند محل دریافت مشخص است؛ محل تحویل را در تنظیمات روش تکمیل کنید.",
    en: "In-person pickup requires a configured collection location.",
  },
  "fulfillment.shipping_method.unsupported": {
    fa: "این روش ارسال برای ایجاد مرسوله پشتیبانی نمی‌شود.",
    en: "This shipping method is not supported for parcel create.",
  },
  "order.shipment.provider_metadata_forbidden": {
    fa: "فراسنج‌های ارائه‌دهنده برای ایجاد مرسولهٔ دستی پذیرفته نمی‌شود.",
    en: "Provider metadata is not accepted for manual parcel create.",
  },
  "payment.restore.not_manual": {
    fa: "فقط پرداخت کارت‌به‌کارت/دستی قابل بازگردانی است.",
    en: "Only manual or card-to-card payments can be restored.",
  },
  "payment.restore.already_succeeded": {
    fa: "پرداخت موفق جایگزین شده و قابل بازگردانی نیست.",
    en: "A successful payment already exists and cannot be restored.",
  },
  "payment.restore.invalid_state": {
    fa: "بازگرداندن واریز در این وضعیت مجاز نیست.",
    en: "Deposit restore is not allowed in the current payment state.",
  },
  "payment.unconfirm.not_manual": {
    fa: "فقط پرداخت کارت‌به‌کارت/دستی قابل برگشت از واریز است.",
    en: "Only manual or card-to-card payments can undo a deposit.",
  },
  "payment.unconfirm.invalid_state": {
    fa: "برگشت از واریز در این وضعیت مجاز نیست.",
    en: "Undo deposit is not allowed in the current payment state.",
  },
  "payment.unconfirm.irreversible": {
    fa: "برگشت از واریز پس از ارسال، تحویل یا بازگشت وجه تکمیل‌شده مجاز نیست.",
    en: "Undo deposit is not allowed after dispatch, delivery, or a completed refund.",
  },
  "payment.unconfirm.payout_completed": {
    fa: "برگشت از واریز پس از واریز سهم فروشنده مجاز نیست.",
    en: "Undo deposit is not allowed after the seller share has been paid out.",
  },
  "fulfillment.unconfirm.already_started": {
    fa: "پس از شروع پردازش نمی‌توان واریز را برگرداند.",
    en: "Deposit cannot be undone after fulfillment has started.",
  },
  "order.payment.unconfirm.invalid_state": {
    fa: "وضعیت سفارش برای برگشت از واریز مناسب نیست.",
    en: "The order state does not allow undoing the deposit.",
  },
  "settlement.unconfirm.payout_completed": {
    fa: "برگشت از واریز پس از واریز سهم فروشنده مجاز نیست.",
    en: "Undo deposit is not allowed after the seller share has been paid out.",
  },
  "order.restore.not_cancelled": {
    fa: "فقط سفارش لغوشده را می‌توان بازگرداند.",
    en: "Only a cancelled order can be restored.",
  },
  "order.restore.missing_snapshot": {
    fa: "وضعیت قبل از لغو برای بازگردانی موجود نیست.",
    en: "The pre-cancel status snapshot is missing.",
  },
  "order.restore.refund_completed": {
    fa: "بازگردانی پس از بازگشت وجه تکمیل‌شده مجاز نیست.",
    en: "Restore is not allowed after a completed refund.",
  },
  "order.restore.delivered": {
    fa: "بازگردانی پس از تحویل مجاز نیست؛ از مرجوعی استفاده کنید.",
    en: "Restore is not allowed after delivery. Use a return instead.",
  },
  "order.restore.dispatched": {
    fa: "بازگردانی پس از ارسال مرسوله مجاز نیست.",
    en: "Restore is not allowed after a shipment has been dispatched.",
  },
  "fulfillment.pack.after_delivered": {
    fa: "پس از تحویل کامل نمی‌توان بسته‌بندی کرد.",
    en: "Packing is not allowed after full delivery.",
  },
  "fulfillment.process.after_delivered": {
    fa: "پس از تحویل کامل نمی‌توان پردازش را ادامه داد.",
    en: "Processing cannot continue after full delivery.",
  },
  "fulfillment.pack.requires_processing": {
    fa: "ابتدا پردازش را شروع کنید.",
    en: "Start processing before packing.",
  },
  "fulfillment.pack.not_processing": {
    fa: "این قلم هنوز در مرحله پردازش نیست.",
    en: "This line is not in the processing stage yet.",
  },
  "fulfillment.ship.not_packed": {
    fa: "این قلم هنوز بسته‌بندی نشده است.",
    en: "This line has not been packed yet.",
  },
  "fulfillment.selection.qty_exceeded": {
    fa: "تعداد انتخاب‌شده بیشتر از تعداد قابل عملیات است.",
    en: "The selected quantity is larger than the operable quantity.",
  },
  "fulfillment.bulk.incompatible": {
    fa: "ردیف‌های انتخاب‌شده برای این عملیات سازگار نیستند.",
    en: "The selected rows are not compatible for this action.",
  },
  "fulfillment.bulk.cross_seller": {
    fa: "عملیات گروهی روی فروشندگان متفاوت مجاز نیست.",
    en: "Bulk actions cannot mix sellers.",
  },
  "order.cancelled.blocks_action": {
    fa: "سفارش لغوشده است؛ این عملیات مجاز نیست.",
    en: "This order is cancelled; the action is not allowed.",
  },
  "order.cancel.forbidden": {
    fa: "پس از ارسال کالا، لغو کامل سفارش امکان‌پذیر نیست.",
    en: "The whole order cannot be cancelled after goods have been dispatched.",
  },
  "order.restore.seller_payout_completed": {
    fa: "این سفارش به‌دلیل انجام تسویه/واریز سهم فروشنده قابل بازگردانی نیست.",
    en: "This order cannot be restored because the seller share has already been paid out.",
  },
  "order.restore.inventory_failed": {
    fa: "بازگردانی ممکن نیست؛ موجودی برای رزرو دوباره کافی نیست. سفارش لغوشده باقی ماند.",
    en: "Restore failed; inventory could not be reserved again. The order stayed cancelled.",
  },
  "order.restore.invalid_state": {
    fa: "بازگردانی سفارش در این وضعیت مجاز نیست.",
    en: "Order restore is not allowed in the current state.",
  },
  ...FULFILLMENT_OPERATION_ERROR_MESSAGES,
  "order.shipment_plan.not_created": {
    fa: "فقط مرسولهٔ ساخته‌شده و ارسال‌نشده قابل زمان‌بندی است.",
    en: "Only a created, not-yet-dispatched parcel can be planned.",
  },
  "order.shipment_plan.first_dispatch_not_plannable": {
    fa: "زمان‌بندی مستقل فقط برای مرسولهٔ ارسال مجدد یا جایگزین است؛ ارسال اول موعد خود را دارد.",
    en: "An own plan exists only for a resend/replacement parcel; the first dispatch keeps its accepted promise.",
  },
  "order.shipment_plan.package_locked": {
    fa: "این مرسوله داخل بستهٔ تجمیعی است؛ اقدام از همان بسته انجام می‌شود.",
    en: "This parcel is inside a consolidated package; act from that package.",
  },
  "order.shipment_plan.payment_required": {
    fa: "پرداخت این سفارش تأیید نشده است؛ زمان‌بندی ارسال ممکن نیست.",
    en: "This order's payment is not authorized; the parcel cannot be planned.",
  },
  "order.shipment_plan.group_missing": {
    fa: "این مرسوله به گروه ارسال متعهد وصل نیست؛ زمان‌بندی ممکن نیست.",
    en: "This parcel has no accepted shipping group; it cannot be planned.",
  },
  "order.shipment_plan.binding_missing": {
    fa: "شاهد ارسال پذیرفته‌شدهٔ این گروه موجود نیست؛ زمان‌بندی از داده‌های جاری بازسازی نمی‌شود.",
    en: "The accepted evidence of this group is missing; scheduling is not rebuilt from current settings.",
  },
  "order.shipment_plan.service_missing": {
    fa: "خدمت ارسال این گروه در شاهد پذیرفته‌شده ثبت نشده است؛ زمان‌بندی ممکن نیست.",
    en: "The accepted evidence records no shipping service for this group; it cannot be planned.",
  },
  "order.shipment_plan.captured_inputs_unavailable": {
    fa: "ورودی‌های زمان‌بندی این روش از شاهد تاریخی خوانده نشد؛ هیچ تاریخ/ساعتی حدس زده نمی‌شود.",
    en: "This method's captured scheduling inputs are unavailable; no date or slot is guessed.",
  },
  "order.shipment_plan.captured_inputs_incomplete": {
    fa: "بخشی از ورودی‌های زمان‌بندی (هفتهٔ مشتری/حامل/پردازش یا زمان آماده‌سازی) در شاهد ثبت نشده است.",
    en: "Part of the scheduling inputs (customer/carrier/processing week or preparation allowance) was not captured.",
  },
  "order.shipment_plan.source_missing": {
    fa: "مرسولهٔ مبدأ این تلاش پیدا نشد؛ زمان‌بندی ساخته نمی‌شود.",
    en: "The source parcel of this attempt was not found; no plan is created.",
  },
  "order.shipment_plan.source_not_ready": {
    fa: "این مرسوله هنوز رسید دریافت در مبدأ ندارد؛ زمان‌بندی ارسال ممکن نیست.",
    en: "This parcel has no origin receipt yet; it cannot be planned.",
  },
  "order.shipment_plan.source_quantity_mismatch": {
    fa: "مقدار سالم دریافتی مبدأ برای همین مقدار کافی نیست؛ زمان‌بندی ساخته نمی‌شود.",
    en: "The usable received quantity does not cover this parcel; no plan is created.",
  },
  "order.shipment_plan.replacement_hold_missing": {
    fa: "تصمیم جایگزینی/رزرو موجودی سالم این مرسوله هنوز پایدار نیست؛ زمان‌بندی ساخته نمی‌شود.",
    en: "This replacement's decision/healthy-stock hold is not durable yet; no plan is created.",
  },
  "order.shipment_plan.no_feasible_date": {
    fa: "با ورودی‌های زمان‌بندی همین روش، تاریخ قابل ارائه‌ای برای این مرسوله پیدا نشد.",
    en: "With this method's captured inputs no feasible date remains for this parcel.",
  },
  "order.shipment_plan.selection_required": {
    fa: "یک تاریخ و بازهٔ تحویل مشتری را انتخاب کنید.",
    en: "Select one customer date and slot.",
  },
  "order.shipment_plan.selection_expired": {
    fa: "این بازه از زمان بازبینی دیگر معتبر نیست؛ یک بازهٔ تازه انتخاب کنید.",
    en: "This slot is no longer feasible since the review; choose a fresh one.",
  },
  "order.shipment_plan.conflict": {
    fa: "برنامهٔ دیگری برای همین مرسوله ثبت شده است؛ وضعیت را تازه‌سازی کنید.",
    en: "Another plan is already recorded for this parcel; refresh the state.",
  },
  "fulfillment.damage.replacement_occurrence_required": {
    fa: "جایگزینی به شناسهٔ درخواست بازبینی‌شده نیاز دارد.",
    en: "The replacement needs the reviewed request identity.",
  },
  "fulfillment.damage.resolution_occurrence_required": {
    fa: "تعیین تکلیف کالای آسیب‌دیده به شناسهٔ درخواست بازبینی‌شده نیاز دارد.",
    en: "The damaged-goods decision needs the reviewed request identity.",
  },
  "fulfillment.damage.resolution_ids_required": {
    fa: "شناسه‌های تصمیم کالای آسیب‌دیده کامل نیست.",
    en: "The damaged-goods decision identifiers are incomplete.",
  },
  "fulfillment.damage.resolution_qty_positive": {
    fa: "مقدار آسیب‌دیده باید بزرگ‌تر از صفر باشد.",
    en: "The damaged quantity must be greater than zero.",
  },
  "fulfillment.damage.resolution_outcome_invalid": {
    fa: "نوع تصمیم انتخاب‌شده برای کالای آسیب‌دیده معتبر نیست.",
    en: "The selected damaged-goods outcome is not valid.",
  },
  "fulfillment.damage.resolution_actor_required": {
    fa: "ثبت تصمیم کالای آسیب‌دیده به اپراتور بازبین نیاز دارد.",
    en: "Recording a damaged-goods decision needs the reviewing operator.",
  },
  "fulfillment.damage.resolution_note_invalid": {
    fa: "یادداشت اپراتور بیش از حد مجاز طولانی است.",
    en: "The operator note is too long.",
  },
  "fulfillment.damage.concurrency_conflict": {
    fa: "اپراتور دیگری این اقلام آسیب‌دیده را تعیین تکلیف کرد؛ صفحه را تازه کنید و دوباره بررسی کنید.",
    en: "Another operator resolved these damaged units; refresh and review again.",
  },
  "fulfillment.allocation.conflict": {
    fa: "تعداد از باقیماندهٔ قابل تخصیص به مرسوله بیشتر است.",
    en: "The quantity exceeds remaining allocatable packed amount.",
  },
  "inventory.reservation.not_active": {
    fa: "رزرو موجودی این سفارش دیگر فعال نیست. اطلاعات سفارش را تازه‌سازی کنید یا وضعیت رزرو را بررسی کنید.",
    en: "This order's inventory reservation is no longer active. Refresh the order or review reservation status.",
  },
  "inventory.manual_review.unavailable": {
    fa: "موجودی این سفارش در زمان بررسی پرداخت دیگر در دسترس نیست. لطفاً وضعیت سفارش و بازگشت وجه را بررسی کنید.",
    en: "Inventory for this order is no longer available during payment review. Check order status and refund handling.",
  },
  "payment.unpaid.supply_unavailable": {
    fa: "این سفارش در حال حاضر قابل تأمین نیست.",
    en: "This order cannot currently be supplied.",
  },
  "hold.online.invalid": {
    fa: "مقدار مهلت معتبر نیست.",
    en: "The hold duration is not valid.",
  },
  "inventory.supply.unavailable": {
    fa: "این سفارش در حال حاضر قابل تأمین نیست.",
    en: "This order cannot currently be supplied.",
  },
  "inventory.recovery.insufficient": {
    fa: "موجودی این سفارش پس از ثبت پرداخت مشتری در دسترس نیست. سفارش نیازمند تعیین تکلیف موجودی یا بازگشت وجه است.",
    en: "Inventory is unavailable after the customer payment was recorded. Resolve stock or refund the order.",
  },
  "inventory.recovery.required": {
    fa: "رزرو موجودی این سفارش از چرخه قبلی معتبر نیست و نیاز به بازیابی موجودی دارد.",
    en: "This order's inventory reservation from the prior lifecycle is invalid and requires recovery.",
  },
  "inventory.reservation.not_found": {
    fa: "رزرو موجودی این سفارش پیدا نشد. اطلاعات سفارش را تازه‌سازی کنید.",
    en: "This order's inventory reservation was not found. Refresh the order.",
  },
  "inventory.reservation.stock_mismatch": {
    fa: "مصرف رزرو با موجودی هم‌خوان نبود.",
    en: "Reservation consumption did not match stock quantities.",
  },
  "inventory.reservation.release_mismatch": {
    fa: "آزادسازی رزرو با موجودی هم‌خوان نبود؛ وضعیت رزرو این سفارش را بررسی کنید.",
    en: "The reservation release did not match stock quantities; review this order's reservation.",
  },
  "inventory.held_release.intent_conflict": {
    fa: "این درخواست آزادسازی با درخواست ثبت‌شدهٔ قبلی هم‌خوان نیست (رزرو یا مقدار متفاوت است). صفحه را تازه کنید و دوباره بررسی کنید.",
    en: "This release request does not match the recorded one (different reservation or quantity). Refresh and review again.",
  },
  "inventory.return_restock.invalid": {
    fa: "درخواست بازگشت کالا به موجودی معتبر نیست؛ مقدار و وضعیت رزرو را بررسی کنید.",
    en: "The return-restock request is not valid; check the quantity and reservation state.",
  },
  "order.operational_group.consolidate_not_marketplace": {
    fa: "تجمیع فقط وقتی ارسال بر عهدهٔ مارکت‌پلیس است مجاز است.",
    en: "Consolidation is allowed only when Marketplace owns the delivery responsibility.",
  },
  "order.operational_group.consolidate_incompatible": {
    fa: "گروه‌های انتخاب‌شده برای تجمیع سازگار نیستند (مبدأ، روش، روز یا ساعت متفاوت است).",
    en: "Selected groups are not compatible for consolidation (origin, method, day, or hour differ).",
  },
  "order.operational_group.consolidate_requires_multi_seller": {
    fa: "برای بستهٔ تجمیعی حداقل دو فروشنده لازم است.",
    en: "A consolidated package requires at least two sellers.",
  },
  "order.operational_group.consolidate_carrier_unsupported": {
    fa: "تجمیع محمولهٔ حامل API بین گروه‌ها پشتیبانی نمی‌شود؛ هر گروه را جداگانه ارسال کنید.",
    en: "Carrier API consolidation across groups is unsupported; dispatch each group separately.",
  },
  "fulfillment.shipment.locked_by_consolidated_package": {
    fa: "این مرسوله عضو بسته تجمیعی است و عملیات ارسال باید از طریق همان بسته انجام شود.",
    en: "This shipment belongs to a consolidated package; shipping actions must go through that package.",
  },
  "fulfillment.package.requires_multi_seller": {
    fa: "بسته تجمیعی حداقل به دو فروشندهٔ متمایز نیاز دارد.",
    en: "A consolidated package requires at least two distinct sellers.",
  },
  "fulfillment.package.shipment_not_eligible": {
    fa: "این مرسوله برای بسته تجمیعی واجد شرایط نیست.",
    en: "This shipment is not eligible for a consolidated package.",
  },
  "fulfillment.package.shipment_already_member": {
    fa: "این مرسوله هم‌اکنون عضو یک بسته تجمیعی فعال است.",
    en: "This shipment already belongs to an active consolidated package.",
  },
  "fulfillment.package.mixed_checkout": {
    fa: "فقط مرسوله‌های همین سفارش را می‌توان در یک بسته تجمیعی قرار داد.",
    en: "Only shipments from the same order can join one consolidated package.",
  },
  "fulfillment.package.duplicate_shipment": {
    fa: "مرسوله تکراری در بسته تجمیعی مجاز نیست.",
    en: "Duplicate shipments are not allowed in a consolidated package.",
  },
  "fulfillment.package.cancel_after_dispatch": {
    fa: "پس از ارسال بسته تجمیعی، ابطال مجاز نیست.",
    en: "A consolidated package cannot be cancelled after dispatch.",
  },
  "fulfillment.package.dispatch_invalid_state": {
    fa: "ارسال بسته تجمیعی در وضعیت فعلی مجاز نیست.",
    en: "Dispatch is not allowed for this consolidated package state.",
  },
  "fulfillment.package.deliver_before_dispatch": {
    fa: "قبل از ارسال نمی‌توان بسته تجمیعی را تحویل داد.",
    en: "A consolidated package cannot be delivered before dispatch.",
  },
  "fulfillment.package.member_state_changed": {
    fa: "وضعیت مرسوله‌های عضو تغییر کرده است؛ عملیات را تازه کنید.",
    en: "Member shipment state changed; refresh and try again.",
  },
  "fulfillment.package.not_found": {
    fa: "بسته تجمیعی پیدا نشد.",
    en: "The consolidated package was not found.",
  },
  "fulfillment.package.shipping_method_required": {
    fa: "روش ارسال مرسوله‌های عضو برای بسته تجمیعی الزامی است.",
    en: "Member shipments must have a shipping method for the consolidated package.",
  },
  "fulfillment.package.shipping_method_mismatch": {
    fa: "برای ایجاد بسته تجمیعی، روش ارسال مرسوله‌های انتخاب‌شده باید یکسان باشد.",
    en: "Selected shipments must share the same shipping method to create a consolidated package.",
  },
  "fulfillment.package.tracking_required": {
    fa: "برای ارسال بسته تجمیعی باید کد رهگیری مرکزی ثبت شود.",
    en: "A central tracking code is required before dispatching the consolidated package.",
  },
  "fulfillment.package.tracking_locked": {
    fa: "پس از ارسال بسته تجمیعی، تغییر کد رهگیری مجاز نیست.",
    en: "Consolidated package tracking cannot be changed after dispatch.",
  },
  "fulfillment.package.checkout_required": {
    fa: "شناسه سفارش برای بسته تجمیعی الزامی است.",
    en: "A checkout id is required for the consolidated package.",
  },
  "return.expired": {
    fa: "مهلت مرجوعی تمام شده است.",
    en: "The return window has expired.",
  },
  "return.non_returnable": {
    fa: "این کالا طبق سیاست سفارش قابل مرجوعی نیست.",
    en: "This item is not returnable under the order policy.",
  },
  "return.quantity_exceeded": {
    fa: "تعداد مرجوعی از باقیماندهٔ قابل مرجوعی بیشتر است.",
    en: "The return quantity exceeds the remaining returnable quantity.",
  },
  "return.quantity_invalid": {
    fa: "تعداد مرجوعی باید مثبت باشد.",
    en: "Return quantity must be positive.",
  },
  "return.not_delivered": {
    fa: "هنوز تحویلی ثبت نشده است.",
    en: "No delivery has been recorded yet.",
  },
  "return.not_paid": {
    fa: "مرجوعی فقط برای سفارش Paid مجاز است.",
    en: "Returns are allowed only for paid orders.",
  },
  "return.missing": {
    fa: "درخواست مرجوعی پیدا نشد.",
    en: "The return request was not found.",
  },
  "return.fulfillment_missing": {
    fa: "اطلاعات ارسال برای مرجوعی پیدا نشد.",
    en: "Fulfillment data for this return was not found.",
  },
  "return.stale": {
    fa: "وضعیت مرجوعی تغییر کرده است. صفحه را تازه کنید.",
    en: "The return state changed. Refresh the page.",
  },
  "return.already_approved": {
    fa: "این مرجوعی قبلاً تأیید شده است.",
    en: "This return has already been approved.",
  },
  "return.already_rejected": {
    fa: "این مرجوعی قبلاً رد شده است.",
    en: "This return has already been rejected.",
  },
  "return.rejected": {
    fa: "درخواست مرجوعی انجام نشد.",
    en: "The return request could not be completed.",
  },
  "refund.retry.invalid_state": {
    fa: "تلاش مجدد بازگشت وجه فقط برای وضعیت ناموفق مجاز است.",
    en: "Refund retry is allowed only after a failed refund.",
  },
  "refund.already_started": {
    fa: "بازگشت وجه قبلاً آغاز شده است.",
    en: "The refund has already started.",
  },
  "refund.already_completed": {
    fa: "بازگشت وجه قبلاً تکمیل شده است.",
    en: "The refund has already completed.",
  },
  "refund.payment_missing": {
    fa: "پرداخت مرجع برای بازگشت وجه پیدا نشد.",
    en: "The source payment for this refund was not found.",
  },
  "refund.destination.invalid": {
    fa: "مقصد بازگشت وجه نامعتبر است.",
    en: "The refund destination is not valid.",
  },
  ...RETURN_OPERATION_ERROR_MESSAGES,
  "order.note.invalid": {
    fa: "متن یادداشت معتبر نیست.",
    en: "The note text is not valid.",
  },
  "order.invoice.unavailable": {
    fa: "فاکتور در دسترس نیست.",
    en: "Invoice is unavailable.",
  },
  "order.receipt.unavailable": {
    fa: "رسید پرداخت در دسترس نیست.",
    en: "Payment receipt is unavailable.",
  },
  "order.history.failed": {
    fa: "بارگذاری تاریخچه عملیات انجام نشد.",
    en: "Operational history could not be loaded.",
  },
  "host-unreachable": {
    fa: "اتصال به سرویس برقرار نیست. لطفاً دوباره تلاش کنید.",
    en: "Could not reach the service. Please try again.",
  },
  "seller.authorization.denied": {
    fa: "دسترسی مجاز نیست.",
    en: "You are not allowed to perform this action.",
  },
  "seller.identity.missing": {
    fa: "شناسه فروشنده مشخص نیست.",
    en: "Seller identity is missing.",
  },
  "media.type.unsupported": {
    fa: "نوع فایل رسانه پشتیبانی نمی‌شود. فقط تصویر JPEG، PNG، WebP یا GIF مجاز است.",
    en: "This media file type is not supported. Only JPEG, PNG, WebP, or GIF images are allowed.",
  },
  "media.too_large": {
    fa: "حجم فایل از سقف مجاز بیشتر است.",
    en: "The file exceeds the allowed size limit.",
  },
  "media.upload.failed": {
    fa: "بارگذاری رسانه ناموفق بود. لطفاً دوباره تلاش کنید.",
    en: "Media upload failed. Please try again.",
  },
  "media.missing": {
    fa: "رسانه یافت نشد.",
    en: "Media was not found.",
  },
  "media.storage.unavailable": {
    fa: "ذخیره‌سازی رسانه در دسترس نیست. لطفاً بعداً دوباره تلاش کنید.",
    en: "Media storage is unavailable. Please try again later.",
  },
  ...CONTENT_MEDIA_ERROR_MESSAGES,
  "localization.language.inactive": {
    fa: "زبان انتخاب‌شده فعال نیست.",
    en: "The selected language is not active.",
  },
  ...CONTENT_EDITOR_ERROR_MESSAGES,
  ...LANDING_ERROR_MESSAGES,
  "menu.title.required": { fa: "عنوان منو لازم است.", en: "Menu title is required." },
  "menu.key.duplicate": { fa: "کلید منو تکراری است.", en: "Menu key already exists." },
  "menu.missing": { fa: "منو یافت نشد.", en: "The menu was not found." },
  "menu.delete.referenced": { fa: "این منو در حال استفاده است و حذف نمی‌شود.", en: "This menu is in use and cannot be deleted." },
  "menu.item.missing": { fa: "آیتم منو یافت نشد.", en: "The menu item was not found." },
  "menu.item.label.required": { fa: "عنوان آیتم لازم است.", en: "Menu item label is required." },
  "menu.item.cycle": { fa: "چرخه در درخت منو مجاز نیست.", en: "Menu cycles are not allowed." },
  "menu.item.depth": { fa: "حداکثر سه سطح تو در تو مجاز است.", en: "Menus are limited to three levels." },
  "menu.item.parent.invalid": { fa: "والد باید در همین منو باشد.", en: "The parent must belong to the same menu." },
  "menu.item.reorder.invalid": { fa: "ترتیب آیتم‌ها کامل نیست.", en: "The menu order is incomplete." },
  "menu.link.invalid": { fa: "نوع مقصد منو معتبر نیست.", en: "The destination type is not valid." },
  "menu.url.required": { fa: "نشانی بیرونی لازم است.", en: "An external address is required." },
  "menu.url.unsafe": { fa: "فقط نشانی وب امن مجاز است.", en: "Only safe web addresses are allowed." },
  "menu.target.required": { fa: "مقصد را از فهرست انتخاب کنید.", en: "Choose a destination from the list." },
  "menu.target.missing": { fa: "مقصد انتخاب‌شده در این فروشگاه نیست.", en: "The selected destination is not in this store." },
  "menu.header.ineligible": { fa: "فقط منوی فعال قابل انتخاب است.", en: "Only an enabled menu can be selected." },
  "returns.courier_origin.source_required": {
    fa: "برای پروندهٔ مرجوعی مبدأ پیک، مرسوله و رسید دریافت مبدأ لازم است.",
    en: "A courier-origin return requires the source shipment and its receipt.",
  },
  "returns.courier_origin.claim_required": {
    fa: "ادعای دریافت مبدأ پیدا نشد؛ رسید و خطوط ادعا را بررسی کنید.",
    en: "The source claim was not found; check the receipt and claim lines.",
  },
  "returns.courier_origin.occurrence_required": {
    fa: "شناسهٔ رویداد این مرجوعی لازم است.",
    en: "The occurrence key of this return is required.",
  },
  "returns.validation.items_empty": {
    fa: "حداقل یک قلم برای مرجوعی لازم است.",
    en: "At least one item is required.",
  },
  "returns.validation.quantity_invalid": {
    fa: "مقدار مرجوعی معتبر نیست.",
    en: "The returned quantity is not valid.",
  },
  "returns.refund.retry": {
    fa: "بازگشت وجه ناتمام مانده است؛ تلاش مجدد بازگشت وجه را تکرار کنید.",
    en: "The refund is unfinished; retry the refund.",
  },
  "returns.refund.failed": {
    fa: "بازگشت وجه ناموفق بود؛ پرونده برای تلاش مجدد باز می‌ماند.",
    en: "The refund failed; the case stays open for retry.",
  },
  "fulfillment.returns.replacement_claimed_by_case": {
    fa: "این مرسولهٔ جایگزین به یک پروندهٔ مرجوعی باز درخواست‌شده تعلق دارد و تا تعیین تکلیف پرونده ارسال نمی‌شود.",
    en: "This replacement parcel belongs to an open requested return case and cannot be dispatched until the case is resolved.",
  },
  "fulfillment.returns.replacement_already_dispatched": {
    fa: "مرسولهٔ جایگزین قبلاً ارسال شده است.",
    en: "The replacement parcel has already been dispatched.",
  },
  "fulfillment.returns.source_not_received": {
    fa: "مرسولهٔ مبدأ هنوز در مبدأ دریافت نشده است.",
    en: "The source shipment has not been received at origin yet.",
  },
  "fulfillment.returns.claim_quantity_exceeded": {
    fa: "مقدار ادعا از مقدار سالم قابل مرجوع بیشتر است.",
    en: "The claimed quantity exceeds the usable quantity available for return.",
  },
  "fulfillment.returns.claim_condition_invalid": {
    fa: "وضعیت کالای ادعاشده معتبر نیست.",
    en: "The claimed item condition is not valid.",
  },
  "fulfillment.returns.claim_already_approved": {
    fa: "این ادعا قبلاً تأیید شده است.",
    en: "This claim has already been approved.",
  },
  "fulfillment.returns.claim_case_conflict": {
    fa: "این ادعا به پروندهٔ مرجوعی دیگری متصل است.",
    en: "This claim is linked to a different return case.",
  },
  "fulfillment.returns.claim_concurrency_conflict": {
    fa: "هم‌زمانی در ثبت ادعا رخ داد؛ دوباره تلاش کنید.",
    en: "A concurrency conflict occurred while recording the claim; try again.",
  },
  "customer-audience.invalid": {
    fa: "ورودی نامعتبر است؛ مقادیر را بررسی کنید.",
    en: "The input is invalid; review the values.",
  },
  "customer-audience.missing": {
    fa: "مرجع در محدوده مجاز پیدا نشد.",
    en: "The reference was not found in the authorized scope.",
  },
  "customer-audience.conflict": {
    fa: "این مرجع تغییر کرده است؛ وضعیت فعلی بازخوانی می‌شود.",
    en: "The reference changed; the current state will be reloaded.",
  },
  "customer-audience.retired": {
    fa: "مرجع بازنشسته است و تغییر جدید نمی‌پذیرد.",
    en: "The reference is retired and does not accept new changes.",
  },
  "customer-audience.language_invalid": {
    fa: "زبان ارسالی در Registry فعال نیست.",
    en: "The submitted language is not an active registry language.",
  },
  "customer-audience.unavailable": {
    fa: "سرویس مالک داده موقتاً در دسترس نیست؛ نتیجه با همان شناسه بازخوانی شود.",
    en: "The owner service is temporarily unavailable; re-read the result with the same identity.",
  },
};

const TECHNICAL_UI_PATTERNS = [
  /\bbad\s*request\b/i,
  /\binternal\s*server\s*error\b/i,
  /\bnot\s*found\b/i,
  /\bforbidden\b/i,
  /\bunauthorized\b/i,
  /\bHTTP\s*[0-9]{3}\b/i,
  /\bstatus\s*[:=]?\s*[0-9]{3}\b/i,
  /\bException\b/,
  /\bStackTrace\b/i,
  /\bat\s+\w+\.\w+/,
  /^\s*\{[\s\S]*\}\s*$/,
];

/** آیا متن برای نمایش عادی UI خطرناک/فنی است؟ */
export function isTechnicalAdminErrorText(raw: string): boolean {
  const t = raw.trim();
  if (!t) return true;
  if (/^admin\.http\.\d+$/i.test(t)) return true;
  if (/^host-grid-http-\d+$/i.test(t)) return true;
  if (/^host-.*-http-\d+$/i.test(t)) return true;
  return TECHNICAL_UI_PATTERNS.some((re) => re.test(t));
}

/**
 * استخراج کد پایدار از پیام/بدنه — اگر کد شناخته‌شده در متن باشد همان را برمی‌گرداند.
 */
export function extractAdminErrorCode(raw: string | null | undefined): string | null {
  if (!raw) return null;
  const trimmed = raw.trim();
  if (!trimmed) return null;
  if (ADMIN_ERROR_MESSAGES[trimmed]) return trimmed;
  const paren = trimmed.match(/\(([a-z0-9]+(?:\.[a-z0-9_-]+)+)\)\s*$/i);
  if (paren?.[1] && ADMIN_ERROR_MESSAGES[paren[1]]) return paren[1];
  const dotted = trimmed.match(/\b([a-z][a-z0-9_-]*(?:\.[a-z0-9_-]+)+)\b/i);
  if (dotted?.[1] && ADMIN_ERROR_MESSAGES[dotted[1]]) return dotted[1];
  if (trimmed === "host-unreachable" || trimmed.startsWith("workspace.host.")) {
    return "host-unreachable";
  }
  return null;
}

/**
 * نگاشت کد/پیام خام به متن کاربرپسند برای locale فعلی.
 * کد خام، Bad Request، HTTP status و stack هرگز برنمی‌گردند.
 */
export function mapAdminErrorMessage(
  raw: string | null | undefined,
  locale: AdminErrorLocale = "fa",
): string {
  const code = extractAdminErrorCode(raw);
  if (code && ADMIN_ERROR_MESSAGES[code]) {
    return ADMIN_ERROR_MESSAGES[code]![locale];
  }
  const text = (raw ?? "").trim();
  if (text && !isTechnicalAdminErrorText(text) && !/^[a-z0-9]+(?:\.[a-z0-9_-]+)+$/i.test(text)) {
    return text;
  }
  return locale === "en" ? UNKNOWN_EN : UNKNOWN_FA;
}

/** پیام ناشناختهٔ استاندارد. */
export function unknownAdminErrorMessage(locale: AdminErrorLocale = "fa"): string {
  return locale === "en" ? UNKNOWN_EN : UNKNOWN_FA;
}

/** فهرست کدهای شناخته‌شده (برای تست). */
export function listMappedAdminErrorCodes(): string[] {
  return Object.keys(ADMIN_ERROR_MESSAGES);
}

function recordOf(value: unknown): Record<string, unknown> | null {
  return value && typeof value === "object" && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

function textProp(item: Record<string, unknown>, ...keys: string[]): string {
  for (const key of keys) {
    const value = item[key];
    if (typeof value === "string" && value.trim()) return value.trim();
  }
  return "";
}

/**
 * مسیر واحد نرمال‌سازی خطای Admin از payload پاسخ Host / fetch.
 * فقط کد پایدار یا نشانگر HTTP داخلی؛ هرگز title خام مثل Bad Request.
 */
export function parseAdminProblemErrorCode(payload: unknown, status: number): string {
  if (status === 401 || status === 403) return "admin.authorization.denied";
  const item = recordOf(payload);
  if (item) {
    const code = textProp(item, "errorCode", "ErrorCode", "code", "Code");
    const detail = textProp(item, "detail", "Detail", "message", "Message");
    // وقتی Host کد عمومی برمی‌گرداند، detail اغلب کد دامنهٔ واقعی است.
    if (code === "content.update.rejected" || code === "content.create.rejected" || code === "content.article.media.rejected") {
      const fromDetail = extractAdminErrorCode(detail);
      if (fromDetail && fromDetail !== code) return fromDetail;
    }
    if (code) return code;
    const fromDetailOnly = extractAdminErrorCode(detail);
    if (fromDetailOnly) return fromDetailOnly;
    const extensions = recordOf(item.extensions ?? item.Extensions);
    if (extensions) {
      const nested = textProp(extensions, "errorCode", "ErrorCode", "code", "Code");
      if (nested) return nested;
    }
  }
  if (status <= 0) return "host-unreachable";
  return `admin.http.${status}`;
}

/**
 * نرمال‌سازی کامل برای toast/فرم: کد پایدار → پیام انسان‌خوان locale.
 */
export function normalizeAdminClientError(
  payload: unknown,
  status: number,
  locale: AdminErrorLocale = "fa",
): string {
  return mapAdminErrorMessage(parseAdminProblemErrorCode(payload, status), locale);
}
