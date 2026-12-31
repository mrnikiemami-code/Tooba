# ممیزی سورس S15

| مورد | مقدار |
|---|---|
| شاخه | architect/s11-f04-f09-parallel |
| نسخهٔ بررسی‌شده | `4d6db200d0af42a179562f7a1da0113f4d64c630` |
| مبنای طرح S15 | `6afe720caa43544e9e4d84fdfe253dc8dfc7ad68` |
| تحویل ایجنت ۲ | `7b679aa6c20fff86e10b07a68148209767cc5270`، والد مستقیم نسخهٔ بررسی‌شده |
| نتیجه | ایرادهای سورس باز هستند. پذیرش اجرایی خارج از دامنهٔ این ممیزی است. |

از ۱۳۹ فایل تغییرکرده در بازهٔ S15، مسیرهای قیمت و سبد، ارسال، شروع و بازیابی پرداخت، اتصال Quote و شبیه‌ساز، ثبت سرویس‌ها و گاردهای مربوط را به‌صورت متمرکز بررسی کردم. این گزارش براساس سورس و diff همان نسخه است. بعد از محدود شدن درخواست به ممیزی کد، اجرای بیلد و Graphify متوقف شد و وضعیت اجرایی هشت گیت یا تست‌های ماتریس از این گزارش استنباط نمی‌شود.

## یافته‌ها

| شناسه | اولویت | شاهد و اثر | اصلاح و معیار بررسی |
|---|---|---|---|
| S15-R01 | P1 | `src/backend/Directory.Build.props:7–9` مستندات XML را فعال می‌کند و CS1591 را خطا می‌گیرد. `Promotion.Contracts/Checkout/V2/IPromotionQuoteV2.cs:16–36,107–125` اعضای عمومی فاقد مستندات دارد و پروژهٔ Promotion.Contracts این خطا را مستثنا نکرده است. `Order.Infrastructure/Checkout/Persistence/CheckoutDirectory.PromotionCheckoutContext.cs:12` نمونهٔ دیگری از متد عمومی بدون مستندات در پروژهٔ بدون استثناست. | مستندات XML اعضای عمومی جدید در ماژول‌های مشمول تکمیل شود. علت قابل مشاهده، پوشش ندادن همهٔ اعضای عمومی جدید در تحویل سورس است. معیار رفع، بیلد پروژه‌های مالک با تنظیمات فعلی مخزن است. |
| S15-R02 | P2 | `Order.Infrastructure/Checkout/Persistence/CheckoutDirectory.PromotionQuoteV2.cs:73–97` برای هر ردیف جداگانه Offer و Price را می‌خواند. `Offer.Infrastructure/Adapters/OfferStore.cs:92–101` نشان می‌دهد خواندن تک‌موردی Offer یک کوئری EF برای هر فراخوانی است و در همان مالک مسیر دسته‌ای وجود دارد. این فراخوانی‌های سریالی در مسیر جدید V2 با شرط جلوگیری از N+1 جدید در بند ۵ طرح ناسازگارند. | از قرارداد دسته‌ای Offer با شناسه‌های یکتا استفاده شود. قیمت‌گذاری نیز باید شرایط مالک از جمله تعداد، ارز و قیمت کمپین را در خواندن دسته‌ای حفظ کند. معیار رفع، شمارش فراخوانی‌های مالک با سبد چندردیفی و حفظ رفتار قیمت نامعتبر است. |
| S15-R03 | P2 | `src/frontend/app/payment/storefront-payment-handoff.tsx:64–75` پیام‌های جدید بارگذاری، خطا و تلاش مجدد را در خود route با شرط `locale === "en"` تعریف کرده است. مسیر جدید ارسال هم `src/frontend/app/storefront/storefront-shipping-api.ts:606–609` زبان ثابت قبلی را به V2 می‌فرستد، در حالی که `ProjectStorefrontShippingQuery.cs:59` آن را به مالک ارسال می‌رساند. | پیام‌های جدید از کاتالوگ مشترک Storefront خوانده شوند و زبان درخواست ارسال به فرهنگ جاری مسیر متصل شود. معیار رفع، دریافت پیام و برچسب متناسب با زبان انتخابی در مسیرهای پرداخت و ارسال است. |
| S15-R04 | P2، کسری شواهد تست | `src/frontend/app/storefront/storefront-cart.mount.test.ts:165–166,214–223` پاسخ تست را روی Legacy ثابت می‌کند و `LocaleProvider` را بدون App Router می‌سازد. همان provider در `src/frontend/lib/i18n/locale-context.tsx:40–42` مستقیماً `useRouter` را فراخوانی می‌کند. این harness شاهد رفتار سبد V2، کوپن محافظت‌شده، انتخاب هدیه یا پذیرش مبلغ نیست. | harness با context واقعی یا mock صحیح Router اصلاح شود و تست نصب‌شدهٔ V2 جداگانه روی ورودی‌های S15 اجرا شود. نگاشت اصلی به `S15-STOREFRONT-FLOW`، `S15-CART-REQUOTE` و `S15-COUPON-APPLY` است. |

