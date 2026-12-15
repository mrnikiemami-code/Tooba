# طوبی — هدف معماری موتور تخفیف ترکیب‌پذیر
2026-11-30 | OWNER_REQUESTED_TARGET / DESIGN_PENDING_APPROVAL | مرجع توسعه: 26d86d1954444dfc2776872e6ee913283b729743
این سند هدف مالک برای پوشش فروش خرده، عمده، B2B و Marketplace را ثبت می‌کند. ادامه و بسط 22-promotion-discount.md و 50-promotion-discount-foundation.md است؛ تغییر رفتار موجود یا ADR قفل‌شده، مجوز implementation یا ادعای پذیرش نیست. ممیزی واقعی: docs/opencode/DISCOUNT-ENGINE-SOURCE-AUDIT.md. برنامه: docs/opencode/DISCOUNT-ENGINE-PLAN.md.
## 1. اصول غیرقابل مذاکره
یک Promotion engine با قابلیت ترکیب محدود و typed. 35 مدل الگوی آماده‌اند، نه 35 engine. Campaign اقتصادی می‌تواند چند Rule داشته باشد؛ merchandising content و قیمت تألیف‌شده Pricing جدا. Campaign موجود برای نمایش/عضویت را بدون ممیزی تغییر معنا نده. هیچ generic arbitrary code/SQL/script DSL یا محاسبات نهایی در UI. حفظ CQRS/MediatR/Result/DDD، Contracts-only cross-module، schema ownership، Host composition-only، locale DB registry (FA/EN/RTL/LTR و زبان‌های ثبت‌شده)، multi-currency، هر دو Edition.
## 2. مدل مفهومی
- CommercialCampaign: هویت، مالک/دامنه فروشنده، نام ترجمه‌پذیر، purpose، زمان، budget/approval و قواعد عضویت. Rule مستقل نیز بتواند بدون کمپین وجود داشته باشد (پیشنهاد طراحی).
- PromotionRule + immutable RuleRevision: Draft/Published/Scheduled/Paused/Expired/Archived به عنوان حالت‌های پیشنهادی؛ نسخه فعال اقتصادی را مستقیم ویرایش نکن؛ انتشار اتمیک، optimistic revision، تاریخ شروع/پایان و snapshot. نسخه قدیم برای سفارش و بازگشت قابل ارجاع.
- ConditionTree: AND/OR/NOT گروه‌های محدود عمق و تعداد node، predicate typed، operand type و unit/currency؛ validation server-side، unknown/missing fact = Unknown، NOT Unknown نباید اجازه تخفیف بسازد؛ فقط True واجد شرایط.
- QualifyingSelector و RewardSelector جدا؛ شناسه Offer/Product/Variant/Brand/Category/Seller/Group و دامنه line, seller cart, whole cart, shipping group. انتخاب هدیه از Offer قابل عرضه نه Product بدون قیمت/مالک/موجودی. واحدهای ناسازگار بدون قرارداد تبدیل جمع نشوند.
- TierSchedule: range/threshold/repetition، all-units vs marginal؛ مرز inclusive/exclusive صریح، منع overlap/gap طبق سیاست و عدم شمارش دوباره. Quantity decimal معتبر طبق واحد. تعداد صحیح برای هدیه countable.
- Benefits (چندتایی/ترتیب روشن): PercentageOff, FixedAmountOff, SetPrice, GiftProduct, GiftBundle, GiftChoice, ShippingDiscount (تا 100%), Cashback, LoyaltyPoints. SetPrice شرطی فقط adjustment، قیمت پایه را mutate یا افزایش ندهد؛ cashback و points deferred obligations نه کاهش دوباره payable. Pack چند جزء و مالکیت/رزرو جدا.
- Limits: هر سفارش/کاربر/گروه/کوپن/کمپین/کالا، تعداد واحد یا مبلغ، window، total budget به ارز مشخص، reward quantity cap، TTL، وضعیت reserve/consume/release. محدودیت نباید به cache یا UI واگذار شود.
- Funding: مالک تأمین Seller/Platform/co-funded؛ هر benefit یک یا چند سهم با مبلغ/درصد روشن، توافق و نسخه مجوز، سقف، ارز و ledger مصرف. 15+5 واحد درصد از base با 75/25 سهم از discount 20% برابر است ولی این دو مفهوم را در قرارداد مخلوط نکن. هزینه هدیه و ارسال جداگانه، share exact sum و deterministic remainder.
- Combinability: priority, stack/exclusive group, compatibility, best-deal objective و bounded search. eligibility و capacity معتبر قبل از انتخاب نهایی، tie-break stable IDs/revision؛ سیاست legacy با نسخه صریح حفظ شود. BestDeal فقط بین مجموعه مجاز و با معیار پولی قابل مقایسه؛ ارزش فرضی هدیه/points به پول تبدیل نشود.
- Coupon: trigger/claim نه engine؛ normalized code، عمومی/اختصاصی/one-time، scope/expiry/quota، جلوگیری از enumeration/race، token redaction.
## 3. facts و شرایط
محصول/تنوع/برند/دسته/Offer؛ min/max/range/multiple quantity؛ line/cart/seller subtotals از Pricing؛ مشتری/گروه/سازمان/loyalty؛ first/nth order, cumulative paid spend, last purchase (تعریف نهایی با Order و returns)؛ seller/group؛ market/channel، geography from selected destination؛ date/time/day-of-week بر اساس timezone صریح با UTC instant، DST؛ payment method انتخاب و تأیید واقعی؛ coupon. Locale ≠ market ≠ currency. Facts فقط از قرارداد مالک، نه browser/DB join یا کوکی. Snapshot/version هر fact مؤثر و semantics Unknown ثبت شود.
## 4. تمام 35 الگوی هدف و سازنده پایه
| ID | الگو | ترکیب اجزای مشترک | فاز |
|---|---|---|---|
| P01 | درصدی | PercentageOff | 1 |
| P02 | مبلغ ثابت | FixedAmountOff + currency | 1 |
| P03 | قیمت ویژه | SetPrice | 1 |
| P04 | حجمی | quantity threshold + benefit | 1 |
| P05 | پلکانی تعدادی | quantity tier all-units | 1 |
| P06 | پلکانی مبلغی | subtotal tier | 1 |
| P07 | پلکانی تجمعی | marginal tier | 1 |
| P08 | هدیه مشابه (حالت خودکار حذف‌شده طبق §17) | فقط سناریوی هدیه با Offer صریح؛ بدون استنتاج هدف از خرید | 1 |
| P09 | هدیه متفاوت | distinct eligible reward Offer | 1 |
| P10 | پک هدیه | GiftBundle | 1 |
| P11 | انتخاب هدیه | GiftChoice + one/limited selection | 1 |
| P12 | تکرارشونده | repetition + cap + gift/benefit | 1 |
| P13 | خرید ترکیبی | distinct qualifying groups + benefit | 1 |
| P14 | قیمت ویژه بسته | bundle target total allocation | 1 |
| P15 | ارزان‌ترین رایگان | deterministic lowest eligible line/unit | 1 |
| P16 | محصول دوم | nth eligible reward unit | 1 |
| P17 | خرید اول | authoritative order history + predicate | 2 |
| P18 | خرید چندم | order count + predicate | 2 |
| P19 | وفاداری | tier/segment fact | 2 |
| P20 | مشتری غیرفعال | last eligible purchase time | 2 |
| P21 | سابقه خرید | paid net spend over window/currency | 2 |
| P22 | مشارکتی | funding agreements + benefit split | 2 |
| P23 | کد تخفیف | coupon trigger + limits | 2 |
| P24 | ارسال رایگان | ShippingDiscount 100% | 1 |
| P25 | تخفیف ارسال | ShippingDiscount rate/amount | 1 |
| P26 | زمانی | schedule predicate | 1 |
| P27 | فروش لحظه‌ای | window + unit quota + reservation | 2 |
| P28 | جغرافیایی | verified destination fact | 1 |
| P29 | کانال فروش | channel predicate | 1 |
| P30 | روش پرداخت | verified payment-method fact/requote | 2 |
| P31 | اختصاصی | customer/group selector | 1 |
| P32 | Cashback | deferred Wallet credit obligation | 2 |
| P33 | امتیاز وفاداری | deferred owner points obligation | 2 |
| P34 | معرفی مشتری | referral eligibility/attribution + reward | 2 |
| P35 | ترکیبی | multiple benefits + stacking/funding/limits | 1+2 |
فازها release وابسته به قرارداد مالک هستند. هیچ الگوئی قبل از اتصال واقعی، proof و UAT در UI فعال نشود؛ وابستگی ناموجود disabled با علت واقعی، نه fake success.
## 5. قرارداد محاسبه/اجرای تجاری
Pricing quote → authoritative normalized cart context → Promotion preview/evaluate → allocations goods/shipping/gift intent → Tax بر پایه taxable واقعی و سیاست مالک → Checkout final re-evaluation & payable acceptance → reservation of quotas/funding + Inventory gift/paid items → Order immutable snapshots + existing payment lifecycle → confirmed consumption/settlement/rewards، یا release/compensate.
Input: edition/deployment/tenant/store/market/channel/currency, cart/customer/actor, pricing/offer revisions, stable line IDs, decimal qty/unit, base money tax-exclusive, selected shipping groups/rate revisions, payment method, coupon claims, explicit effectiveAt, eligibility snapshots, selected gift IDs, policy revisions. Output: evaluation ID/hash, rule/revision & per-benefit allocations (line/group/quantity/currency/pre/post/tax basis), funding splits, gift intent/selection & stock feasibility, deferred reward instructions, rejected reason codes, caps/quote expiry. Quote/simulator pure read (no hold/credit). Commit accepts exact intent fingerprint and expected revision; same key same intent replay, same key changed intent conflict, duplicate prevention/one durable result under concurrent requests, stale quote reprice and explicit acceptance, compensation/reconcile on failure after first write. No partial financial effect masquerading as success. Preserve existing checkout commit barrier/holds, do not invent distributed atomic transactions; use existing process ownership and outbox, document exact transactional boundary and durable recovery.
## 6. Money, history, returns
Decimal and centrally resolved currency scale/rounding; IRR integer; no implicit FX. Allocation sum equals total and funding shares; remainder stable by line/benefit ID; caps ensure no negative item/shipping/payable. Do not count deferred credit as current payment reduction. Tax rules (gift, shipping, co-funding) decided with Tax owner; refunds from immutable actual paid allocations, not current rule. Partial returns, cancellation, gift keep/return, reward reversal and budget release policy explicitly approved; never refund above paid amount or silently claw back. Order owns multi-adjustment immutable history, Returns owns refund decision, Settlement owns accrual/reversal; preserve original scalar legacy records and make missing detail explicitly unknown, not invented.
## 7. مالکیت ماژول‌ها
Promotion rules, economic campaign, coupon/limits/funding commitment and decision evidence; Pricing base/contract/authored campaign price; Offer seller ownership/lifecycle and eligibility references; Catalog product/variant/UOM; Inventory stock/gift holds; Shipping rates/group and eligibility; Order accepted snapshots, paid-order history contract and orchestration; Payment payment method/payable confirmation; Tax tax basis/rules; Returns refund/return decisions; Settlement seller/platform financial accrual; Wallet credit/reversal. Loyalty/referral program owner not established in inspected module tree; choose approved ownership and real contracts in design phase, no direct credit/points or reuse refund-only port. Contracts only, no foreign DbContext/domain/internal import. No duplicate engine for Offer or merchandising. No new Host business logic.
## 8. UX / admin and seller
Reuse existing admin promotions feature + shared AppDataGrid, combobox, forms, toast, messagebox and actual route/menu conventions. Proposed menu: Campaigns, Rules, Templates (35), Coupons, Funding/Budgets, Simulator, Reports, Redemption history. Template maps to same typed model, editable conditions (group AND/OR/NOT), qualifying and reward scope, multiple benefits, tiers, limits, funding, stacking, version/schedule and preview. Offer Discounts tab displays owned relevant rules & status, allows permitted association/navigation/authoring via Promotion owner contracts; preserve seven-tab layout, readonly vs edit permissions. Seller cannot fund another seller or platform without agreement; platform/admin delegated access, maker-checker high-risk approval proposal. FA/EN from DB registry, RTL/LTR, currency-aware precision, Persian calendar presentation via shared provider, searchable catalog choices, mobile no overflow. Frontend Design skill → actual preview → STOP_FOR_DESIGN_APPROVAL → implementation → Impeccable → real Playwright. Not an approved pixel-level design.
## 9. Safety and performance
Bound AST depth/node count, rule count, candidates/combination search and query limits, bulk fact retrieval, version keyed cache isolated by commerce context; never cache consent/quota truth or authorize from UI. Reject malformed/unknown operator/action, negative/overflow values, overlap, missing fact and stale version. Stable customer identity, coupon redaction, audit actor/time/before-after, explicit permission/owner checks, cross-tenant tests. Report per-rule evaluation reason and funding/redeemed vs reserved totals; no sensitive coupon logging. Use current batch evaluation and existing guards as regressions; measurable p95/DB query budgets set against real baseline at P0, not invented performance claims.
## 10. Open decisions before implementation
Approval needed for exact tier boundary and reward repetition semantics; qualifying item reuse; best-deal value/ties/stacking policy; gift unavailable/substitution & return policy; qualifying history (paid/completed/net returns, guest identity/time window); referral fraud/attribution and loyalty owner; payment/shipping ordering and tax treatment; funding consent/budget currency and refund/cashback clawback, usage release after payment/refund; migration compatibility and rollout. Architect proposes safe defaults during P0 and records owner-approved decisions; no silent business policy. No feature advertised before applicable proof.

