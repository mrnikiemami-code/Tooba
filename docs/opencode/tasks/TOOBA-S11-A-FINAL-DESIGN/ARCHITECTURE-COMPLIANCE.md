# TOOBA-S11-A-FINAL-DESIGN — جدول تطبیق با تصمیم‌های معماری و AQ

Design only; no source, backend, schema or runtime change. Baseline design `961133e3f`; تصمیم‌های مصوب تا `e5e347d59` (پس از baseline) خوانده و اعمال شده‌اند.

## 1. تطبیق با تصمیم‌های اقتصادی

| تصمیم | الزام | طرح چگونه رعایت می‌کند |
|---|---|---|
| §13 PROMO-LANG-001 | registry، حذف سوئیچ FA/EN، محتوای چندزبانه فقط فیلد نمایشی | هر سه تب از registry culture/direction؛ Funding/Limits/Simulator برچسب‌ها registry-driven؛ نام کمپین/عنوان بسته چندزبانه؛ فیلد اقتصادی تک‌مقداری |
| §14 PROMO-BENEFIT-TARGET-001 | تب مستقل هر قانون؛ سه هدف درصدی/مبلغی؛ هدف در خود مزیت؛ بدون گسترش خودکار | جدول Benefits؛ target مستقل per benefit؛ «منطبق» فقط با شرط کالایی معتبر؛ invalid نمایش |
| §15 PROMO-BENEFIT-PRICE-001 | درصد بدون مبنا؛ مبلغی دقیقاً دو مبنا؛ سقف در Limits | جدول مزایا؛ حذف per-line؛ ارجاع سقف به Limits |
| §16/16.4 SETPRICE | دو حالت؛ Offer صریح برای واحد؛ بستهٔ مشترک؛ گیت تخفیف غیرمتعارف؛ بدون هدف پویا | جدول SetPrice؛ callout گیت؛ read-only بسته؛ invalid draft |
| §17 GIFT-001 | حذف same؛ GiftProduct = Offer صریح؛ no inference | حذف mode در delta؛ برچسب/انتخاب‌گر؛ invalid شدن draft قدیمی |
| §17.1 ITEM-PICKER | برچسب کسب‌وکاری و resolve به OfferId؛ scope و ambiguity | اصول مشترک §3؛ انتخاب‌گر کالا؛ برچسب‌ها |
| §18 CATALOG-COMPOSITE | یک تعریف بسته نسخه‌دار؛ read-only در کمپین؛ سه کاربرد | RELATIONS §1/§2؛ delta GiftBundle/SetPrice/GiftChoice |
| §19 GIFTCHOICE | گزینه‌های صریح، تعداد ثابت، N انتخاب، تمایز variant، disable ناموجود | جدول GiftChoice؛ گرید انتخاب مشتری؛ تمایز variant |
| §20 SHIPPING | سه گزینه؛ هدف ارسال؛ همه/انتخابی؛ scope؛ quote منبع | جدول Shipping؛ حذف target کالا؛ وضعیت Unknown |
| §21 CASHBACK | دو نوع؛ سه هدف؛ مبنای خالص؛ کیف‌پول مشترک؛ معوق | جدول Cashback؛ lifecycle انتظار/آزادسازی؛ payable مستقل |
| §22 LOYALTY | برنامهٔ مشترک پلتفرم؛ دفتر جدا؛ P2 | جدول Loyalty؛ گیت؛ بدون دفتر فروشنده |
| §23 COMPOSITION | تکرار طبق ماتریس؛ checkbox ترکیب؛ ترتیب ثابت؛ بدون UI پیچیده | جدول تکرار؛ Checkbox؛ RELATIONS §3؛ حذف stacking/priority |
| FUNDING-DESIGN-PLAN | پیش‌فرض+override؛ چهار حالت؛ ۱۰۰٪ دقیق؛ هزینهٔ واقعی؛ Agreement؛ بودجه در Limits | تب Funding §2؛ جداول B؛ گیت‌ها |

## 2. تطبیق با AQ canonical (ARCHITECT-QUALITY-GATE)
این تسک فقط طراحی است؛ بنابراین:

| AQ | اثر | نحوهٔ رعایت |
|---|---|---|
| AQ-01 multilingual | مرکزی | طراحی فقط از registry؛ منابع جدید آینده باید در ماژول مشترک i18n با fa/en/ru + fallback ثبت شوند (نه دیکشنری feature-local) |
| AQ-02 backend layering | بدون تغییر | هیچ endpoint/دستور backend در این تسک پیشنهاد نمی‌شود؛ مالکیت داده در RELATIONS |
| AQ-03 frontend layering | بدون تغییر | delta در تسک پیاده‌سازی داخل `features/…/design-preview` و design-system مشترک؛ route فقط compose |
| AQ-04 CQRS | بدون تغییر | هیچ read/write جدید؛ شبیه‌ساز صرفاً درون‌مرورگری با fixture |
| AQ-05 reuse | رعایت | AppMultiSelect/AppGridSelectionDialog/AppDataGrid/فرم‌ها/Toast، انتخاب‌گر کالا و بسته؛ بدون selector جدید |
| AQ-06 physical ownership | رعایت | همهٔ deltaها در preview موجود؛ بدون فایل در app/admin مستقیم یا cross-feature deep import جدید |
| AQ-07 size discipline | رعایت | طراحی تسک را به فایل‌های کوچک (جدول/سکشن جدا) هدایت می‌کند؛ هیچ guard/baseline تغییر نمی‌کند؛ پیاده‌سازی باید <۸۰۰ خط بماند |
| AQ-08 module separation/Host | رعایت | بدون تغییر Host؛ Catalog/Offer/Pricing/Shipping/Wallet/Order مالک‌اند؛ Promotion فقط contracts |

## 3. تطبیق با scale و امنیت طراحی
- ۱۰۰۰ فروشنده/۵۰۰٬۰۰۰ کالا: انتخاب‌گرهای صفحه‌بندی‌شده ≤۲۰، انتخاب صریح ≤۲۰۰، بدون expansion؛ انتخاب بسته/کالا از مرجع نسخه‌دار.
- بدون API جدید/دادهٔ واقعی؛ fixture مشخص.
- بدون محاسبهٔ مالی نهایی در UI؛ هیچ write/hold/credit.
- دسترسی: همهٔ کنترل‌ها با کامپوننت مشترک و فوکوس‌پذیر؛ RTL/LTR.
- زبان/بازار/ارز مستقل.

## 4. انطباق با طراحی‌های پذیرفته‌شده
- Conditions (۱۹ family) و Customers/Audience بدون بازطراحی؛ فقط خلاصهٔ شرط در تب مزایا.
- Basic: فقط checkbox ترکیب و محتوای چندزبانهٔ موجود؛ بقیه دست‌نخورده.
- تب‌های accepted قبلی (Conditions/Customers/Basic/Rule builder) در scope delta نیستند.
- تب‌های Funding/Limits/Simulator طرح delta دارند و در تسک بعد به پیش‌نمایش اضافه/اصلاح می‌شوند.

## 5. Mapping پذیرش طراحی (IDهای تصمیم‌ها برای گزارش)
S11A-T01..T03 (§14)؛ S11A-P01..P02 (§15)؛ S11A-SP01..SP03 (§16)؛ S11A-SPS01..SPS03 (§16.4)؛ S11A-G01..G02 (§17)؛ S11A-IP01 (§17.1)؛ S11A-CB01..CB03 (§18)؛ S11A-GC01..GC03 (§19)؛ S11A-SH01..SH03 (§20)؛ S11A-CA01..CA03 (§21)؛ S11A-LP01..LP03 (§22)؛ S11A-CS01..CS04 (§23)؛ F01..F11 (FUNDING-DESIGN-PLAN §6). این تسک فقط طرح را ثبت می‌کند؛ اجرای آن‌ها در تسک پیاده‌سازی پیش‌نمایش/آزمون‌های بعدی با شواهد واقعی است. موارد وابسته به سیاست باز NOT_RUN/pending هستند.