در مبنا نیز `Order.Contracts/Tooba.Order.Contracts.csproj:11` مرجع BuildingBlocks را از مسیر `src/backend/Modules/BuildingBlocks` می‌خواهد، در حالی که فایل پروژه در `src/backend/BuildingBlocks` است. این معیوب بودن مسیر مرجع از مقایسهٔ سورس قابل تشخیص است و در diff S15 تغییری ندارد.

## گیت‌های معماری در محدودهٔ سورس

| گیت | وضعیت و شاهد |
|---|---|
| AQ-01 | ایراد باز، R03. شبیه‌ساز از `useRegistryLocale` استفاده می‌کند و UI پرداخت جدید در بخش اصلی از پیام‌های مشترک استفاده می‌کند. |
| AQ-02 | ایراد باز، R01 و R02. مسیر Quote از Order و قرارداد Promotion عبور می‌کند. اعتبارسنجی و قیمت از مالک‌ها گرفته می‌شود. |
| AQ-03 | بررسی جزئی سورس. تفکیک typed transport و hook از نمایش در محاسبهٔ Quote دیده شد. مسیریابی پرداخت برحسب حالت تعیین‌شده از سرور انجام می‌شود. |
| AQ-04 | بررسی جزئی سورس. `StorefrontOrderEndpoints` و `CampaignContractEndpoints` درخواست MediatR می‌فرستند. `QuotePromotionCartQuery` و مسیر شبیه‌ساز از خواننده‌ها استفاده می‌کنند. پذیرش و بازیابی به مسیر فرمان پرداخت وصل است. |
| AQ-05 | بررسی جزئی سورس، R04. پرداخت V2 از MessageBox و picker مشترک استفاده می‌کند. Cart و Payment از نمایش مشترک گزینهٔ هدیه استفاده می‌کنند. |
| AQ-06 | بررسی جزئی سورس. مسیرهای اصلی در لایه‌های ماژول مالک قرار دارند. افزودن مرجع Order.Application در diff به StoreContext.Contracts محدود است. |
| AQ-07 | ایراد باز، R02 و R04. فایل بزرگ `storefront-shipping.tsx` در diff S15 تغییری ندارد. پذیرش گاردها و پوشش V2 در محیط اجرایی باز است. |
| AQ-08 | بررسی جزئی سورس. در diff S15 فایل تولیدی Host، گارد مشترک یا OpenSpec تغییر نکرده است. ثبت‌های Quote و handoff در DI ماژول‌های Promotion و Order قرار دارند. |

`ACCEPTANCE-MATRIX-DRAFT.json` همچنان پیش‌نویس است. موارد آن به‌عنوان نتیجهٔ تست ثبت نشدند. شواهد HTTP دو Edition، RTL/LTR و اجرای مالی در این ممیزی ارزیابی نشدند. مسیر واقعی اجرای مالی به تأیید مستقل مالک و continuation مقرر در S16 وابسته است.


## بازبینی مجدد معمار — 2026-12-31

- HEAD سورس ممیزی‌شده: `74e35b8bb94868c037f0a036f7a6d624a4b65943`؛ نسبت به مبنای S15، ۵۸ کامیت و ۱۴۷ فایل تغییرکرده. HEAD شاخه Claude: `9d58fe880f3bc555514961b61f7b99db95386d81`؛ دو شاخه واگرا هستند. هیچ merge یا تغییر شاخه Claude انجام نشد.
- این بازبینی مستقل، اصلاحات چهار یافتهٔ پیشین را در diff آخر و مسیرهای مرتبط بررسی کرد؛ ممیزی سورس است، نه اجرای بیلد یا گواهی کل ۱۴۷ فایل.