## 11. PROMO-SCALE-001 — P0 critical, owner requirement (2026-11-30)
Minimum mandatory Marketplace workload: 1,000 sellers and 500,000 distinct catalog products, with concurrent seller-authored promotions, overlapping platform/seller campaigns and an individual campaign targeting 500,000 products. Product count is not Offer count; measure variants/Offers separately and retain realistic skew, hot sellers/items and broad/narrow scopes. SingleStore must retain behavior and isolation. No design approval without the architecture and verification plan for this baseline; no implementation acceptance without measured proof. This is a design requirement, not demonstrated capacity.
- Proposed stretch targets (not owner-approved hard limits or measured capacity): 10,000 sellers, 1M products, 5M Offers, 100k active rules, 5k evaluation requests/s and 1k concurrent checkout requests. P0 must document workload mix, infrastructure, data sizes, concurrency, rate, latency/error SLOs and resource limits; obtain explicit approval before treating provisional numbers as contractual. Report separately baseline and stretch results.
- Compact scoped rules (seller, category, brand, attributes, explicit selection via paginated/server-side search); do not require per-product rule duplication or full catalog expansion at publish. Allow justified bounded explicit memberships/projections, measured storage/write amplification and deletion/invalidation. No browser loading all product IDs; bulk selection, exclusions, asynchronous progress, retry/idempotency and cancellation semantics.
- Indexed candidate selection by tenant/edition, owner, scope, time/version; bulk facts and batched evaluation for storefront (40 cards), cart and checkout. No full scan of active rules per item, no per-card port call or N+1; prove query counts and EXPLAIN (ANALYZE, BUFFERS) under representative skew. Bound rule AST and stacking search with explicit safe overflow behavior; never silently omit eligible rules or return an incorrect best deal.
- Compile/cache immutable revisions by tenant/edition, context and revision; publication/withdrawal use version fencing, reliable invalidation, restart/replay and bounded lag. Cached storefront estimates cannot authorize checkout; checkout revalidates authoritative eligibility, price, revision, quotas and gift stock before commit. No stale charge, cross-owner leakage or fail-open limit.
- Large campaign publication/indexing runs in bounded background batches via existing durable mechanisms, with backpressure, fairness per seller, resumability, atomic effective revision activation or documented safe fallback and observable failure. Do not block checkout on full catalog rebuild. No new product architecture or infrastructure by default; justify any new dependency.
- Budget/redemption/inventory/financial claims remain atomic and idempotent under contention, with independent PG reconciliation, exact currency allocations, rollback, replay and no over-redemption or oversell. Test hot campaign and noisy seller while other sellers/tenants continue to receive correct results.
- Provisional p95 evaluation targets, measured end-to-end across the promotion integration boundary including DB/cache/serialization (not entire page/checkout): single product <10ms; 40-card batch <50ms; cart <100ms; checkout promotion evaluation <150ms. These are planning targets pending hardware/workload measurement and owner ratification; do not conflate them with whole checkout latency or silently weaken them. Record cold/warm, p50/p95/p99, throughput, errors/timeouts, query counts, CPU/RAM/IO, queue lag, cache behavior and lock waits. Baseline, load/soak, burst, publish/withdraw and recovery tests; no success by dropping errors or using toy data. P0 establishes the harness/fixture and measurable test protocol; actual scale proof is required at implementation acceptance on authorized infrastructure, not a production/shared DB mutation.
- Acceptance addendum: `docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/scale-addendum/REQUIREMENTS.json` and `docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES/scale-addendum/ACCEPTANCE-MATRIX.json`. Existing R2 task artifacts stay immutable; architect must incorporate/validate this versioned addendum and approve design before P1 issuance. No scale PASS is implied.

## 12. PROMO-CONDITIONS-001 — تصمیم مالک 2026-12-03: شرایط دریافت و انتخاب Offer

**وضعیت:** تصمیم طراحی مالک برای فهرست ۱۹ نوع شرط و شروط شماره ۱ تا ۱۹؛ نه پذیرش کل P0، نه مجوز P1 یا پیاده‌سازی runtime. این بخش برای UI جاری مرجع است و بر مثال‌های عمومی §3 که به اشتباه مشتری/وفاداری/کوپن را در سازنده شرایط دریافت قرار می‌دهند مقدم است. حقایق موتور و الگوهای P01–P35 حذف نمی‌شوند.

### 12.1 مرز تب‌ها و مدیریت قانون
- تنها تب «شرایط دریافت» مرجع ایجاد، نام‌گذاری، ویرایش، تکثیر، حذف و تکمیل قانون است. تب «مزایای تخفیف» و «تأمین مالی / میزان مشارکت» صرفاً قوانین موجود را با شناسه پایدار انتخاب و تنظیمات مختص خود را تعریف می‌کنند؛ قانون یا شرط اصلی را دوباره ایجاد یا کپی نمی‌کنند. سایر تب‌ها نیز مالک ایجاد قانون نیستند.
- هر قانون کارت/مرز بصری مستقل، نام، وضعیت اعتبار و خلاصه خوانا دارد؛ شرط‌ها با کامپوننت مشترک شرط و گروه‌های AND/OR/NOT ساخته می‌شوند. در FA عنوان قوانین و دکمه افزودن قانون سمت راست (inline-start)، در EN قرینه. کاربر نباید شرط یک قانون را با قانون دیگر اشتباه بگیرد.
- تا زمانی که قانون جاری یا هر قانون موجود ناقص/نامعتبر است، افزودن قانون جدید و مسیرهای معادل ایجاد (از جمله تکثیر) نباید امکان دور زدن گارد را داشته باشند. پیام روشن تکمیل قانون جاری؛ امکان اصلاح یا حذف مجاز قانون ناقص باقی بماند. اعتبار این گارد مربوط به تعریف شرط است، نه تکمیل مزایا/تأمین مالی در تب‌های بعدی. پیش‌نویس ناقص طبق تصمیم Basic قابل ذخیره است؛ انتشار منوط به اعتبار همه بخش‌ها.
- قوانین دارای RuleId پایدار در پیش‌نویس و revision غیرقابل تغییر پس از انتشار هستند. مزایا و تأمین مالی از همان RuleId/نسخه معتبر استفاده کنند. حذف قانون دارای ارجاع باید کنترل شود، بدون dangling reference یا تغییر بی‌صدا؛ سیاست دقیق حذف/انتقال ارجاع هنوز نیازمند تصمیم است.
- سطح وفاداری، گروه/مشخصات مشتری و سگمنت در «مشتریان هدف»؛ نوع فروش عمده/خرده در بازار؛ کوپن/خودکار در نحوه فعال‌سازی، نه predicate این تب. محل ورود خود کد کوپن در UI هنوز نیازمند تصمیم جداگانه است. تاریخ شروع/پایان کمپین در Basic؛ شرایط روز هفته/ساعت مستقل از زمان اعتبار کل کمپین‌اند.

### 12.2 فهرست ثابت بررسی طراحی — 19 نوع شرط فاز اول
شناسه‌های زیر شناسه مستند تصمیم‌اند، نه enum یا schema اجباری تولید. شماره ۱ تا ۱۹ در این مرحله کالبدشکافی و در سطح طراحی مالک تصویب شده‌اند؛ جزئیات باز قراردادهای اجرایی و گیت‌های اقتصادی پابرجاست.

| ID | شرط | گروه | وضعیت طراحی |
|---|---|---|---|
| COND-01 | پیشنهاد (Offer) | کالا | تصمیم §12.3 |
| COND-02 | وارینت | کالا | تصمیم §12.4 |
| COND-03 | برند | کالا | تصمیم §12.4 |
| COND-04 | دسته‌بندی | کالا | تصمیم §12.4 |
| COND-05 | فروشنده | تجاری | تصمیم §12.4 |
| COND-06 | بازار | تجاری | تصمیم §12.4 |
| COND-07 | ارز | تجاری | تصمیم §12.4 |
| COND-08 | خرید اول | سابقه خرید | تصمیم §12.5 |
| COND-09 | تعداد سفارش‌های گذشته | سابقه خرید | تصمیم §12.7 |
| COND-10 | مجموع مبلغ خرید گذشته | سابقه خرید | تصمیم §12.7 |
| COND-11 | مبلغ سبد خرید | سبد | تصمیم §12.8 |
| COND-12 | تعداد ردیف سبد خرید | سبد | تصمیم §12.8 |
| COND-13 | تعداد کل اقلام سبد خرید | سبد | تصمیم §12.8 |
| COND-14 | وزن سبد خرید | سبد | تصمیم §12.8 |
| COND-15 | روش ارسال | سفارش | تصمیم §12.9 |
| COND-16 | روش پرداخت | سفارش | تصمیم §12.11؛ اجرای اقتصادی همچنان gated |
| COND-17 | روز هفته | زمان | تصمیم §12.10 |
| COND-18 | بازه ساعت | زمان | تصمیم §12.10 |
| COND-19 | تعداد خرید از کالاهای مشمول قانون | سبد/تعداد واجدشرایط | تصمیم §12.12 |

تعداد ردیف با مجموع تعداد اقلام و تعداد اقلام مشمول قانون متفاوت است (۱۰ شامپو + ۲۰ صابون = ۲ ردیف و ۳۰ عدد در صورت واحد سازگار؛ اگر فقط شامپو مشمول است، تعداد واجدشرایط ۱۰). نحوه شمارش با چند قانون، واحدهای متفاوت و سبد فروشنده بعداً تعیین می‌شود. این فهرست UI به تنهایی مجوز اجرای سیاست‌های باز قبلی، به‌ویژه Payment و Shipping، نیست.

### 12.3 COND-01 — پیشنهاد (Offer)، انتخاب مستقیم و انتخاب پویا
Offer یک پیشنهاد فروش مشخص برای وارینت و فروشنده است؛ Product، Variant و Offer یک هویت نیستند. شرط تشخیص می‌دهد کدام پیشنهاد واجد شرایط است؛ اعمال تخفیف بر همان اقلام، اقلام دیگر یا کل سبد در تب مزایا/RewardSelector تعیین می‌شود.

**حالت مستقیم:** انتخاب OfferIdهای مشخص از گرید موجود با جستجو، فیلتر، صفحه‌بندی سمت سرور و انتخاب گروهی. نمایش شمارنده/خلاصه و امکان مدیریت انتخاب، نه هزاران tag و نه ورود GUID/لیست جداشده با کاما. عملگرهای پیشنهادی تأییدشده در گفت‌وگوی شرط Offer: شامل یکی از (حداقل یکی از انتخاب‌ها در سبد)، شامل همه (تمام انتخاب‌ها در سبد)، شامل هیچ‌کدام (هیچ انتخابی در سبد نیست). انتخاب خالی/نامعتبر مجاز به اعطای تخفیف نیست. شناسه پایدار مرجع است، نه نام، کد نمایشی یا قیمت.
 
**حالت پویا:** از همان سازنده شرط typed با گروه‌های AND/OR/NOT در scope یک Offer استفاده شود. فیلدهای انتخاب پویای مورد تأیید: کالا، وارینت، برند، دسته‌بندی، فروشنده، قیمت فروش، بازار، ارز. این فیلدها زیرمجموعه selector پیشنهادند و شرط مستقل بیستم محسوب نمی‌شوند. مثال:
```
Offer selector:
  AND (
    Product = A,
    Variant = B,
    SalePrice < 300000 [currency: explicit]
  )
```
هر سه predicate باید بر همان Offer و همان context معتبر قیمت برقرار باشند. وجود Product/Variant در یک ردیف و قیمت مطلوب در ردیف دیگر نباید شرط را True کند. پیشنهاد تازه فروشنده مجاز که همان شرایط را داشته باشد بدون ویرایش/انتشار مجدد قانون مشمول می‌شود؛ تغییر قیمت می‌تواند آن را وارد/خارج کند. مبلغ مثال فقط برای توضیح است؛ واحد پول صریح، قیمت از quote معتبر Pricing قبل از adjustment همان Promotion، بدون FX ضمنی، بدون hardcode تومان/ریال یا قیمت ارسالی browser. تعیین جزئیات دقیق basis و عملگرهای عددی در طراحی قرارداد، نه افزودن سیاست تجاری اعلام‌نشده.

**مرز اجرا:** Promotion مالک rule/selector/revision است؛ Offer مالک هویت، مالکیت و وضعیت عرضه؛ Catalog مالک کالا/وارینت/برند/دسته؛ Pricing مالک قیمت و context بازار/ارز. فقط Contracts و facts معتبر از مالک، CQRS، مجوز/دامنه فروشنده و CommerceContext موجود، Unknown در صورت fact ناموجود و NOT Unknown غیرمجاز برای eligibility. شرط پویا کد دلخواه یا SQL آزاد نیست؛ قیود عمق/تعداد node موجود حفظ شوند. انتخاب مستقیم و پویا به یک موتور/کامپوننت مشترک متصل‌اند، نه موتور دوم.
 
**مقیاس:** برای ۱۰۰۰ فروشنده و ۵۰۰٬۰۰۰ محصول، selector پویا به فهرست کامل OfferId تبدیل/ذخیره نشود. استفاده از indexed candidate selection، bulk facts از قرارداد مالک، ارزیابی batch روی کاندیداهای مرتبط سبد/storefront، revision cache با fencing و context isolation؛ بدون N+1، اسکن کل کاتالوگ یا انتقال تمام شناسه‌ها به browser. انتخاب مستقیم بزرگ نیز طبق §11 با membership/صفحه‌بندی محدود و اندازه‌گیری واقعی طراحی شود.

**معیارهای بررسی بعدی (طرح تست، هنوز NOT_RUN):** انتخاب مستقیم یک/همه/هیچ، Offer متفاوت همان Variant، ترکیب پویا مثبت، قیمت مساوی آستانه رد، شرط‌های پراکنده بین دو Offer رد، ورود پیشنهاد جدید و تغییر قیمت، fact ناموجود و currency mismatch، جداسازی فروشنده/edition، عدم ایجاد rule از تب مزایا/تأمین مالی، گارد قانون ناقص و FA/EN/mobile، بررسی مقیاس §11. ماتریس immutable قبلی 119 مورد تغییر نمی‌کند؛ معمار هنگام صدور تسک مصوب، addendum سازگار و دقیق با این تصمیم می‌سازد.

### 12.4 COND-02–07 — خانواده مشترک انتخاب مقادیر (تصمیم مالک 2026-12-03)

وارینت، برند، دسته‌بندی، فروشنده، بازار و ارز از یک خانواده شرط typed و یک کامپوننت مشترک انتخاب شرط استفاده می‌کنند؛ نه شش کامپوننت یا موتور مجزا. نوع شرط، عملگر و انتخاب مقدار از مرجع معتبر همان نوع. چهار عملگر مشترک:

| عملگر UI | مفهوم |
|---|---|
| برابر با | برابر با یک مقدار مشخص (انتخاب تکی) |
| برابر نباشد با | غیر از یک مقدار مشخص (انتخاب تکی) |
| یکی از موارد باشد | عضویت در مجموعه انتخاب‌شده (OR میان مقادیر) |
| هیچ‌کدام از موارد نباشد | عدم عضویت در مجموعه انتخاب‌شده |

انتخاب مجموعه خالی یا مقدار نامعتبر شرط کامل محسوب نمی‌شود. fact ناموجود Unknown است، نه مجوز تخفیف از طریق عملگر منفی. گروه‌های AND/OR/NOT در سازنده مشترک طبق §12.1 حفظ شوند. عملگرهای منفی نسبت به scope همان predicate سنجیده شوند، نه تبدیل ضمنی به نبود آن مقدار در کل سبد.

| شرط | قابلیت اختصاصی |
|---|---|
| COND-02 وارینت | انتخاب مستقیم VariantId یا انتخاب پویا با کالا و ویژگی‌های تنوع (مانند رنگ، اندازه) از قرارداد Catalog و همان سازنده typed؛ تمام ویژگی‌های ترکیب روی همان وارینت برقرار باشند. |
| COND-03 برند | انتخاب تکی یا چندتایی از مرجع برند Catalog. |
| COND-04 دسته‌بندی | انتخاب تکی یا چندتایی از درخت دسته‌بندی Catalog؛ گزینه «شامل زیردسته‌ها نیز باشد» برای پوشش تمام نوادگان بدون انتخاب تک‌تک آن‌ها؛ در حالت غیرفعال فقط دسته‌های انتخاب‌شده. |
| COND-05 فروشنده | انتخاب تکی یا چندتایی از مرجع فروشنده مجاز؛ مالک کمپین و دامنه مجوز با شرط فروشنده جایگزین نمی‌شوند. |
| COND-06 بازار | انتخاب بازارهای تعریف‌شده از مرجع معتبر؛ نوع فروش عمده/خرده در بازار، نه شرط مستقل. |
| COND-07 ارز | انتخاب ارزهای تعریف‌شده از مرجع معتبر؛ شرط ارز اجازه تبدیل ضمنی ارز یا تغییر ارز کمپین نمی‌دهد. |

