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
| P08 | هدیه مشابه | qualifying/reward same Offer + gift | 1 |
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