| یافته | وضعیت پس از اصلاحات |
|---|---|
| R01 | مستندات XML موارد مشخص‌شده افزوده شده؛ صحت بیلد همچنان NOT_RUN. |
| R02 | حلقهٔ خواندن تک‌موردی Offer/Price به خواندن دسته‌ای مالک تبدیل شده؛ مسیر جداگانهٔ تشخیص overlap و آزمون آن افزوده شده؛ اجرا و شمارش واقعی فراخوانی‌ها NOT_RUN. |
| R03 | پیام‌های پرداخت به کاتالوگ مشترک منتقل شده و locale جاری به shipping projection متصل شده؛ **ایراد قطعی جدید R05 مانع typecheck است.** |
| R04 | Router context و سناریوی mount V2 برای coupon/gift/requote اضافه شده‌اند؛ اجرای mount NOT_RUN. تست جدید در خط 340 پیش از انتظار برای ظاهر شدن پنل async از `q()` استفاده می‌کند؛ ترتیب انتظار باید ایمن و تست اجرا شود. |
| R05 (P1؛ جدید) | `src/frontend/app/storefront/storefront-shipping-api.ts:1,8`: نام `Locale` دو بار از همان ماژول import شده است؛ duplicate identifier در TypeScript. import تکراری حذف شود و typecheck معتبر انجام گیرد. |

مرجع معیوب BuildingBlocks در `src/backend/Modules/Order/Tooba.Order.Contracts/Tooba.Order.Contracts.csproj:11` همچنان وجود دارد (قدیمی، خارج از diff S15): مسیر واقعی در `src/backend/BuildingBlocks/` است، نه `src/backend/Modules/BuildingBlocks/`. این نقص مبنا باید در محیط اجرای مالک کنترل شود و نباید نتیجهٔ build به‌صورت فرضی PASS ثبت شود.

**تصمیم معمار: SOURCE_SCOPE_INCOMPLETE — پایان کدنویسی S15 تأیید نمی‌شود.** اصلاح قطعی R05 و رفع ریسک harness لازم است؛ هیچ وضعیت اجرا/rollout یا پذیرش S16 تغییر نمی‌کند. Build، هشت گیت AQ، ماتریس runtime، Graphify و شواهد دو Edition در این بازبینی اجرا نشدند؛ در GitHub برای SHA سورس هیچ status check یا push workflow run مشاهده نشد. وابستگی امضای مستقل مالک و S16 continuation نیز به قوت خود باقی است. این کامیت فقط گزارش ممیزی را به‌روز می‌کند و کد تولید را تغییر نمی‌دهد.

## اجرای اصلاحات و تصمیم نهایی این ممیزی — 2026-12-31

شاخه معمار: `architect/s11-f04-f09-parallel`، سورس اصلاح‌شده `bcf442584754b5c84d874c6be103f979212548ab`. شاخه Claude در `9d58fe880f3bc555514961b61f7b99db95386d81` بدون تغییر. اجرا در محیط مستقل ممیزی از GitHub، بدون دسترسی به ماشین مالک. کامیت‌های اصلاحی `a7e22e90`، `3260cbea`، `051764d1`، `2635b331`، `0daa5dfc` و `bcf44258` با حفظ تغییرات همزمان شاخه ثبت شدند.