**Scope مشترک:** ترکیب predicateهای مربوط به کالا روی همان ردیف/Offer و facts همان وارینت بررسی شود. مثال: برند سامسونگ AND دسته موبایل، با سامسونگ در یک ردیف و موبایل در ردیف دیگر True نیست. Market/Currency از context تجاری معتبر همان ارزیابی؛ ارجاع به شناسه یا کلید پایدار مرجع، نه نام نمایشی، بدون داده جعلی یا دسترسی مستقیم به DB ماژول دیگر. داده‌های چندمقداری دسته‌بندی با semantics عضویت سازگار با گزینه زیردسته‌ها ارزیابی شوند؛ جزئیات mapping مالک Catalog باید در قرارداد اجرایی تعیین شود.

**UI/مقیاس:** همان AppDataGrid/picker مشترک جستجوشونده، انتخاب گروهی، صفحه‌بندی سمت سرور برای مجموعه‌های بزرگ و شمارنده/خلاصه انتخاب؛ بدون هزاران tag، GUID خام یا بارگذاری تمام کاتالوگ. مراجع کوچک از selector مشترک مناسب استفاده کنند. انتخاب پویای وارینت و درخت دسته‌بندی نباید به گسترش همه شناسه‌های کاتالوگ در مرورگر/هنگام انتشار منجر شود؛ قیود §11 و §12.3، RTL/LTR و مجوزها حفظ شوند.

**طرح تست بعدی، NOT_RUN:** هر چهار عملگر روی fact معتبر/ناموجود و انتخاب خالی؛ وارینت مستقیم/پویا و ترکیب ویژگی روی یک وارینت؛ دسته مستقیم/فرزند/نواده و عدم انطباق خارج از زیرشاخه؛ برند و دسته روی همان ردیف در برابر دو ردیف متفاوت؛ فروشنده مجاز/غیرمجاز، بازار و ارز واقعی context؛ انتخاب بزرگ بدون انفجار UI/ID و استفاده از کامپوننت مشترک. این موارد به addendum پذیرش آینده می‌روند؛ ماتریس immutable قبلی دست‌نخورده است.

### 12.5 COND-08 — خرید اول (تصمیم مالک 2026-12-03)

- فقط دو محدوده: «اولین خرید از کل پلتفرم» بدون انتخاب اضافی، یا «اولین خرید از فروشنده خاص» با انتخاب دقیقاً یک فروشنده. در SingleStore فقط کل فروشگاه (محدوده تجاری معتبر همان فروشگاه)؛ در Marketplace هر دو گزینه برای actor مجاز، با رعایت مجوز و مالکیت کمپین.
- انتخاب فروشنده تکی و جستجوشونده از مرجع موجود؛ چندانتخابی، انتخاب همه فروشنده‌ها، scope ضمنی از سایر شروط، محدوده برند/دسته/بازار/وارینت/Offer و گزینه مستقل «خرید اول نباشد» در UI این شرط وارد نشوند. برای چند فروشنده، کاربر چند قانون مستقل تعریف می‌کند؛ هر قانون مزایا و مشارکت مستقل دارد. شرط اول بودن از سابقه خرید در همان scope محاسبه می‌شود، نه از سابقه استفاده از یک کمپین.
- پیشنهاد قبلی درباره خرید موفق: سفارش پرداخت‌نشده، لغوشده و پرداخت ناموفق سابقه خرید موفق نیستند؛ سفارش موفق و تأییدشده سابقه است؛ خرید موفقِ بعداً کاملاً مرجوع‌شده برای جلوگیری از سوءاستفاده سابقه می‌ماند. این سیاست وضعیت‌ها هنوز به نگاشت دقیق و تصمیم تجاری با مالک Order/Payment/Returns نیاز دارد (خصوصاً پرداخت غیرآنلاین، تسویه، لغو بعد از پرداخت و سفارش مهمان)؛ از UI یا شمارش ساده Order جعل نشود. قابلیت first purchase در صورت نامعلوم بودن سابقه/هویت fail closed است.
- Backend از facts و قرارداد معتبر Order و context مجاز استفاده کند. کنترل هم‌زمانی در checkout برای جلوگیری از دریافت دو تخفیف خرید اول در scope یکسان، اتمیک و idempotent باشد؛ quote/simulation صرفاً read، رزرو/مصرف و آزادسازی یا compensation تحت قرارداد مالک. جزئیات تراکنش/کلید و lifecycle در طراحی اجرایی تعیین شود؛ این تصمیم مجوز ایجاد زیرساخت یا تغییر Domain جاری نیست.
- طرح تست بعدی (NOT_RUN): خرید اول/خرید موفق قبلی در platform و یک seller خاص، خرید قبلی از seller دیگر، تک‌انتخابی و جلوگیری از چندانتخابی، محدودیت SingleStore و actor scope، Unknown، هم‌زمانی، replay و failure/release؛ سیاست نهایی وضعیت سفارش باید پیش از صدور تست اجرایی تثبیت شود.

### 12.6 استاندارد مشترک انتخابگر داده حجیم — PROMO-PICKER-SCALE-001 (تصمیم مالک 2026-12-03)

این قرارداد برای همه انتخابگرهای حجیم موتور تخفیفات (فروشنده، Offer، وارینت، کالا، مشتری و سایر مراجع حجیم) الزامی است؛ نه یک کامپوننت اختصاصی برای خرید اول.

- **Server-side Search + Pagination:** بار اولیه حداکثر ۲۰ رکورد؛ صفحه‌های بعد با اسکرول/مکانیزم استاندارد انتخابگر. برای مدال گرید صفحه‌بندی/جستجوی سمت سرور و محدودیت صفحه حفظ شود. هیچ درخواست یا cache مرورگر برای دریافت همه فروشندگان/محصولات/شناسه‌ها وجود نداشته باشد.
- جستجو بر اساس نام یا کد مرجع در Backend با debounce 300ms در UI؛ درخواست قبلی لغو یا پاسخ stale نادیده گرفته شود. ترتیب پایدار، محدودیت حجم پاسخ، مجوز/context و filtering سمت سرور. حالت loading/empty/error/retry واضح و دسترس‌پذیر، RTL/LTR.
- در ویرایش قانون، مقدار انتخاب‌شده با شناسه پایدار از مرجع مجاز بازیابی شود، حتی اگر خارج از صفحه فعلی باشد. نام نمایش داده شود، نه GUID خام. برای خرید اول فقط یک SellerId؛ برای شرایط چندانتخابی قبلی شمارنده/خلاصه و گرید مدیریت انتخاب، نه هزاران tag.
- استفاده از کامپوننت‌ها و APIهای موجود طبق معماری؛ اگر قرارداد جستجوی مرجع لازم نیست/در دسترس نیست، پیش از پیاده‌سازی بررسی شود و فقط از مسیر مالک تکمیل شود. No N+1, no unbounded client-side filtering, no full dataset preload. هدف §11: 1,000 sellers / 500,000 products؛ کارایی واقعی نیازمند اندازه‌گیری است.
- طرح تست (NOT_RUN): page size <=20 در اولین بار و پاسخ‌های combobox، جستجوی نام/کد، صفحه بعد، stale response، بازیابی یک مقدار خارج صفحه، عدم بارگیری همه رکوردها، محدودیت مجوز، نمایش درست انتخاب در RTL/LTR و mobile، پوشش داده حجیم با query/payload metrics.

### 12.7 COND-09 و COND-10 — سابقه سفارش و مبلغ خرید چندارزی (تصمیم مالک 2026-12-03)

دو شرط از خانواده مشترک سابقه خرید §12.5 استفاده می‌کنند؛ محدوده کل پلتفرم/فروشگاه یا دقیقاً یک فروشنده مشخص. SingleStore فقط کل فروشگاه، Marketplace هر دو محدوده در چارچوب مجوز. انتخابگر فروشنده تکی مطابق §12.6؛ چند فروشنده با قوانین مستقل. کامپوننت مشترک شرایط، بدون تکرار UI یا موتور.

| پارامتر | COND-09 تعداد سفارش‌های گذشته | COND-10 مجموع مبلغ خرید گذشته |
|---|---|---|
| محدوده | کل پلتفرم یا یک فروشنده | کل پلتفرم یا یک فروشنده |
| بازه زمانی | تمام سابقه / N روز گذشته / از تاریخ تا تاریخ | همان |
| عملگر | برابر، نابرابر، بزرگ‌تر، بزرگ‌تر یا مساوی، کوچک‌تر، کوچک‌تر یا مساوی، بین دو مقدار | همان |
| مقدار | تعداد صحیح نامنفی | مبلغ decimal نامنفی |
| ارز مبنا | ندارد | انتخاب دقیقاً یک ارز از مرجع معتبر سیستم |

- **تبدیل چندارزی صریح:** تمام خریدهای موفق در محدوده و بازه منتخب، مستقل از ارز اصلی، به ارز مبنای انتخاب‌شده در COND-10 تبدیل و سپس جمع شوند. ارز مبنای شرط الزاماً ارز کمپین نیست؛ انتخاب ارز در این شرط برای سنجش سابقه است، نه تغییر ارز پرداخت یا مزایا. ارزهای دیگر از مجموع حذف نشوند. نرخ معتبر تاریخی زمان خرید از مرجع مرکزی ارز/قرارداد مالک، با زمان مؤثر، هویت نرخ و نسخه قابل حسابرسی؛ از نرخ روز یا نرخ ساختگی استفاده نشود. نرخ/مسیر تبدیل ناموجود یا نامعتبر، در صورت اثر بر نتیجه، fact را Unknown می‌کند؛ هرگز به صفر یا حذف خرید تبدیل نشود. اصل منع FX ضمنی در سایر بخش‌های موتور پابرجاست؛ این تبدیل صریح تنها برای سنجش COND-10 است.
- مبلغ مرجوعی از مجموع خرید کسر شود؛ برای برگشت، معادل تاریخی مبلغ برگشتی بر پایه خرید اصلی و ارجاع به تخصیص واقعی آن حفظ شود تا نوسان ارز مقدار خالص همان خرید را تحریف نکند. سفارش ناموفق یا لغوشده در تعداد/مبلغ وارد نشود. این تصمیم مبلغ خالص با سیاست پیشنهادی جلوگیری از سوءاستفاده خرید اول (§12.5) یکی نیست؛ وضعیت دقیق شمارش سفارش کاملاً مرجوع‌شده در COND-09، مرز زمانی، تعریف خرید موفق، مبنای مبلغ (کالا/مالیات/ارسال و تخصیص فروشنده)، قواعد گردکردن تاریخی و mapping وضعیت‌های Order/Payment/Returns در طراحی قرارداد اجرایی تثبیت شوند. بازه باید بر اساس تاریخ مؤثر خرید و timezone معتبر باشد؛ معنای N روز (روز تقویمی یا مدت لغزان) و شمول مرزها در قرارداد روشن شود، نه حدس UI.
- مثال توضیحی، نرخ‌ها فرضی: 100 USD + 200 EUR با معادل تاریخی 220 USD + 50 GBP با معادل تاریخی 65 USD = 385 USD، در صورت انتخاب USD و نبود مرجوعی. بدون خرید یا مرجوعی جدید، صرف تغییر نرخ امروز نتیجه تاریخی را تغییر ندهد.
- **مقیاس:** خواندن تمام سفارش‌ها در هر ارزیابی تخفیف ممنوع. طراحی read model / تجمیع سابقه خرید مشتری به تفکیک scope پلتفرم/فروشنده، ارز اصلی و بازه زمانی با نگهداشت اطلاعات کافی نرخ تاریخی و بازگشت؛ تجمیع صرفاً بر اساس ارز بدون نرخ/زمان کافی نیست. Order/Returns و مرجع نرخ ارز صاحبان facts؛ بدون query مستقیم به DB ماژول دیگر، جدول نرخ مستقل Promotion یا وابستگی خارجی جدید. تجمیع و به‌روزرسانی idempotent، سازگار با replay/اصلاح/مرجوعی، قابل تطبیق با منبع، freshness و Unknown صریح؛ هنگام checkout facts به‌روز و معتبر باشند. طراحی فیزیکی و اندازه‌گیری §11 هنوز در انتظار مرحله اجراست.
- طرح تست بعدی (NOT_RUN): سابقه platform/seller مجزا، تمام سابقه و بازه‌های زمانی و مرزها، هر هفت عملگر، تعداد مستقل از ارز، چندارزی با نرخ تاریخی و ارز مبنای متفاوت، ثابت ماندن نتیجه با تغییر نرخ روز، مرجوعی جزئی/کامل، لغو/ناموفق، نبود نرخ/سابقه، تطابق read model با منبع و replay، scope/edition و اندازه‌گیری query. ماتریس قبلی immutable باقی بماند؛ addendum پذیرش در زمان صدور تسک ایجاد شود.

### 12.8 COND-11–14 — مشخصات سبد خرید در سطح پلتفرم یا فروشنده (تصمیم مالک 2026-12-03)

مبلغ سبد، تعداد ردیف، تعداد کل اقلام و وزن سبد در یک خانواده شرط مقایسه عددی و کامپوننت مشترک قرار می‌گیرند. هر چهار شرط همان هفت عملگر §12.7 (برابر، نابرابر، بزرگ‌تر، بزرگ‌تر یا مساوی، کوچک‌تر، کوچک‌تر یا مساوی، بین دو مقدار) را دارند.

- محدوده هر شرط: کل سبد پلتفرم/فروشگاه یا فقط اقلام متعلق به دقیقاً یک فروشنده مشخص. SingleStore فقط کل سبد فروشگاه؛ Marketplace هر دو در محدوده مجاز actor و کمپین. انتخاب فروشنده تکی، جستجو و صفحه‌بندی سمت سرور طبق §12.6. چند فروشنده در یک انتخاب مجاز نیستند؛ برای آن‌ها قانون مستقل. دسترسی به جمع کل سبد یا نتیجه مربوط به فروشنده دیگر تابع مجوز/قرارداد مالک است و این گزینه مجوز تازه ایجاد نمی‌کند.
- COND-11 مبلغ سبد: جمع مبلغ کالاهای همان محدوده از قیمت معتبر Pricing، قبل از اعمال تخفیفات کمپینی، بدون مالیات و هزینه ارسال. مبلغ و ارز معتبر صریح؛ شرط نباید بر اثر تخفیف خود کمپین تغییر نتیجه دهد. تعریف دقیق currency/basis و rounding مطابق قرارداد موجود و منع تبدیل ضمنی؛ تصمیم تبدیل تاریخی §12.7 صرفاً برای سابقه خرید است، نه مجوز تبدیل خودکار سبد.
- COND-12 تعداد ردیف: تعداد ردیف‌های واقعی سبد در همان محدوده؛ مقدار صحیح نامنفی. ردیف را با تعداد واحدها یا تعداد محصولات یکتا یکی نکن.
- COND-13 تعداد کل اقلام: مجموع quantity اقلام همان محدوده، بدون فیلتر واجدشرایط بودن قانون؛ مثال ۱۰ شامپو + ۲۰ صابون، ۲ ردیف و ۳۰ عدد، در صورت واحد سازگار. درباره مقادیر کسری و UOMهای ناسازگار از قرارداد مالک استفاده شود، نه جمع دلخواه کیلوگرم با عدد.
- COND-14 وزن سبد: مجموع وزن واقعی اقلام همان محدوده با لحاظ quantity و تبدیل واحد وزن معتبر به واحد مشترک (گرم/کیلوگرم). وزن نامعلوم، یا داده ناسازگار مؤثر بر نتیجه، Unknown است، نه صفر فرضی. در فاز اول.
- هیچ فیلتر اضافه برند/دسته/Offer یا شرطی از این جنس در این چهار معیار اضافه نشود؛ تعداد کالاهای مشمول قانون موضوع مستقل COND-19 است. شرط دریافت با انتخاب اقلام دریافت‌کننده مزایا یکی نیست.
- facts معتبر از مسیر مالک Cart/Pricing/Offer و مرجع وزن/UOM موجود، با CommerceContext و محاسبه server-side، بدون خواندن DB ماژول دیگر. محاسبه جمع‌های لازم به‌صورت batched و قابل استفاده مجدد در یک ارزیابی، نه پیمایش و query مستقل برای هر rule. Unknown و قواعد scale §11 حفظ شوند.
- طرح تست بعدی (NOT_RUN): هر چهار معیار در کل سبد/یک فروشنده، اختلاف جمع کل و جمع فروشنده، تک‌انتخابی و SingleStore، هفت عملگر/مرز بازه، مبلغ قبل از تخفیف و بدون ارسال/مالیات، تفاوت تعداد ردیف/تعداد اقلام، تبدیل واحد وزن و وزن ناموجود، currency mismatch، تغییر سبد و عدم self-reference، scope مجاز و کارایی. جزئیات UOM، rounding، snapshot مبلغ و رفتار بازه در قرارداد اجرایی نهایی شوند. ماتریس immutable قبلی تغییر نمی‌کند.