- R01: مستندات اعضای عمومی و خطاهای کامپایل وابستگی‌های آشکار اصلاح شد؛ مرجع BuildingBlocks در Order.Contracts، نوع صریح FormattableString برای SQL پارامتری، namespaceهای لازم، نام متغیر متداخل و harness تست اصلاح شدند. تنظیمات compiler، گارد و دسترسی داخلی تغییر نکرد. Order و Promotion.Domain کامپایل شدند؛ Promotion.Infrastructure همچنان FAIL.
- R02: خواندن دسته‌ای Offer/Price و آزمون‌های OrderPromotionQuoteReader/PayableV2 در مجموعه متمرکز موفق؛ مالکیت قیمت/ارز حفظ گردید.
- R03/R04/R05: import تکراری حذف و انتظار mount پنل async اصلاح شد؛ typecheck، تست mount و build موفق.
- فرانت‌اند: typecheck PASS؛ 70/70 تست متمرکز، 11/11 mount/money، 16/16 i18n، production build PASS (133 صفحه؛ BUILD_ID `LBaw-dL0gS2jweaCdCaG7`).
- Backend: Pricing 8/8؛ Order 23/23 و 40/40 در دو اجرای متمرکز شامل Reserve، QuoteReader، PayableV2، IntentScopeAuthority و گاردهای منتخب Storefront/Boundary/StartPaymentComposer؛ بدون تست DB/HTTP متصل. Domain پروموشن صفر خطای کامپایل.
- معماری FE: 8/11 PASS؛ FE-FOLDER-001، FE-FOLDER-002 و FE-SIZE FAIL. مسیرهای خطادار و baseline با مبنای S15 (`6afe720c`) مقایسه شدند: بدهی پیشین است؛ تغییر 2+ / 2- shipping طول را افزایش نداده و سایر مسیرهای شکست و guard/baseline بدون تغییرند. هیچ baseline یا گارد ضعیف نشده است. این نتایج معادل PASS هر هشت AQ نیستند.
- Graphify offline code extraction/update PASS؛ به‌روزرسانی نهایی شامل فایل‌های اصلاح‌شده: 74,615 nodes / 304,849 edges / 1,041 communities. خروجی محلی ابزار، بدون درج artifact حجیم در repo.

### مانع قطعی باقی‌مانده: وابستگی S14
آخرین اجرای build پروموشن پیش از اصلاح namespace کوپن، 74 خطای CS0122 در Promotion.Infrastructure و 2 خطای CS0246 داشت. namespace رفع شد، اما CS0122 مربوط به استفاده مستقیم Infrastructure از انواع internal دامنه مانند CampaignAcceptedOwnerEvidence، CampaignAcceptedProof، CampaignAcceptedPlanReceipt و CampaignClaimDomainState است. Domain.csproj دسترسی internals را فقط به تست‌های خود داده است؛ گسترش عمومی دسترسی یا friend assembly به Infrastructure برای حذف خطا انجام نشد. اصلاح معماری لازم: مرز محدود و معتبر مالک Domain برای عملیات اثبات، رسید، claim و capacity بدون افشای اختیار ساخت proof؛ سپس بیلد و تست Promotion و گاردهای مربوط. این اصلاح، بازطراحی وابستگی S14 است و در این ممیزی انجام نشده است.

**تصمیم معمار: SOURCE_SCOPE_INCOMPLETE / ARCHITECTURE_REPAIR_REQUIRED.** اصلاحات مکانیکی و frontend/Order انجام شده و push شده‌اند، اما پایان کدنویسی کل S15 و پذیرش هشت AQ تأیید نمی‌شود. ماتریس runtime، DI یکپارچه، DB/HTTP دو Edition و پذیرش مستقل مالک NOT_RUN؛ هیچ rollout، تغییر مجوز، ادغام شاخه Claude یا تأیید S16 صورت نگرفته است.

## رفع مانع معماری S14 — 2026-12-31