### 12.9 COND-15 — روش ارسال و معنای مجموعه‌ای عملگرها (تصمیم مالک 2026-12-03)

- محدوده کل سبد پلتفرم/فروشگاه یا اقلام/گروه‌های ارسال یک فروشنده مشخص. SingleStore فقط کل فروشگاه؛ Marketplace هر دو در چارچوب مجوز؛ فروشنده تک‌انتخابی با انتخابگر مشترک §12.6.
- fact از Shipping/checkout معتبر، مجموعه روش‌های ارسال واقعاً انتخاب و تأییدشده در گروه‌های ارسال همان محدوده است، نه فهرست روش‌های ممکن، نه یک روش فرضی برای کل سبد. شناسه پایدار روش از مرجع موجود؛ تکرار یک روش در چند گروه، چند روش متفاوت محسوب نمی‌شود.
- عملگرهای موجود با معنای مجموعه‌ای زیر اعمال شوند. هیچ فیلتر اضافی ANY/ALL و هیچ rule type مستقل برای «فقط» اضافه نشود. عملگرهای عددی در این شرط کاربرد ندارند.

| عملگر | انتخاب مرجع | نتیجه برای مجموعه کامل و معتبر S |
|---|---|---|
| برابر با | دقیقاً یک روش m | S = {m}؛ فقط همان روش در محدوده استفاده شده است |
| برابر نباشد با | دقیقاً یک روش m | S != {m}؛ مجموعه دقیقاً همان تک‌روش نیست |
| شامل یکی از موارد باشد | یک یا چند روش R | اشتراک S و R ناتهی؛ وجود حتی یک روش کافی است |
| شامل هیچ‌کدام نباشد | یک یا چند روش R | اشتراک S و R تهی |

مثال S = {پست پیشتاز، پیک موتوری}: برابر با پست پیشتاز False؛ نابرابر با آن True؛ شامل پست پیشتاز True؛ شامل پیک موتوری True؛ شامل هیچ‌کدام از پست و پیک False. اگر تمام گروه‌های همان scope فقط پست پیشتاز باشند، برابر با پست پیشتاز True. ترکیب‌های دیگر با AND/OR/NOT موجود ساخته شوند، نه با کنترل اضافی.

- در صورت انتخاب‌نشدن روش ارسال، ناقص بودن facts مؤثر یا نامعلوم بودن context، Unknown/در انتظار تعیین ارسال؛ عدم انتخاب، مجموعه تهی قطعی یا اثبات شرط منفی نیست. درباره scope فاقد گروه ارسال قابل اعمال (مثلاً کالای دیجیتال)، رفتار بر اساس قرارداد مالک در طراحی اجرایی مشخص شود؛ نه احراز خودکار شرط منفی. تغییر انتخاب ارسال باعث ارزیابی مجدد quote می‌شود. تعلق مزایا به اقلام/گروه‌های واجدشرایط در تب مزایا با rule reference تعیین می‌شود؛ صدق شرط در سطح کل سبد به‌تنهایی مجوز تخصیص مزایا به همه فروشندگان یا گروه‌ها نیست.
- طرح آزمون (NOT_RUN): تک‌روش، چندروش، چند گروه با یک روش تکراری، چهار عملگر، مجموعه انتخاب تک/چند، تفاوت scope، نبود/ناقص بودن انتخاب، تغییر quote، مجوز و ترکیب AND/OR/NOT. قرارداد Shipping و allocation موجود حفظ شود.

### 12.10 COND-17 و COND-18 — روز هفته و بازه ساعت (تصمیم مالک 2026-12-03)

تاریخ شروع/پایان و اعتبار کمپین فقط در اطلاعات پایه/اعتبار کمپین تعریف می‌شود؛ در این دو شرط فیلد تاریخ، محدوده فروشنده یا فیلتر تکراری وجود ندارد. این شروط الگوی تکرارشونده زمانی داخل اعتبار کمپین‌اند.

- COND-17: روز هفته از هفت روز ثابت، با انتخاب تکی برای برابر/نابرابر و انتخاب یک یا چند روز برای شامل یکی/شامل هیچ‌کدام. محاسبه روز بر اساس زمان معتبر سیستم و timezone فروشگاه/CommerceContext، نه locale یا ساعت دستگاه مشتری. UI فارسی/انگلیسی با نام و ترتیب محلی روزها و شناسه پایدار مستقل از ترجمه.
- COND-18: فقط ساعت شروع و پایان (time of day)، بدون تاریخ. پشتیبانی از بازه معمولی و عبوری از نیمه‌شب (مثلاً 22:00–02:00). قابل ترکیب با روز هفته و سایر شرایط با AND/OR/NOT. مثال پنجشنبه و جمعه و ساعت 18:00–22:00.
- fact زمان واحد و معتبر سمت سرور (effectiveAt UTC instant و timezone معتبر فروشگاه) برای ارزیابی و اعتبار کمپین؛ simulator فقط زمان فرضی صریح در محیط آزمایش. ساعت browser یا timezone حدسی مرجع نیست. مرز شروع/پایان، شروع و پایان مساوی، DST و تعامل روز هفته با بازه عبوری از نیمه‌شب باید در قرارداد اجرایی صریح تثبیت شوند؛ تصمیم UI به معنی تأیید ضمنی نحوه انتساب ساعات بعد نیمه‌شب به روز قبل نیست.
- طرح آزمون (NOT_RUN): هفت روز و چهار عملگر، ساعت داخل/خارج بازه، عبور نیمه‌شب، مرزها و DST، ترکیب روز/ساعت، تاریخ اعتبار نامعتبر، timezone معتبر و عدم اعتماد به browser، RTL/LTR. هیچ تغییر در ماتریس پذیرش immutable فعلی.

### 12.11 COND-16 — روش پرداخت (تصمیم مالک 2026-12-03)

- فقط محدوده کل فروشگاه/پلتفرم؛ در هر دو edition بدون انتخاب فروشنده. محدوده پرداخت از checkout معتبر می‌آید.
- انتخاب روش پرداخت از مرجع موجود Payment با شناسه پایدار؛ برابر با و برابر نباشد با یک مقدار، شامل یکی از موارد و شامل هیچ‌کدام با یک یا چند مقدار. برای یک روش واقعی انتخاب‌شده، برابری/شمول معمول؛ اگر قرارداد پرداخت در آینده چند روش واقعی پشتیبانی کند، معنای مجموعه‌ای §12.9 اعمال شود، نه فرض وجود split payment.
- fact روش واقعی انتخاب‌شده مشتری از قرارداد Payment/checkout معتبر؛ نه فهرست روش‌های ممکن و نه ورودی اثبات‌نشده browser. بدون انتخاب یا fact معتبر، Unknown؛ تغییر روش موجب ارزیابی مجدد quote در طراحی اجرایی می‌شود. انتخاب روش در پیش‌نمایش صرفاً ورودی آزمایشی است.
- این تصمیم فقط طراحی شرط و UI است. گیت اجرای اقتصادی P30، مالکیت Payment، تأیید پرداخت و سازگاری checkout/requote پابرجا؛ مجوز runtime، تغییر Domain Payment، migration یا تسویه نیست.
- طرح آزمون (NOT_RUN): چهار عملگر، تک/چند انتخاب مرجع، روش انتخاب‌نشده، تغییر روش، عدم امکان scope فروشنده، روش غیرفعال یا نامعتبر، authority و گیت اجرا.

### 12.12 COND-19 — تعداد خرید کالا/وارینت و تفکیک مزایای تکرارشونده (تصمیم مالک 2026-12-03)

این شرط شمارش خرید از مجموعه مشخص کالاها یا وارینت‌ها است، نه تعداد کل اقلام سبد (COND-13)، نه انتخاب کالای هدیه. تصمیم نهایی مالک، انتخاب صریح کالا/وارینت در خود COND-19 است و بر پیشنهاد قبلی مبنی بر استنتاج خودکار مجموعه از تمام شروط قانون مقدم است.

| فیلد | قرارداد طراحی |
|---|---|
| نوع انتخاب | کالا یا وارینت |
| مرجع | یک یا چند شناسه پایدار از نوع انتخاب‌شده |
| عملگر | همان هفت عملگر عددی §12.7 |
| مقدار | تعداد خرید؛ مقدار دوم فقط برای «بین» |

- یک انتخابگر مشترک، جستجوی سمت سرور و صفحه‌بندی طبق §12.6؛ بدون بارگذاری همه کالاها، بدون هزاران tag یا GUID خام. انتخاب Product شامل وارینت‌های معتبر آن در محدوده مجاز؛ انتخاب Variant فقط همان وارینت‌ها. هر شرط یک نوع مرجع دارد، بدون ترکیب مبهم نوع‌ها در یک انتخابگر. انتخاب reward جداگانه است.
- مجموع quantity ردیف‌های خرید منطبق با مجموعه انتخاب‌شده در context مجاز محاسبه شود؛ نه تعداد شناسه یا ردیف. هر ردیف در همان شمارش یک بار لحاظ شود حتی اگر چند مسیر تطبیق داشته باشد. مثال شامپو 10 + صابون 15 + خمیردندان 12 = 37؛ شرط بین 30 و 40 برقرار است. برای الزام 10 شامپو AND 20 صابون، دو شرط COND-19 مستقل در همان قانون. قانون‌های مختلف محاسبه و شناسه مستقل دارند. هدیه‌های تخصیص‌یافته و اقلام غیرخریدی وارد شمارش نشوند؛ از quantity معتبر مالک Cart و UOM سازگار استفاده شود؛ مقادیر کسری/ناسازگار و شمول مرزها در قرارداد اجرایی تثبیت شوند.
- انتخاب صریح مجموعه برای هر predicate به معنای نادیده گرفتن سایر شروط AND/OR/NOT، CommerceContext، مالکیت Offer یا محدوده مجاز کمپین نیست. شمارش خالص و بدون حلقه وابستگی از snapshot خرید قبل از ایجاد هدیه؛ سایر شروط با همان مدل منطقی ارزیابی شوند. از truth کل rule برای تعریف دوباره ورودی شمارش خودش استفاده نشود. binding دقیق qualifying set در قواعد مرکب و مرجع شمارش برای مزایا باید پیش از اجرای واقعی صریح و قابل آزمون شود، خصوصاً اگر چند COND-19 با AND/OR وجود دارد.
- هیچ فیلد اضافه برای هدیه، نرخ پاداش یا نحوه تکرار در سازنده COND-19 قرار نگیرد.

#### تصمیم بین‌تبی — تکرار مزایا (P12؛ جزئیات تب مزایا در مرحله بعد)

- در تب شرایط دریافت، قانون با شناسه پایدار ایجاد می‌شود. نمونه: یک یا چند کالا/وارینت و شرط تعداد >=30. در تب مزایای تخفیف فقط قانون موجود انتخاب می‌شود؛ نوع مزایا «کالای هدیه»، مرجع شامپو به‌عنوان هدیه، تعداد هدیه 1.
- دو حالت کاربرد مزایا: یک‌باره (پس از احراز شرط فقط یک بار) و تکرارشونده (به ازای هر 30 واحد خرید واجدشرایط، 1 شامپو). تکرار، ویژگی benefit است و شرط جدید یا نوع مستقل موتور نیست. تعداد trigger باید به شمارش واجدشرایط دقیق و معتبر همان قانون/شرط متصل باشد؛ در صورت چند شمارش یا شاخه OR، مرجع trigger در طراحی تب مزایا تعیین و ابهام قبل از انتشار رد شود. انتخاب کالاهای محرک و هدیه مستقل باقی بماند.
- برای مثال ساده با q واحد خرید واجدشرایط، حداقل 30 و step=30، تعداد تکرار floor(q/30) است؛ پس 29→0، 30→1، 59→1، 60→2، 90→3، 100→3. این مثال بدون سقف و محدودیت اضافه است؛ سقف، stock، rounding، واحد، stacking، بودجه و allocation و رفتار بازگشت در قرارداد تب‌های بعدی و runtime تعیین می‌شوند. هیچ هدیه‌ای محرک هدیه بعدی نیست. احراز کل شرط و گیت‌های مالک پیش از تخصیص مزیت الزامی‌اند.
- طرح آزمون (NOT_RUN): Product با چند Variant، Variant دقیق، تک/چند کالا، هفت عملگر، مجموع 37، دو شرط AND برای مقادیر متفاوت، OR و NOT بدون شمارش مضاعف، عدم ورود هدایا، مقادیر 29/30/59/60/90/100، یک‌باره در برابر تکرارشونده، scope/authorization، چند شمارش مبهم، حدود UOM و داده حجیم. ماتریس immutable قبلی تغییر نکند؛ addendum پذیرش در زمان صدور تسک.

**پیشرفت تصمیم‌ها:** ۱۹ از ۱۹ — طراحی مالک تب شرایط دریافت تکمیل شد. گام بعدی بررسی تب مزایای تخفیف، با حفظ تصمیم اولیه تکرار مزایا در §12.12. جزئیات قرارداد اجرایی و گیت‌های باز از جمله Payment پابرجاست. فقط مستندات تصمیم؛ نه پذیرش کل P0، نه مجوز P1، نه تغییر کد/schema یا تأیید runtime.

### 12.13 — مقیاس انتخاب و مرجع بازار؛ تصمیم فنی معمار

[معماری مقیاس مراجع و ذخیره انتخاب‌های حجیم](PROMOTION-REFERENCE-SCALE-DECISIONS.md). فیلتر و صفحه‌بندی در SQL، بازارهای مجاز زمینه معتبر کنترل‌پلین، مجموعه مستقیم پایدار وابسته به نسخه پیش‌نویس در مقابل predicate پویا بدون گسترش شناسه‌ها. مجوز Migration برای دیتابیس‌های DEV موجود صریحاً تأیید شده؛ منع قبلی در پیش‌نویس تسک رفع شد. کد مرجع چندبازاری و اصلاحات SQL/کلاینت ثبت شده، ذخیره نسخه و مجموعه پایدار هنوز پیاده‌سازی نشده است. این سند پذیرش P0/P1 یا مجوز اجرای اقتصادی نیست.

## 13. PROMO-LANG-001 — تصمیم قطعی مالک (2026-12-10)

زبان رابط مدیریت، زبان محتوای نمایشی کمپین، بازار فروش و ارز چهار مفهوم مستقل هستند.

- رابط مدیریت تخفیف (همه تب‌ها و پیش‌نمایش): زبان جاری را از زیرساخت سراسری و Language Registry مرکزی دریافت کند؛ ترجمه عنوان‌ها، دکمه‌ها، خطاها، جهت RTL/LTR، تقویم و قالب نمایش تابع فرهنگ جاری باشد. انتخابگر مستقل فارسی/EN بالای پیش‌نمایش حذف شود. فهرست ثابت fa/en یا رجیستری موازی مجاز نیست؛ همه زبان‌های ثبت‌شده طبق سیاست منابع و fallback مشترک پشتیبانی شوند.
- محتوای قابل نمایش به مشتری: نام نمایشی کمپین، توضیحات، متن تبلیغاتی و عنوان نمایشی بسته اقتصادی در صورت وجود با کامپوننت مشترک ورود اطلاعات چندزبانه و شناسه پایدار Language Registry تعریف شوند؛ فقط فیلدهای محتوایی ترجمه‌پذیر هستند. یک کمپین/بسته با چند ترجمه، نه چند کمپین یا چند نسخه اقتصادی برای زبان‌ها. ورودی محتوای کمپین در اطلاعات پایه و عنوان نمایشی بسته در بخش تعریف بسته قرار گیرد.
- نام داخلی قانون، کد تخفیف، شروط، انتخاب مشتریان، مقدار/درصد، بودجه، تأمین مالی، محدودیت و منطق محاسباتی ترجمه‌پذیر نیستند. عنوان نمایشی گروه مشتریان، کالا و سایر مراجع از قرارداد ماژول مالک خوانده شود؛ تکثیر داده مرجع در Promotion ممنوع.
- زبان نه شرط اقتصادی جدید است و نه تعیین‌کننده بازار/ارز؛ نتیجه احراز، مبلغ، تخصیص، محدودیت و نسخه اقتصادی با تغییر زبان عوض نشود. قالب نمایش با مقدار ذخیره‌شده متفاوت است؛ شناسه‌ها و داده اقتصادی مستقل از زبان باقی بمانند.
- S11-A باید پوسته قدیمی انتخاب زبان را اصلاح کند، بدون تغییر دامنه اقتصادی و بدون بازنویسی تب‌های پذیرفته‌شده. اثبات: نبود کلید مستقل FA/EN، استفاده از context و registry واقعی، RTL/LTR و دست‌کم یک زبان ثبت‌شده خارج از فارسی/انگلیسی در صورت وجود در محیط مجاز، استفاده از ورودی چندزبانه مشترک برای محتوای نمایشی و برابری نتیجه محاسبه نمونه با تغییر زبان. اگر زبان سوم در محیط موجود نیست یا منبع ترجمه ناقص است، محدودیت با شواهد اعلام شود؛ PASS ساختگی ممنوع.
- این تصمیم مالک در طراحی قطعی است؛ ثبت سند به معنی پیاده‌سازی یا پذیرش runtime نیست. S11-A همچنان DESIGN ONLY و STOP_FOR_OWNER_DESIGN_APPROVAL است.

## 14. PROMO-BENEFIT-TARGET-001 — تصمیم قطعی مالک (2026-12-10)

### 14.1 — استقلال قوانین و محل انتخاب هدف سود

- تب جدید «کالا» ایجاد نشود. انتخاب هدف اعمال سود در خود هر مزیت در تب «مزایای تخفیف» قرار دارد؛ هر مزیت می‌تواند هدف مستقل داشته باشد.
- قوانین مستقل هستند، هر قانون با یک تب قابل انتخاب نمایش داده شود و مزایا فقط به شناسه پایدار همان قانون تعلق بگیرند. در تب مزایا، خلاصه شرایط همان قانون نمایش داده شود؛ افزودن/حذف مزیت فقط همان قانون را تغییر دهد. ایجاد یا مدیریت قانون همچنان در تب شرایط دریافت است. هیچ رابطه اجباری بین قوانین و هیچ شرط AND/OR/NOT جدید در UI شرایط ایجاد نشود. سیاست تداخل یا ترکیب اقتصادی در زمان اجرا موضوع جداگانه و هنوز نیازمند تصمیم است.
- احراز شرایط (چه زمانی سود تعلق گیرد) از هدف اعمال مزیت (سود روی چه چیزی اعمال شود) جداست. وجود شرط کالایی الزامی نیست.

### 14.2 — سه هدف اعمال مزایای درصدی و مبلغی

| هدف | رفتار و اعتبار |
|---|---|
| کالاهای منطبق با شرایط دریافت | فقط وقتی فعال باشد که شرایط **همان قانون** شامل انتخاب کالایی معتبر و قابل تعیین باشد؛ ردیف‌های منطبق همان قانون هدف هستند، نه همه اقلام سبد و نه اقلام قوانین دیگر. |
| کل سبد خرید / کل کالاهای فروشنده در سبد خرید | دامنه واقعی از مالک و scope مجاز کمپین تعیین می‌شود، نه ورودی دلخواه مرورگر. |
| کالاهای انتخابی مستقل | انتخاب هدف جدا از شرط محرک، در خود مزیت؛ با انتخابگرهای مشترک مجاز و رعایت scope. |

- شرط انتخاب Product، Variant، Brand، Category، Offer یا تعداد خرید کالاهای مشخص می‌تواند مجموعه ردیف‌های منطبق را تعیین کند. شرط صرفاً مبلغ/وزن/تعداد اقلام سبد، اولین خرید یا سایر شروط غیرکالایی، به‌تنهایی هدف کالایی تولید نمی‌کند. قابلیت تعیین مجموعه معتبر معیار فعال‌سازی است؛ انتخاب ناقص یا مبهم نباید به کل سبد تبدیل شود. جزئیات حالت‌های منفی، چند predicate کالایی، و مرجع شمارش تکرار باید با قرارداد اجرایی و تصمیم‌های قبلی همان Offer سازگار و در طراحی بعدی مشخص شوند؛ حدس خاموش ممنوع.
- در فقدان شرط کالایی معتبر، گزینه منطبق غیرفعال و علت نمایش داده شود. اگر تغییر شرایط یک هدف ذخیره‌شده را نامعتبر کرد، به‌عنوان تنظیم ناقص نشان داده شود؛ تغییر خودکار هدف به کل سبد مجاز نیست. این رفتار حفاظتی طراحی معمار برای جلوگیری از گسترش ناخواسته تخفیف است.
- هدف مستقل می‌تواند به کالایی غیر از محرک اشاره کند (خرید تلویزیون سامسونگ → ۲۰٪ تخفیف ساندبار ال‌جی)، اما صرفاً در محدوده مالکیت مجاز. انتخابگرهای مشترک و cardinality قبلی حفظ شوند.

### 14.3 — عنوان و دامنه کل سبد بر اساس مالک

| زمینه | عنوان UI | دامنه |
|---|---|---|
| Marketplace — کمپین پلتفرم | کل سبد خرید | اقلام مجاز سبد در scope کمپین |
| Marketplace — کمپین فروشنده | کل کالاهای فروشنده در سبد خرید | فقط اقلام فروشنده مالک کمپین؛ بدون اعمال به اقلام فروشنده دیگر |
| SingleStore | کل سبد خرید | سبد همان فروشگاه/tenant در scope مجاز |

نمونه: سبد با ۳ میلیون برای فروشنده A و ۲ میلیون برای B. با مزیت ۱۰٪ و بدون سقف یا محدودیت دیگر، پلتفرم ۵۰۰ هزار، A فقط ۳۰۰ هزار و B فقط ۲۰۰ هزار تخفیف می‌دهد. ارقام نمونه در یک ارز ثابت و سازگارند؛ هیچ فرض تبدیل ریال/تومان وجود ندارد. احراز شرط سبد و هدف اعمال تخفیف دو مفهوم جدا هستند؛ سیاست دقیق دامنه facts شرط طبق تصمیم قبلی هر شرط حفظ می‌شود.

### 14.4 — آزمون و محدوده

- پیش‌نمایش: سه تب قانون مستقل (شرط برند + مبلغ سبد؛ اولین خرید + مبلغ سبد؛ تعداد اقلام سبد)، فقط اولی گزینه کالای منطبق فعال داشته باشد؛ تغییر تب، مزایای قانون دیگر را تغییر ندهد. هدف مستقل و عناوین scope در هر دو Edition نمایش داده شوند.
- آزمون اجرایی بعدی: شناسه‌های stable قانون/مزیت و ردیف؛ محاسبه صحیح scope فروشنده/پلتفرم؛ منع نشت بین فروشندگان و tenant؛ عدم گسترش هدف نامعتبر، عدم تخفیف تکراری ردیف در همان مزیت به علت چند مسیر انطباق؛ شروط غیرکالایی فقط احراز صلاحیت؛ هدف مستقل متفاوت از محرک.
- تصمیم فعلی برای هدف مزایای درصدی/مبلغی قطعی است. جزئیات واحد محاسبه مبلغی، هدایا، بسته‌ها، تکرار و سیاست ترکیب جداگانه بررسی می‌شوند. ثبت تصمیم طراحی به معنی مجوز اجرای اقتصادی یا پذیرش runtime نیست.

## 15. PROMO-BENEFIT-PRICE-001 — تصمیم مالک درباره سود درصدی و مبلغی (2026-12-10)

- هر مزیت درصدی یا مبلغی متعلق به همان قانون مستقل است و یکی از سه هدف مصوب §14 را انتخاب می‌کند. درصد تخفیف تنها مقدار درصد و هدف را نیاز دارد؛ مبنای اضافی واحد/ردیف برای درصد نمایش داده نشود. سقف مبلغ دریافت در تب محدودیت‌ها قرار دارد؛ نحوه ترکیب با سایر مزایا تابع تصمیم مستقل ترکیب است.
- سود مبلغی دقیقاً دو مبنای اعمال دارد: «به ازای هر واحد کالا» و «یک مبلغ ثابت روی مجموع کالاهای هدف». حالت به ازای هر ردیف سبد حذف شود/عرضه نشود، زیرا تفکیک یا ادغام ردیف‌ها نباید سود اقتصادی را تغییر دهد.
- مثال یک‌باره، بدون سقف یا سایر مزایا و با قیمت کافی: ۱۰ شامپو + ۵ صابون واجد هدف، مبلغ ۲۰ هزار در ارز کمپین؛ حالت واحد = ۳۰۰ هزار و حالت مجموع = ۲۰ هزار. تغییر چینش ردیف‌ها بدون تغییر مقدار واجدشرایط و سایر facts مرتبط نباید نتیجه همین مزیت را تغییر دهد. مبلغ ثابت مجموع یک بار در هر اجرای مزیت است؛ تکرار مستقل §12.12 در صورت تعریف معتبر بعداً اعمال می‌شود، نه تکرار به تعداد ردیف.
- الزامات اجرایی (نه تصمیم تجاری جدید): مبلغ با ارز معتبر کمپین و دقت مرجع پول، درصد معتبر و غیرمنفی، عدم قیمت منفی، تخصیص قطعی مبلغ به اقلام هدف و منع شمارش دوباره یک واحد. جزئیات UOM کسری/تبدیل، گردکردن، تخصیص و مرجوعی، تکرار و ترکیب در قراردادهای مربوطه تثبیت شوند؛ نتیجه با تفکیک ردیف‌ها نباید به دلیل خطای گردکردن یا شمارش تغییر کند. هیچ فرض تبدیل تومان/ریال یا FX ضمنی مجاز نیست.
- پیش‌نمایش هر دو نوع مزیت با فیلدهای ساده، خلاصه و اعتبارسنجی؛ آزمون درصد روی هر سه هدف و مبلغ واحد/مجموع، حالت ردیف غایب، تفکیک ردیف بدون تغییر اقتصادی در نمونه، هدف نامعتبر طبق §14، و عدم انتقال سقف به تب مزایا. فقط تصمیم طراحی؛ اجرای اقتصادی و پذیرش runtime همچنان gated.

## 16. PROMO-BENEFIT-SETPRICE-001 — تصمیم قطعی مالک درباره قیمت ویژه و بسته اقتصادی (2026-12-10)

### 16.1 — قیمت ویژه هر واحد
- خانواده سوم مزایا (SetPrice) دو حالت دارد: «قیمت ویژه هر واحد کالا» و «قیمت ویژه بسته اقتصادی». هر دو متعلق به قانون مستقل و همان موتور ترکیبی هستند؛ حالت فروش اقتصادی و GiftBundle از نظر رفتار مالی جدا هستند، ولی تعریف ترکیب بسته با کالای بسته کاتالوگ مشترک است (طبق §18).
- **اصلاح مصوب مالک (PROMO-BENEFIT-SETPRICE-SAFETY-001):** حالت واحد فقط با انتخاب مستقیم OfferId مجاز است؛ سه هدف عمومی §14 صرفاً برای درصدی/مبلغی باقی می‌مانند. قیمت ویژه هر Offer مستقل و در ارز کمپین تعریف می‌شود. قیمت ویژه بالاتر از قیمت فعلی معتبر کالا اعمال نشود و هرگز افزایش قیمت ایجاد نکند. تعداد واجدشرایط و سقف طبق تنظیمات مصوب اعمال شوند؛ سقف در تب محدودیت‌ها. نمونه قیمت عادی ۱۰۰ هزار، قیمت ویژه ۸۰ هزار، سود ۲۰ هزار به ازای هر واحد (یک ارز، بدون سایر مزایا).
- هدف نامعتبر یا انتخاب ناقص به کل سبد گسترش داده نشود. قیمت مرجع از مالک معتبر Pricing/Offer، نه مرورگر.