- کد اصلاحی شاخه معمار: `c11fc71d37dcad9005ac9862aeb5ff4e5a2c3a7a`. مبنای گزارش قبل `19dcd61b`؛ کامیت‌های همزمان S16 `af148e22` و `84dbddaf` حفظ شدند. Claude بدون تغییر.
- مرز مالک Promotion: داده‌های ورودی و نماهای نتیجه‌ای که واقعاً بین Domain و Infrastructure همین ماژول مصرف می‌شوند دارای سطح دسترسی صریح هستند. سازنده و init رسید پذیرش، مهر اقتصادی، نتیجه claim و محاسبات منتخب در Domain باقی ماند. فقط عملیات مشخص موردنیاز Infrastructure در API دامنه قرار گرفت؛ هیچ friend assembly، project reference، HTTP contract، مجوز، Host یا guard/baseline تغییر نکرد. عملیات کوپن مسیر `ReserveAccepted` را با receipt واقعاً revalidated، winner و publication دقیق کنترل می‌کند؛ overload خام داخلی باقی ماند. نتیجه رد persistence نمی‌تواند Prepared یا ExpiredInsteadOfCommit جعل کند.
- بیلد واقعی Promotion.Infrastructure: از 74 خطای CS0122 به صفر خطا؛ 17 خطای پنهان بعد از رفع دسترسی نیز (namespace، async، عملیات محدود مالک) اصلاح شدند. پروژه تست نیز کامپایل شد. مستندات XML فعال ماند.
- اجرای متمرکز نهایی 116/116 PASS، شامل 4/4 گارد موجود Promotion، 17/17 گروه مرز/کوپن/گارد، انتخاب و acceptance/revalidate، quote و claim در هر دو Edition. چهار شکست اجرای اول ناشی از fixture بود: SingleStore باید platform funding داشته باشد، نه seller؛ cap مزیت دوم باید همان BenefitId را bind کند. اصلاح فقط داده و زمان fixture (سه فایل تست)؛ assertion و policy حذف یا تضعیف نشد. هیچ تأیید ساختگی مالک یا داده DB زنده ایجاد نشد.
- Graphify offline روی کد push‌شده `c11fc71d`: 74,915 nodes / 305,072 edges / 1,022 communities؛ refresh پس از تغییرات نهایی fixture نیز آغاز شد. هیچ artifact حجیم graph در repo ثبت نشد.
- AQ-02/06/07/08 برای همین اصلاح محدود: build، صورت diff، مالکیت مسیرها/namespace، نبود تغییر project references و چهار گارد Promotion PASS. AQ-04 مسیر CQRS و transport/DI موجود بدون تغییر؛ عملیات domain همچنان خالص و دریافت facts/persistence داخل Infrastructure؛ آزمون‌های واقعی مرز و claim/quote موفق. AQ-01/03/05 برای این تغییر backend-only بدون UI یا متن/locale جدید N/A. این حکم فقط scope اصلاح S14 است و جایگزین گیت‌های مستقل تمام S15 نیست.

**تصمیم معمار: S14_DEPENDENCY_REPAIR_COMPLETE — مانع کدنویسی و کامپایل S14 در S15 رفع شد.** بیلد و تست متمرکز پاس شده‌اند؛ پذیرش یکپارچه S15، ماتریس runtime/DB/HTTP دو Edition، DI یکپارچه و سه گارد FE بدهکار مبنا از گزارش قبلی هنوز به‌عنوان PASS اعلام نمی‌شوند. S16 rollout یا پذیرش مالک انجام نشد.

## ادغام S14/S15 در شاخه Claude — 2026-12-31

- مقصد: `opencode/iso-agents-002` از HEAD `9d58fe880f3bc555514961b61f7b99db95386d81`؛ منبع: `architect/s11-f04-f09-parallel` در `5aa35586508faf6760df96ae04526b16f7db601a`.
- والد دوم ادغام: `e6d72d78f93b50ee69dc5163d605b0e0a3d2cb2d`، snapshot کد اصلاح‌شدهٔ معمار بدون شش فایل سه کامیت S16؛ تاریخچهٔ مستقل S16 عمداً ادغام نشد.
- 35 تعارض منبعی رفع شد؛ اصلاحات S13 کلاد شامل تشخیص مرکزی invariant، SQL سازگار با PostgreSQL jsonb و حفاظت تراکنش حفظ شد. گاردهای موجود Host با inventory دقیق S14/S15 تکمیل شدند؛ baseline/threshold گارد تغییر نکرد.
- کاندیدای ادغام: Promotion tests: 152 PASS, 1 SKIP, 0 FAIL؛ Order focused tests: 63/63 PASS؛ frontend typecheck و production build: PASS. گاردهای فرانت‌اند: 10/11 PASS؛ FE-SIZE همان 10 فایل و همان تعداد خطوط موجود در والد Claude، بدون افزایش بدهی. Graphify: 75,737 nodes / 303,982 edges / 1,020 communities.
- ادغام صرفاً تحویل سورس S14/S15 است؛ پذیرش runtime/DB/HTTP، rollout و شروع/پایان S16 اعلام نمی‌شود.