### 16.2 — قیمت ویژه بسته اقتصادی
- دو نوع بسته مورد تأیید مالک هستند: «بسته ثابت» با همه اجزای الزامی و تعداد مشخص هر جزء؛ «بسته انتخابی» با انتخاب تعداد مشخصی از مجموعه کالاهای مجاز (مثال انتخاب ۳ کالا از ۴ کالای مجاز). ترکیب اجزا، تعداد و UOM در تعریف مشترک بسته طبق §18 تعیین می‌شود؛ مزیت فقط بسته مشخص و قیمت کل در ارز کمپین را انتخاب می‌کند. هویت Offerهای اجزا صریح و معتبر است.
- مثال ثابت: ۱ شامپو به قیمت ۱۰۰ هزار، ۲ صابون هر کدام ۵۰ هزار، ۱ خمیردندان ۸۰ هزار؛ مجموع عادی ۲۸۰ هزار، قیمت ویژه بسته ۱۸۰ هزار، سود ۱۰۰ هزار. مثال انتخابی: شامپو، صابون، خمیردندان، مسواک؛ هر ۳ کالای مجاز طبق سیاست انتخاب.
- بسته ناقص مشمول قیمت ویژه بسته نیست. خرید چند بسته کامل در حالت تکرارشونده مجاز است؛ در حالت یک‌باره فقط یک بسته واجد هدف قیمت ویژه دارد. اقلام اضافه بر تعداد بسته، از همین مزیت بسته سود نمی‌گیرند. قیمت ویژه بالاتر از ارزش عادی همان بسته نباید قیمت را افزایش دهد. هیچ واحد کالا در همان مزیت برای دو بسته مصرف نشود؛ نحوه تداخل با سایر مزایا در سیاست ترکیب جداگانه تعیین می‌شود.
- نمایش نام بسته برای مشتری تابع §13 است. سهم و سقف در تب‌های تأمین مالی/محدودیت‌ها قرار دارند. موجودی و قیمت از قرارداد ماژول مالک؛ هیچ SKU مصنوعی توسط Promotion، موتور دوم، یا محاسبه مالی نهایی در UI. SKU واقعی بسته از مالک کاتالوگ/Offer طبق §18.
- سیاست دقیق choose-N (تعداد انواع متمایز یا واحدها، امکان تکرار یک نوع، تعداد لازم در انتخاب، ترتیب انتخاب بسته‌های همپوشان)، UOM کسری/تبدیل، اولویت انتخاب وقتی چند ترکیب ممکن است، تداخل چند مزیت، موجودی ناقص، تخصیص و گردکردن و مرجوعی هنوز نیازمند تصمیم اجرایی/تجاری مستقل هستند؛ پیش‌نمایش این ابهام‌ها را اعلام کند، نه اینکه به‌عنوان سیاست قطعی حدس بزند.

### 16.3 — پذیرش طراحی
- دو حالت قیمت ویژه با انتخاب مستقیم Offer و هر دو نوع بسته قابل مشاهده و قابل تنظیم، بدون تب جدید؛ نمونه واحد، نمونه بسته ثابت، نمونه انتخابی ۳ از ۴، ناقص/کامل، تکرار دو بسته، اقلام اضافه، عدم افزایش قیمت و رعایت دامنه مالک در پیش‌نمایش اثبات شوند. حالت‌های وابسته به سیاست باز فقط نمونه با فرض صریح یا NOT_RUN هستند.
- تصمیم مالک فقط طراحی این خانواده مزیت است؛ هنوز تأیید runtime، محاسبات مالی، انتشار، تغییر schema یا اتصال سبد صادر نشده است.
 
### 16.4 — PROMO-BENEFIT-SETPRICE-SAFETY-001 — اصلاح قطعی مالک (2026-12-10)

- قیمت ویژه واحد فقط روی Offerهای صریحاً انتخاب‌شده با قیمت ویژه مستقل برای هر Offer (نه یک قیمت مشترک تحمیل‌شده بر مجموعه پویا) قابل تعریف است. گزینه «کالاهای منطبق با شرایط دریافت»، «کل سبد»، و هدف مبتنی بر Product/Variant/Brand/Category یا predicate پویا در این خانواده ممنوع است. شرط دریافت همچنان می‌تواند برند یا سایر شروط مجاز باشد، ولی فقط احراز صلاحیت می‌کند و مجموعه هدف قیمت ویژه را گسترش نمی‌دهد. فیلتر جستجو برای یافتن Offer مجاز است؛ نتیجه باید به انتخاب صریح Offerهای مشخص تبدیل شود، نه membership پویا.
- بسته اقتصادی ثابت و انتخابی نیز فقط از OfferIdهای مستقیم و ثابت تشکیل می‌شوند؛ قیمت کل بسته حفظ شود و الزام قیمت مستقل هر Offer مخصوص حالت قیمت ویژه واحد است. Offer جدید منطبق با برند/دسته خودکار وارد بسته یا قیمت ویژه نشود. تغییر مجموعه نیازمند ویرایش صریح و انتشار معتبر نسخه جدید است.
- رابط قیمت واحد برای هر Offer قیمت فعلی معتبر، قیمت ویژه مستقل، درصد کاهش و وضعیت اعتبار را نمایش دهد؛ برای بسته، جمع قیمت معتبر اجزا، قیمت کل ویژه و کاهش را نمایش دهد. قبل از انتشار، تخفیف غیرمتعارف مطابق سیاست مالی مصوب باید مانع انتشار شود. آستانه عددی/مکانیزم مجوز هنوز تصویب نشده؛ نباید عددی حدس زده یا کنترل را با هشدار صرف جایگزین کرد. اعتبارسنجی مجدد مالکیت، قیمت، ارز، UOM، نسخه و قابلیت عرضه در انتشار و خرید از قراردادهای مالک انجام شود؛ تغییرات قیمت که سیاست ریسک را نقض می‌کنند نباید به اعمال ناایمن منتهی شوند. کنترل صرفاً UI کافی نیست.
- هدف غیرمجاز در draft قدیمی به‌عنوان ناقص/نامعتبر نشان داده شود و برای انتشار رد شود؛ هیچ تبدیل خاموش به کل سبد یا انتخاب انبوه خودکار انجام نشود. انتخابگر مشترک صفحه‌بندی ۲۰ و عملیات صریح حداکثر ۲۰۰ طبق استانداردهای جاری حفظ شود؛ هیچ بارگیری همه Offerها در مرورگر.
- مثال امنیتی: شرط برند سامسونگ و قیمت ویژه ۸۰۰۰ نمی‌تواند گوشی/تلویزیون یا سایر Offerهای آن برند را به‌طور خودکار مشمول کند. فقط Offer مشخص با قیمت ویژه مستقل، پس از گیت مالی و احراز scope، واجد این سود است. آزمون‌های منفی انتشار و runtime برای اهداف broad/dynamic، Offer خارج از مالکیت، Offer جدید منطبق، و قیمت تغییرکرده/غیرمتعارف الزامی‌اند.
- این اصلاح بر هر متن قبلی درباره سه هدف عمومی برای SetPrice مقدم است؛ سیاست هدف درصدی و مبلغی تغییر نمی‌کند. فعلاً تصمیم طراحی است و هیچ ادعای اجرای کنترل مالی یا پذیرش runtime ندارد.

## 17. PROMO-BENEFIT-GIFT-001 — تصمیم قطعی مالک: حذف حالت هدیه کالای مشابه (2026-12-10)

- گزینه «هدیه از همان کالای خریداری‌شده» و هر حالت هدیه مشابه خودکار از تب مزایا حذف شود. این تصمیم بر مدل پیش‌نمایش قدیمی same و هر تعریف متعارض P08 مقدم است؛ شناسه تاریخی P08 حذف یا renumber نشود. گزارش پذیرش P08 باید اصلاح تصمیم را منعکس کند، نه اینکه قابلیت حذف‌شده را PASS اعلام کند.
- خانواده GiftProduct حفظ شود: هدف هدیه فقط یک OfferId مشخص، صریحاً انتخاب‌شده و مجاز در scope مالک کمپین باشد. انتخاب محصول/وارینت/برند/دسته به صورت هدف پویا، ارث‌بری از اقلام منطبق، انتخاب ارزان‌ترین/گران‌ترین کالای خریداری‌شده و انتخاب خودکار Offer از خرید ممنوع است. فیلتر مرجع برای جستجو مجاز است ولی هدف ذخیره‌شده یک Offer صریح است. اگر مدیر بخواهد هدیه‌ای از همان نوع کالای خریداری‌شده تعریف کند، هیچ حالت خودکار خاصی وجود ندارد؛ صرفاً انتخاب صریح Offer تحت کنترل یکسان، نه استنتاج از خرید. این تفسیر فنی حذف حالت مشابه است، نه مجوز یک قابلیت جدید.
- شروط دریافت مستقل از انتخاب هدیه هستند. قانون می‌تواند شرط کالایی یا صرفاً شرط غیرکالایی داشته باشد؛ مثلاً خرید ۳۰ شامپو و هدیه Offer مشخص صابون، یا مبلغ سبد و هدیه Offer مشخص مسواک. مثال ریسک: خرید ۹ کابل و یک تلویزیون با شرط برند سامسونگ، هیچ‌گاه به‌خودی‌خود تلویزیون هدیه تولید نمی‌کند.
- هدف قدیمی same یا نامعین در پیش‌نویس به‌صورت نامعتبر نمایش داده شود و نیازمند انتخاب صریح باشد؛ هیچ تبدیل خودکار به Offer خریداری‌شده، اولین Offer، یا هدیه دیگر انجام نشود. انتشار/اجرای آینده باید هدف نامعتبر را رد کند.
- تعداد، تکرار، مرجع شمارش خرید واجدشرایط، موجودی و رزرو، سقف هدیه، هزینه و تأمین مالی، و رفتار لغو/مرجوعی از مباحث جداگانه‌اند؛ حذف same به معنی تأیید همه این سیاست‌ها نیست. تصمیم قبلی §12.12 درباره یک‌باره/تکرار و عدم ورود هدایا در شمارش خرید حفظ شود. GiftBundle و GiftChoice در این تصمیم تغییر نمی‌کنند.
- پیش‌نمایش S11-A: نبود گزینه مشابه خودکار، انتخاب یک Offer مشخص با انتخابگر مشترک و محدوده مالک، امکان تعریف هدیه با شروط کالایی/غیرکالایی، نامعتبر بودن draft قدیمی same و عدم گسترش ناخواسته هدف. اجرای اقتصادی، تغییر schema، انتشار و پذیرش runtime همچنان gated.


### 17.1 — PROMO-ITEM-PICKER-001 — تصمیم مالک درباره انتخاب کالا در UI (2026-12-10)

- در UI از عنوان کسب‌وکاری «انتخاب کالای هدیه»، «انتخاب کالای بسته» یا «انتخاب کالا برای قیمت ویژه» استفاده شود؛ اصطلاح فنی Offer به مدیر تحمیل نشود. انتخاب کالا، وارینت و در صورت نیاز فروشنده تأمین‌کننده به OfferId صریح و معتبر در پشت صحنه منتهی شود. هیچ هدف اقتصادی پویا یا استنتاج از اقلام خرید مجاز نیست.
- SingleStore: کالا/وارینت در محدوده فروشگاه؛ Marketplace کمپین فروشنده: کالا/وارینت همان فروشنده؛ Marketplace کمپین پلتفرم: کالا/وارینت و فروشنده تأمین‌کننده مجاز. اگر فقط یک گزینه معتبر برای وارینت یا عرضه وجود دارد، انتخابگر اضافی نیاز نیست؛ هویت دقیق عرضه همچنان تثبیت و اعتبارسنجی شود. انتخاب‌های متعدد یا نامعین نیاز به انتخاب صریح دارند. هیچ انتخاب ارزان‌ترین/اولین فروشنده به صورت ضمنی مجاز نیست.
- الگو برای GiftProduct، اجزای GiftBundle، بسته اقتصادی پرداختی و SetPrice واحد مشترک است؛ ضوابط مالی و منع same/dynamic طبق §16–17 محفوظ. انتخابگرهای مشترک، scope و cardinality موجود حفظ شوند.
- این بند درباره UX و هویت مرجع است؛ تصمیم بعدی مالک درباره بسته مشترک در §18 ثبت شده است.

## 18. CATALOG-COMPOSITE-001 — بسته کالایی مشترک و تفکیک ماهیت از ساختار (تصمیم مالک، 2026-12-10)

### 18.1 — مدل ساده و مستقل از نوع تحویل
- دو محور مستقل: ماهیت (کالای فیزیکی، کالای دیجیتال، خدمت) و ساختار (ساده، بسته). بسته نوع چهارم کالا نیست. کالای دانلودی مانند PDF، فیلم یا نرم‌افزار خدمت تلقی نشود؛ تحویل آن دانلود یا اعطای دسترسی است. خدمت از مسیر اجرای خدمت و کالای فیزیکی از مسیر موجودی/ارسال تحویل می‌شود.
- CatalogProductKind فعلی PhysicalGood=0 و Service=1 است؛ شناسه‌های موجود حفظ شوند. نام/مقدار enum جدید، schema، migration و backfill در طراحی قرارداد مالک تثبیت شوند. کالاهای فعلی بدون تغییر رفتار، ساختار ساده داشته باشند. نام چندزبانه، تصاویر، دسته‌بندی، وضعیت و انتشار از زیرساخت موجود.
- در همان فرم کالا و خدمات، انتخاب ماهیت و ساختار و در حالت بسته بخش اجزا (کالا/وارینت و تعداد/UOM) اضافه شود؛ نه ماژول جدید، نه منوی مستقل، نه مدل تکراری در کمپین. تعریف ترکیب دارای شناسه و نسخه پایدار؛ عرضه/فروشنده و قیمت در Offer/Pricing، موجودی و رزرو در Inventory، تحویل/حقوق دسترسی دیجیتال یا خدمت در مالک واقعی مربوطه. انتخاب فروشنده و نگاشت دقیق اجزا به Offer معتبر در محدوده مالک؛ Catalog مالک قیمت یا موجودی نیست.

### 18.2 — یک تعریف، سه کاربرد
- همان بسته کاتالوگ با عرضه معتبر و قیمت عادی به فروش برسد؛ SetPrice قیمت اقتصادی را بر بسته مشخص اعمال کند؛ GiftBundle همان بسته مشخص را رایگان اعطا کند. درصدی و مبلغی نیز طبق قواعد عمومی می‌توانند بسته عرضه‌شده را هدف قرار دهند. ترکیب، نام و نسخه از مرجع مالک خوانده شوند؛ کمپین اجزا را دوباره تعریف نکند و SKU مستقل مصنوعی ایجاد نکند.
- هدف مزیت بسته فقط هویت صریح بسته/عرضه و نسخه معتبر آن است؛ برای قیمت اقتصادی مبلغ ویژه و برای هدیه تعداد بسته/سیاست تکرار تعریف شود. اجزای بسته فقط از ترکیب منتشرشده و نگاشت معتبر مالک به دست آیند. تغییر ترکیب نباید محتوای سفارش قبلی یا نسخه معتبر کمپین را عوض کند؛ هیچ جایگزینی خاموش با نسخه جدید، کالای دیگر یا فروشنده دیگر.
- تمایز مالی فروش عادی، فروش اقتصادی و هدیه حفظ شود؛ یک تعریف مشترک به معنی یکی شدن pricing/funding/redemption نیست. قیود امنیتی §16.4 و §17 همچنان پابرجا؛ این بند بر تعریف مجدد اجزای بسته در خود مزیت در نسخه‌های قدیمی سند/تسک مقدم است. P10 و P14 حفظ شوند و به همان بسته مشترک ارجاع دهند.

### 18.3 — محدوده حداقلی و کارآمد
- اول بسته ثابت، یک فروشنده برای کل عرضه و اجزا، بدون بسته تو در تو و بدون انبار مستقل برای بسته مجازی. انتخابی choose-N قبلاً تصویب شده و حذف نمی‌شود، اما بعد از بسته ثابت اجرا شود؛ بسته با اجزای چند فروشنده یا روش تحویل متفاوت فعلاً در محدوده پیاده‌سازی اولیه نیست. بسته هم‌ماهیت دیجیتال/خدمت در مدل قابل بیان است؛ اجرای واقعی تنها پس از اثبات قرارداد مالک تحویل/دسترسی/خدمت، نه شبیه‌سازی ارسال فیزیکی. ترکیب ماهیت‌های مختلف در آینده با تحویل بر اساس هر جزء و تصمیم مدل سرپرست بسته؛ فعلاً رد شود.
- بسته فیزیکی مجازی از موجودی اجزا تشکیل می‌شود؛ برای نمونه ۱ شامپو با موجودی ۱۰۰، ۲ صابون با موجودی ۶۰، ۱ خمیردندان با موجودی ۸۰، حداکثر ۳۰ بسته قابل تشکیل. موجودی مؤثر باید رزروهای جاری، scope و UOM معتبر را لحاظ کند. رزرو تمام اجزا به شکل همه یا هیچ، جلوگیری از oversell در فروش مستقل اجزا و بسته، آزادسازی/مصرف idempotent و جبران خطا الزامی. نه رزرو ناقص به عنوان بسته موفق، نه کسر دوباره موجودی سرپرست و اجزا. برای دیجیتال/خدمت قواعد دسترسی/ظرفیت مالک اعمال شود، نه موجودی فیزیکی فرضی.
- سبد خرید بسته و اجزای آن را قابل فهم نمایش دهد؛ سفارش snapshot نسخه و اقلام، قیمت/تخصیص، فروشنده و تحویل هر جزء را حفظ کند. سیاست مالیات/مرجوعی/لغو/تخصیص و UOM در قرارداد مرحله مربوطه بسته شود. GiftBundle ناقص به عنوان بسته کامل تحویل نشود؛ سیاست حذف/جایگزینی/اعلان در صورت عدم موجودی هنوز نیازمند تصمیم است.

### 18.4 — گیت تحویل
- S11-A فقط UX و قرارداد پیشنهادی انتخاب بسته مشترک؛ از fixture صریح و وابستگی غیرفعال استفاده شود تا مالک واقعی آماده باشد. هیچ تب جدید تعریف اجزا داخل کمپین، هیچ fake success. S11 پیش از freeze قرارداد نیازمند هماهنگی Catalog/Offer/Pricing/Inventory/Cart/Order است؛ زیرساخت بسته ثابت قبل از فعال‌سازی S13/S15، proof واقعی رزرو و سفارش قبل از انتشار. choose-N، دیجیتال/خدمت و ترکیبی به تفکیک گیت/شواهد ثبت شوند.
- پذیرش: یک نسخه بسته در هر سه مسیر، تغییر نسخه بدون تغییر سوابق، عدم گسترش خودکار، کنترل فروشنده، ظرفیت ۳۰ بسته، رقابت خرید جزء/بسته و rollback، عدم رزرو ناقص، منع nesting/multi-seller/mixed fulfilment در محدوده اولیه. عدم ادعای فعال بودن دیجیتال/خدمت پیش از قرارداد واقعی. این تصمیم معماری و برنامه است، نه پیاده‌سازی یا تأیید runtime.


## 19. PROMO-BENEFIT-GIFTCHOICE-001 — هدیه انتخابی مشتری (تصمیم مالک، 2026-12-10)

- اصل طراحی: ساده‌سازی و بیشترین کاربرد با استفاده مجدد از انتخابگر کالا، بسته مشترک، موجودی/رزرو و همان موتور مزایا؛ بدون موتور یا ماژول مستقل، بدون تنظیمات اضافی غیرضروری.
- مدیر فهرست صریح گزینه‌های هدیه را از کالاهای ساده یا بسته‌های کالایی موجود (طبق §18) تعیین می‌کند؛ هر گزینه شامل هویت دقیق عرضه مجاز (OfferId)، نسخه معتبر بسته در صورت نیاز، و تعداد ثابت هدیه در آن گزینه است. UI عنوان «انتخاب کالا یا بسته هدیه» دارد؛ کالا/وارینت و فروشنده در صورت نیاز طبق §17.1 تعیین می‌شوند. فیلتر جستجو مجاز، عضویت پویا بر اساس برند/دسته/خرید یا انتخاب ضمنی فروشنده ممنوع. تعریف ترکیب بسته در کمپین تکرار نشود.
- مدیر تعداد گزینه‌هایی را که مشتری می‌تواند انتخاب کند مشخص می‌کند (مثلاً ۲ از ۵). در هر نوبت دریافت، هر گزینه حداکثر یک بار انتخاب شود؛ گزینه‌ها باید از نظر هویت کالایی/وارینت (برای بسته هویت بسته و وارینت آن) متمایز باشند، نه فقط OfferId. دو عرضه متفاوت همان وارینت نباید اجازه دور زدن محدودیت تنوع بدهند. اگر دو واحد از یک کالا هدیه مورد نظر است، مدیر تعداد ثابت همان گزینه را ۲ تعیین می‌کند یا بسته موجود را انتخاب می‌کند. انتخاب گزینه‌های مختلف با اجزای همپوشان بسته به خودی خود ممنوع نیست؛ رزرو اجزا باید مجموع مصرف را لحاظ کند.
- پس از احراز شروط، مشتری شخصاً گزینه‌های مجاز و در دسترس را انتخاب می‌کند؛ گزینه ناموجود غیرفعال، تغییر انتخاب تا پیش از نهایی شدن سفارش ممکن، بدون انتخاب/جایگزینی خودکار. سرور صلاحیت، تعداد گزینه‌ها، تمایز، Offer/seller/tenant/market، نسخه و موجودی/رزرو را مجدداً اعتبارسنجی کند؛ انتخاب مرورگر حقیقت اقتصادی نیست. هدایای اعطاشده محرک دریافت مجدد نیستند. سقف و تأمین مالی از تب‌های موجود.
- یک‌باره/تکرارشونده از مدل مشترک استفاده کند؛ سیاست دقیق تکرار و انتخاب در چند نوبت، کمبود گزینه‌های کافی، صرف‌نظر از هدیه، تغییر انتخاب هنگام checkout، رزرو/مرجوعی و تأمین مالی در مراحل مربوطه تثبیت شود؛ بدون حدس پیش‌فرض اقتصادی. هیچ تعهد اجرایی دیجیتال/خدمت یا بسته انتخابی قبل از گیت‌های §18.
- پذیرش طراحی: انتخاب ۱ از ۱۰ کالا، ۱ از ۳ بسته، ۲ از ۵ گزینه مختلط کالا و بسته؛ انتخاب تکراری یک گزینه و دو Offer همان وارینت مردود؛ تعداد ۲ ثابت در یک گزینه معتبر؛ ناموجود غیرقابل انتخاب، تغییر انتخاب ممکن، عدم جایگزینی خودکار، رعایت دامنه مالک. S11-A فقط نمونه طراحی؛ انتشار و اجرای واقعی هنوز gated.


## 20. PROMO-BENEFIT-SHIPPING-001 — تخفیف هزینه ارسال (تصمیم مالک، 2026-12-10)

- سه گزینه ساده در UI: «ارسال رایگان»، «تخفیف درصدی هزینه ارسال» و «تخفیف مبلغی هزینه ارسال». ارسال رایگان همان ShippingDiscount با نرخ ۱۰۰٪ است؛ موتور یا نوع اقتصادی جدا ایجاد نشود. درصد معتبر تا ۱۰۰٪ و مبلغ معتبر غیرمنفی با ارز کمپین؛ تخفیف هرگز از هزینه ارسال مشمول بیشتر یا هزینه نهایی منفی نشود.
- هدف مزیت فقط هزینه ارسال است، نه کالا یا بسته کالایی. مدیر «همه روش‌های ارسال مجاز» یا «روش‌های ارسال انتخابی» را تعیین می‌کند. انتخاب روش از مرجع مشترک Shipping و در scope معتبر؛ شرط کالا/برند/سبد/اولین خرید یا روش ارسال صرفاً احراز صلاحیت است و به خودی خود دامنه تخصیص مزیت را گسترش نمی‌دهد. شرط COND-15 و هدف روش ارسال مزیت مستقل باقی بمانند. انتخابگر موجود و استاندارد cardinality رعایت شود.
- SingleStore: هزینه ارسال مجاز همان فروشگاه؛ Marketplace پلتفرم: گروه‌های ارسال مشمول در محدوده مجاز پلتفرم؛ Marketplace فروشنده: فقط هزینه ارسال متعلق به همان فروشنده. هزینه مشترک یا تلفیقی بدون انتساب معتبر مالک نباید به طور ضمنی به فروشنده نسبت داده شود؛ تفکیک و سهم مجاز از قرارداد معتبر Shipping. برای مثال مستقل با هزینه A=۸۰ هزار، B=۱۲۰ هزار، C=۱۰۰ هزار در یک ارز: ارسال رایگان پلتفرم با همه گروه‌های مشمول، هزینه نهایی صفر؛ ارسال رایگان فروشنده A، هزینه نهایی ۲۲۰ هزار.
- نرخ، هزینه و گروه ارسال منتخب و معتبر از Shipping/Checkout دریافت شوند؛ Promotion صرفاً adjustment و allocation را محاسبه کند. تغییر روش/گروه/quote موجب ارزیابی مجدد؛ نبود انتخاب یا fact معتبر موجب انتظار/Unknown و عدم اعطای تخفیف قطعی، نه فرض هزینه صفر یا ارسال رایگان. سفارش بدون هزینه ارسال مشمول، تخفیف ارسال مثبت دریافت نکند. سقف در تب محدودیت‌ها و سهم تأمین مالی در تب تأمین مالی؛ هیچ کنترل مالی جداگانه در این مزیت ایجاد نشود.
- جزئیات قرارداد مبلغ ثابت در چند گروه (مبلغ کل یا به‌ازای گروه)، مبنای مالیاتی و اقلام هزینه مجاز، انتساب ارسال تلفیقی، ترتیب ترکیب مزایا، گردکردن/تخصیص و مرجوعی هنوز در مراحل مالک مربوطه تثبیت شوند؛ پیش‌نمایش یک گروه نمونه مجاز است و نباید به عنوان تصمیم چندگروهی یا proof اجرایی تلقی شود.
- پذیرش طراحی: سه گزینه، ارسال رایگان معادل ۱۰۰٪، نمونه ۸۰ هزار با ۵۰٪ → ۴۰ هزار هزینه نهایی، مبلغ ۳۰ هزار → ۵۰ هزار هزینه نهایی، سقف طبیعی صفر، همه/روش‌های انتخابی، تغییر روش و اختلاف scope نمونه A/B/C؛ عدم انتخاب هدف کالا و عدم نشت به فروشنده دیگر. اجرای واقعی پس از قرارداد مالک و proof، نه در S11-A.


## 21. PROMO-BENEFIT-CASHBACK-001 — اعتبار خرید بعدی (تصمیم مالک، 2026-12-10)

- Cashback دو حالت ساده دارد: درصدی و مبلغی؛ نتیجه اعتبار خرید در کیف پول مشترک مشتری در سطح پلتفرم است، نه واریز بانکی، نه تخفیف پرداخت سفارش جاری و نه کیف پول مستقل هر فروشنده. مصرف اعتبار در خریدهای بعدی از فروشندگان مجاز در scope معتبر؛ عدم اختلاط tenant/market/currency بدون قرارداد مصوب. Wallet مالک ثبت، وضعیت، آزادسازی، مصرف و برگشت اعتبار است؛ Promotion تنها تعهد/دستور معتبر و attribution را صادر می‌کند؛ بدون دفتر مالی موازی.
- هدف محاسبه مطابق §14: کالاهای منطبق با شروط کالایی معتبر، کل کالاهای سبد در scope مجاز، یا کالاهای انتخابی مستقل؛ شرط دریافت و هدف جدا هستند، عدم گسترش هدف ناقص و عدم نشت میان فروشندگان. Cashback فروشنده فقط از مبنای کالاهای مجاز همان فروشنده محاسبه شود، نه سایر فروشندگان؛ امکان مصرف بعدی نزد فروشنده مجاز دیگر به معنای گسترش مبنای اعطا نیست.
- مبنای درصدی مبلغ خالص کالاهای مشمول بعد از تخفیف‌های مستقیم معتبر، بدون مالیات، ارسال و ارزش اقلام هدیه، پیش از اعطای Cashback؛ عدم خودارجاعی و عدم کاهش دوباره payable. نمونه یک ارز: ۵ میلیون مبلغ اولیه، ۱ میلیون تخفیف مستقیم، ۴ میلیون خالص کالا، ۱۰٪ معادل ۴۰۰ هزار اعتبار آینده. مبلغ ثابت و درصد با ارز/دقت مرجع و سقف‌های معتبر؛ مبنای دقیق تکرار/اعطای مبلغ ثابت، نحوه احتساب مصرف اعتبار قبلی و موارد صفر/سقف ذاتی هنوز باید صریحاً مصوب شوند.
- پس از ثبت و پرداخت موفق سفارش، تعهد در وضعیت انتظار؛ پس از تحویل/تکمیل معتبر و پایان مهلت مجاز مرجوعی، آزادسازی برای خرید بعدی. تحویل جزئی، خدمت/دیجیتال، مرجوعی جزئی و دیرهنگام، تغییر مهلت یا نبود قرارداد معتبر Returns نیازمند policy و proof مالک است؛ آزادسازی زودهنگام ممنوع. عدم برداشت بانکی برای این اعتبار باید از قرارداد Wallet پشتیبانی شود؛ با موجودی قابل برداشت دیگر خلط نشود.
- funding و سقف از تب‌های موجود، سهم فروشنده/پلتفرم/شریک با مجوز معتبر و snapshot؛ ثبت تعهد و مصرف میان فروشندگان مجاز در حسابداری/Settlement مطابق قرارداد مالک، بدون کیف پول فروشنده‌ای. جلوگیری از اعطای تکراری با idempotency و correlation سفارش/نسخه/مزیت، کنترل مصرف و برگشت در Wallet؛ هیچ ثبت مستقیم موجودی کیف پول از Promotion یا استفاده از port صرفاً مرجوعی. سیاست دقیق مرجوعی/برگشت اعتبار مصرف‌شده، انقضا، eligibility مصرف و آثار تسویه هنوز باز است و نباید حدس زده شود.
- پذیرش طراحی: دو نوع، سه هدف با scope، مثال ۴۰۰ هزار، نمایش payable مستقل از اعتبار، وضعیت انتظار/آزادسازی و کیف پول مشترک، مصرف بعدی بین فروشندگان مجاز، عدم برداشت و عدم ایجاد کیف پول مستقل. P32 همچنان P2 و gated تا قراردادهای واقعی Wallet/Order/Returns/Settlement و شواهد اجرایی؛ S11-A فقط طراحی.


## 22. PROMO-BENEFIT-LOYALTY-001 — امتیاز وفاداری مشترک پلتفرم (2026-12-10)

- تصمیم صریح مالک: امتیاز وفاداری در سطح پلتفرم مشترک است؛ برای هر فروشنده دفتر/باشگاه مستقل ایجاد نشود. امتیاز در tenant/deployment و برنامه مجاز مشتری نگهداری شود؛ اشتراک سطح پلتفرم مجوز اختلاط tenant یا برنامه‌های نامرتبط نیست. فروشنده صرفاً در scope مجاز کمپین خود اعطای امتیاز می‌کند. دفتر امتیاز مستقل از مانده پولی Wallet است.
- مدل پیشنهادی طراحی مزیت LoyaltyPoints برای بازبینی مالک: امتیاز ثابت یا امتیاز صحیح به ازای هر مضرب کامل مبلغ خرید؛ در حالت مبلغی سه هدف §14 و مبلغ خالص کالای مشمول پس از تخفیف مستقیم، بدون مالیات، ارسال و هدایا. نمونه با یک ارز: هر ۱۰۰ هزار خرید، ۱۰ امتیاز؛ ۳٫۵ میلیون => ۳۵۰ امتیاز. برای امتیاز ثابت شرط دریافت کافی است؛ قواعد تکرار، گردکردن، funding و محدودیت به‌صورت صریح در قرارداد مربوطه تعیین شوند. پیشنهاد آزادسازی بعد از تکمیل معتبر سفارش و پایان مهلت مرجوعی مانند Cashback، نه کاهش payable. این جزئیات پیشنهادی برای پذیرش طراحی هستند؛ تأیید صریح مالک در این نوبت مربوط به scope پلتفرم است.
- Promotion فقط محاسبه تعهد و صدور دستور اعطای معتبر را انجام دهد؛ مالک باشگاه مشتریان مسئول ثبت/idempotency، وضعیت انتظار و آزادسازی، انقضا، مصرف، تبدیل به اعتبار و سیاست برگشت امتیاز و ارتقای سطح است. هیچ ledger امتیاز یا منطق ارتقای سطح در Promotion یا CustomerAudience اضافه نشود. سطح عضویت فعلی و گروه‌های مشتری مستقل و بدون وابستگی runtime به باشگاه باقی بمانند؛ تصمیم‌های S08 حفظ شوند.
- P33 همچنان P2 و gated: قرارداد واقعی مالک باشگاه، Order/Returns و در صورت نیاز Settlement و proof اجرایی قبل از فعال‌سازی. نبود باشگاه مانع تکمیل سایر مزایای مستقل نشود؛ UI قابلیت را به‌صورت وابستگی غیرفعال/طراحی نشان دهد، نه اعطای امتیاز واقعی یا موفقیت ساختگی. زمان آزادسازی، محاسبه، تکرار، انقضا، مصرف، مرجوعی و تأمین مالی نیازمند تصویب سیاست و قرارداد مالک هستند.
- پذیرش طراحی: نمایش یک برنامه امتیاز مشترک پلتفرم، عدم گزینه دفتر فروشنده‌ای، تفکیک امتیاز از پول، نمونه دو حالت پیشنهادی و وضعیت وابستگی؛ منع نشت scope و اعطای تکراری در برنامه تست آتی. فقط تصمیم معماری/طراحی، نه مجوز پیاده‌سازی باشگاه یا اجرای P33.


## 23. PROMO-COMPOSITION-SIMPLE-001 — تکرار، ترکیب و تداخل ساده (تصمیم مالک، 2026-12-10)

اصل: ۱۹ شرط، ۹ خانواده مزیت، قوانین مستقل، دو حالت دریافت و یک گزینه ترکیب کمپین. پیچیدگی سناریو با ترکیب امکانات موجود پوشش داده شود، نه DSL یا موتور جدید. این بند بر گزینه‌های UI پیچیده‌تر در §2/§8 و پیش‌نویس‌های قبلی مقدم است؛ legacy بدون تغییر تا rollout مجاز.

### 23.1 — نحوه دریافت
فقط یک‌باره و تکرارشونده در سطح مزیت، مطابق §12.12 و با نمایش گزینه تکرار فقط در موارد دارای معنای اقتصادی.

| مزیت | یک‌باره | تکرارشونده |
|---|---|---|
| درصدی | بله | خیر |
| مبلغی | بله | بله |
| قیمت ویژه واحد | بله | خیر |
| قیمت ویژه بسته | بله | بله |
| هدیه کالا/بسته/انتخابی | بله | بله |
| تخفیف ارسال | بله | خیر |
| Cashback درصدی | بله | خیر |
| Cashback مبلغی | بله | بله |
| امتیاز ثابت | بله | بله |
| امتیاز متناسب خرید | بله | محاسبه ذاتی مبلغ، بدون ضریب تکرار دوم |

- یک‌باره برای درصد یا قیمت ویژه واحد به معنای یک بار اعمال بر مجموعه/واحدهای هدف مصوب است، نه محدود کردن به یک واحد کالا. مبنای مبلغی هر واحد یا مجموع §15 حفظ شود؛ تکرار نباید به شمارش دوباره مقدار یا ضرب دوباره همان واحد منجر شود. ترکیب دقیق مبنای مبلغی و تکرار پیش از runtime تعیین تکلیف شود.
- شمارش تکرار مطابق مرجع صریح خرید واجدشرایط، step و واحد معتبر §12.12، نه هدایا، نه تعداد ردیف. نمونه ۳۰/۶۰/۹۰ واحد با step=۳۰: یک‌باره ۱/۱/۱ و تکرار ۱/۲/۳ هدیه. سقف، stock، eligibility، funding و version معتبر همچنان الزامی. بدون تکرار درصد یا اعمال مضاعف نرخ؛ ۲۰٪ برای ۹۰ واحد به ۶۰٪ تبدیل نشود. P32/P33 و وابستگی‌های §18–22 همچنان gated.
- پلکانی ساده all-units با قوانین مستقل و بازه‌های غیرهمپوشان: ۱۰–۲۹ → ۱۰٪، ۳۰–۴۹ → ۲۰٪+۱ هدیه، ۵۰ به بالا → ۳۰٪+۲ هدیه. هیچ رابطه بین قوانین، تب مستقل پلکانی یا موتور حجمی/پلکانی جدید ایجاد نشود. بازه‌های همپوشان نباید به اشتباه به عنوان پلکان غیرهمپوشان معرفی شوند. الگوهای marginal/پله‌ای موجود در P01–P35 در صورت عدم پوشش دقیق با همین مدل به‌عنوان gap باز ثبت شوند؛ نه ادعای پوشش کامل، نه حذف خاموش.

### 23.2 — ترکیب درون قانون و تداخل کمپین‌ها
- در هر قانون مستقل، چند مزیت معتبر قابل افزودن و اعمال همزمان هستند (مثال ۲۰٪ + یک بسته هدیه + ارسال رایگان + ۵٪ Cashback + امتیاز). شناسه و مالکیت مستقل قانون/مزیت و گیت‌های هر کدام حفظ شوند. مدیر رابطه منطقی/ترتیب اجرای مزایا تعریف نکند. تعارض قیمت‌گذاری و همپوشانی هدف توسط سیاست ثابت موتور حل شود؛ قاعده دقیق تعارض هنوز باز است.
- در Basic فقط یک گزینه «امکان ترکیب با سایر کمپین‌ها»؛ پیش‌فرض خاموش. خاموش: بهترین کمپین مجاز بر اساس سیاست مقایسه مصوب؛ روشن: ترکیب تنها در صورت اجازه متقابل هر کمپین و سازگاری واقعی، eligibility و محدودیت مالی. این گزینه جایگزین سه حالت قبلی و ماتریس سازگاری/priority قابل تنظیم در UI است؛ جزئیات tie-break، محدوده رقابت (سبد/فروشنده/هدف)، تعارض قوانین همپوشان داخل کمپین، اولویت قیمت قراردادی، مقایسه مجموعه ترکیبی با تک‌کمپین، و معیار مقایسه هدیه/اعتبار/امتیاز هنوز نیازمند تصمیم هستند. هیچ ارزش پولی فرضی برای مزایای غیرنقدی و هیچ ادعای best-deal بدون معیار و proof معتبر. منطق داخلی deterministic و bounded طبق §2/§11؛ بدون حذف خاموش کاندیداها.
- ترتیب ثابت منطقی: قیمت معتبر اولیه → احراز شرایط → انتخاب کمپین‌ها/مزایای سازگار → قیمت ویژه → درصدی/مبلغی طبق سیاست تعارض → هدایا → تخفیف ارسال → Cashback → امتیاز. انتخاب best-deal مستلزم ارزیابی خالص و بدون write کاندیداهای مجاز با همین ترتیب است، نه انتخاب کور قبل از محاسبه؛ سیاست مالیات، تعارض درصدی/مبلغی و ترتیب مالک checkout جداگانه بسته شود. Cashback و امتیاز payable جاری را کاهش ندهند. ترتیب دستی/فرمول‌نویسی ممنوع.
- محل تنظیمات: تکرار در مزیت، پلکان در قوانین/شرایط، چند مزیت در تب مزایا، گزینه ترکیب در Basic، سقف در Limits و سهم در Funding. هیچ تب جدید و تعریف مجدد بسته در کمپین مجاز نیست.

### 23.3 — پذیرش و گیت
- S11-A پیش‌نمایش یک‌باره/تکرار متناسب با نوع، مثال ۳۰/۶۰/۹۰، منع ضرب درصد، پلکان بازه‌ای، چند مزیت مستقل در یک قانون و یک checkbox ترکیب خاموش/روشن؛ ترتیب ثابت توضیح داده شود. موارد وابسته به سیاست باز برچسب pending داشته باشند. اجرای واقعی در S13/S14 و S15–S17 پس از قرارداد و تصمیم‌های باز، نه این پیش‌نمایش.

## 24. PROMO-GIFT-OFFER-VALUATION-001 — کاربرد عرضه و ارزش‌گذاری هدیه (تصمیم نهایی مالک، 2026-12-14)

مرجع الزام‌آور: [ADR-PROMOTION-GIFT-OFFER-AND-VALUATION](ADR-PROMOTION-GIFT-OFFER-AND-VALUATION.md). همان Offer با قابلیت مستقل فروش و هدیه؛ Offer صرفاً هدیه به قیمت پایه فروش نیاز ندارد، اما مالکیت، موجودی/تحویل و صلاحیت معتبر الزامی است. فروشنده فقط عرضه‌های مجاز خودش را در انتخابگر می‌بیند. تب مزایا هدیه و تعداد را تعیین می‌کند؛ تب تأمین مالی مشارکت‌کنندگان و مبنای ارزش‌گذاری مصوب را مدیریت می‌کند. **فقط اگر مارکت‌پلیس در تأمین مالی همان هدیه شریک باشد، اختیار تعیین ارزش هدیه با مارکت‌پلیس است؛ در غیر این صورت با تأمین‌کننده مجاز هدیه است.** مدیریت پلتفرم، مالکیت کمپین یا مشارکت در مزیت دیگری این اختیار را ایجاد نمی‌کند. ارزش اقتصادی مصوب، قیمت فروش عادی و مبلغ صفر پرداختی مشتری سه مفهوم مستقل هستند. تصمیم جدید بر الزام قیمت فروش برای هدیه در بندهای قدیمی مقدم است. طراحی پلکانی و تمام انواع هدیه باید این قرارداد را رعایت کنند؛ پیاده‌سازی و پذیرش runtime هنوز انجام نشده است.

## 25. PROMO-CAMPAIGN-PARTICIPATION-001 — تصمیم مصوب مالک (2026-12-14)

مرجع الزام‌آور: [ADR-PROMOTION-CAMPAIGN-PARTICIPATION](ADR-PROMOTION-CAMPAIGN-PARTICIPATION.md). ابتدا کمپین و شرایط مالی آن کامل و نسخه‌دار می‌شود؛ فروشندگان مشمول به‌صورت خودکار شناسایی می‌شوند و تا مهلت پیش از شروع، همان شرایط را به‌طور کامل می‌پذیرند یا رد می‌کنند. مشارکت جزئی کالاها، مذاکره درصد اختصاصی فروشنده، بانک قرارداد مستقل و تخصیص دستی قرارداد به کمپین الزامی نیست و در این گردش کار طراحی نمی‌شود. تأیید ثبت‌شده همان نسخه، سند مشارکت است. فروشندگان منصرف و بدون پاسخ از دامنه اجرای کمپین خارج می‌شوند و سوابقشان باقی می‌ماند؛ تغییر مؤثر شرایط نیازمند تأیید مجدد است. تأیید شرکای مالی و تأمین‌کنندگان هدیه نیز مستقل کنترل می‌شود. تب تأمین مالی محل مدیریت مشارکت و سهم هزینه است؛ هفت تب حفظ شوند. این تصمیم بر پیشنهادهای قبلی قرارداد عمومی/تخصیص دستی مقدم است و ADR هدیه و قیود ایمنی فعلی SetPrice را تغییر نمی‌دهد. طراحی و پیاده‌سازی و پذیرش runtime هنوز انجام نشده است.

## 26. PROMO-ITEM-SCOPE-001 — تفکیک انتخاب کالا از شرایط دریافت و مزایا (تصمیم مالک، 2026-12-15)

تب مستقل «کالاها» تنها مرجع انتخاب کالاهای مشمول خرید/تخفیف است؛ هشت تب: اطلاعات پایه، کالاها، شرایط دریافت، مشتریان، مزایا، مشارکت و تأمین مالی، محدودیت‌ها، شبیه‌ساز. تمام شروط تعیین‌کننده هویت/دامنه Offer (کالا، وارینت، برند، دسته، فروشنده، آستانه قیمت و معادل‌ها) به این تب منتقل شوند. شرط‌های احراز دریافت (زمان، تاریخچه، سبد، پرداخت/ارسال، تعداد خرید واجدشرایط و غیره) در شرایط دریافت بمانند؛ تعداد خرید واجدشرایط به دامنه کالاها ارجاع می‌دهد. دامنه کالاهای مشمول هر قانون با RuleId ثابت و انتخاب صریح (همه مجاز/مستقیم/پویا) تعیین می‌شود؛ برای مزایای کالایی الزامی است و در مزایا تکرار نمی‌شود. انتخاب کالای تجاری می‌تواند به چند Offer معتبر منتهی شود، بدون الزام انتخاب دستی همه Offerها؛ اجرای مالی همواره بر Offer واقعی و فروشنده مجاز/پذیرفته انجام می‌شود. مزایا نوع و مقدار سود را تعیین می‌کنند، نه انتخاب مجدد کالاهای مشمول؛ هویت هدیه/بسته هدیه و هدف ارسال همچنان خروجی مستقل مزیت است. این تصمیم بر منع تب کالا و سه گزینه هدف تکراری §14–15 و قید هفت تب در اسناد قبلی مقدم است. استقلال قوانین، مدیریت قانون در شرایط دریافت، ADR مشارکت و ADR هدیه حفظ شوند. قیمت ویژه نیازمند قیمت معتبر در سطح Offer است؛ تصمیم جدید به‌تنهایی مجوز قیمت‌گذاری پویای گسترده یا مذاکره اختصاصی فروشنده نیست. اهداف قدیمی متفاوت محرک/مزیت بدون تبدیل خاموش حفظ یا با وضعیت pending نشان داده شوند. جزئیات اجرایی و گیت‌ها در [GOAL](../opencode/tasks/TOOBA-S11-A-ITEM-SCOPE-REFACTOR/GOAL.md)؛ محدوده این مرحله پیش‌نمایش یکپارچه authoring است، نه انتشار تولید یا اتصال سبد.
