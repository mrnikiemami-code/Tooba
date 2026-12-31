# S16 — اتصال مالی و چرخهٔ واقعی سفارش کمپین V2

| مشخصه | مقدار |
|---|---|
| Task-ID پیشنهادی | TOOBA-PROMOTION-S16-ORDER-FINANCIAL-LIFECYCLE |
| Parent | [نقشهٔ S11–S17](../TOOBA-PROMOTION-S11-S17-COMPLETION-PLAN.md)، ردیف S16 |
| شاخهٔ یگانه | architect/s11-f04-f09-parallel |
| Source audit base (immutable) | 4baed7c0dcf2823f7a1c416e86b0413cc14e244a |
| آخرین delta سورس بررسی‌شده | 2635b3311ffb5cae98558a2308b6aededc8662ee (۴ کامیت پس از audit base، قبل از commit این طرح) |
| تاریخ | 2026-12-31 (Asia/Tehran) |
| وضعیت | ARCHITECT_PLAN_READY / SOURCE_AUDITED؛ نه task acceptance، نه مجوز rollout مالی |
| ریسک | Critical — پول واقعی، رزرو/انقضا و آخرین واحد، double charge/refund، هویت مشتری/فروشنده، snapshot تاریخی، عدم قطعیت شبکه |
| تیم اجرا | معمار ارشد (قرارداد/ادغام/پذیرش مستقل) + ایجنت A (Order lifecycle) + ایجنت B (Promotion reversal / Returns / Settlement / Tax) |

**این پوشه یک تسک اصلی و دو lane با مرز فایل مستقل دارد.** [SOURCE-AUDIT.md](SOURCE-AUDIT.md) یافته‌های منبع‌محور و [EXECUTION-ROADMAP.md](EXECUTION-ROADMAP.md) ترتیب وابسته، فایل‌ها، REQ و سناریوهای خروج را تثبیت می‌کنند. این سند جایگزین TASK/DELIVERY immutable صادرشده یا مجوز مالک مالی نیست. در صورت صدور رسمی، طبق Delivery Assurance قرارداد Task-ID/REQها و DELIVERY/ماتریس با همان شناسه‌ها freeze شود؛ هیچ REQ به دلیل سختی اجرا حذف نشود. S17 در این scope شروع نمی‌شود.

## ۱. بازیابی و دروازه شروع

- **S14:** کدنویسی مستقل 00–12 بسته؛ V01–V13، اجرا/پذیرش مالی، دو Edition، provider/owner proof، worker scope، migration و guards باز (NOT_RUN/BLOCKED). مراحل قبلی بازنویسی نشوند. آخرین S14 source review: 2acb83689a40bb658f23985f6a91a7a6e416d1f0.
- **S15:** آخرین حکم مستقل مستند SOURCE_SCOPE_INCOMPLETE در 4baed7c0dcf2823f7a1c416e86b0413cc14e244a است. هنگام ممیزی S16 چهار کامیت روی شاخه معمار نشست: a7e22e90f08e (R05 import Locale، R04 wait harness و مرجع قدیمی BuildingBlocks به‌صورت سورس اصلاح)، 3260cbea44cb (XML docs)، 051764d193f9 (semantic error import)، 2635b3311ffb (typed SQL و namespace binding). تمام delta ۱۷ فایل و چهار diff بررسی شد؛ روی این delta رفتار H0–H4 یا producer S16 تغییر نکرد. ایرادهای مشخص اولیه در سورس اصلاح شده‌اند، نه تأیید اجرا یا acceptance. typecheck/mount/build واقعی و بازبینی مستقل S15 هنوز لازم است. Handoff V2 سورس دارد اما continuation عمداً غایب؛ positive needs signed accepted-facts، negative needs durable exact checkout. A/B نباید در S16 نقص S15 را به عنوان موفقیت تثبیت کنند یا کل S15 را بازنویسی کنند.
- پیش از کد وابسته، معمار HEAD ریموت را بازیابی، وضعیت اجرای اصلاحات R04/R05 و مرز تغییرات را دوباره تطبیق می‌دهد؛ هر اختلاف scope فقط با ثبت دقیق. H0 (freeze قراردادها) پس از رفع/تعیین تکلیف موانع سورس S15. کار مستقل بدون اثر مالی که مالک اجازه دهد ممکن است، حتی وقتی runtime یا policy یک شاخه مسدود است؛ کار وابسته به آن نباید فعال یا PASS تلقی شود.
- اجرای مالی واقعی، seed/migration/fixtures روی DEV یا هیچ دیتابیس و provider عملیاتی بدون اختیار صریح ممنوع. فقط runner مجاز مالک؛ معمار از GitHub remote کار می‌کند، نه local/checkout/DB. نبود دسترسی یا امضا/مالک/worker = BLOCKED_DEPENDENCY؛ نه ساخت امضای خودی، نه شواهد دروغین، نه فرض PASS. قبل از هر مرحله اثرگذار source و policy gates بررسی شوند.

### مراجع الزام‌آور (مقدم بر هر طرح پیشنهادی)

- [AGENTS.md](../../../../AGENTS.md)، [Delivery Assurance](../../../architecture/TOOBA-DELIVERY-ASSURANCE.md)، [Frontend Standard](../../../architecture/FRONTEND-ARCHITECTURE-STANDARD.md)، [AQ-01–08](../../ARCHITECT-QUALITY-GATE.md)، دو skill موجود backend/frontend برحسب دامنه.
- [Composable Engine](../../../architecture/COMPOSABLE-PROMOTION-ENGINE.md) §§5–7، 11، 18، 20–25؛ [Gift valuation ADR](../../../architecture/ADR-PROMOTION-GIFT-OFFER-AND-VALUATION.md)، [Participation ADR](../../../architecture/ADR-PROMOTION-CAMPAIGN-PARTICIPATION.md)، [data ownership](../../../architecture/03-data-ownership-and-module-contracts.md)، [Returns](../../../architecture/25-returns-rma.md)، [Tax](../../../architecture/26-tax-architecture.md).
- [S14-11](../TOOBA-PROMOTION-S14-COMPOSITION-CLAIMS/S14-11-CHECKPOINT.md) به‌ویژه S/T و پروتکل post-checkout، [S14 final review](../TOOBA-PROMOTION-S14-COMPOSITION-CLAIMS/ARCHITECT-REVIEW.md)، [S15 plan](../TOOBA-PROMOTION-S15-CART-CHECKOUT-V2/plan.md)، [S15 review](../TOOBA-PROMOTION-S15-CART-CHECKOUT-V2/ARCHITECT-REVIEW.md).
- OpenSpec promotion-composable-engine-p0/tasks.md، architecture locks و تصمیم مؤخر مالک: **COMPOSITION_DEFERRED_UNTIL_OWNER_APPROVAL**، MaximumStack=1؛ فقط Best/NoPriority یا First/ExplicitOwnerOrder. ترکیب چند کمپین از UI/Backend approval path برنمی‌گردد؛ چند benefit سازگارِ یک کمپین حفظ می‌شود. بدون تغییر مستقیم AGENTS، OpenSpec، گارد یا baseline، Host business code یا مدل مرجع دیگری.

## ۲. محصول قابل تحویل

خریدار پس از تأیید quote دقیق S15 روی همان مبلغ/انتخاب، سفارش واقعی از همان checkoutId تشکیل می‌دهد. اقلام خرید و هدیهٔ engine-authorized (کالا/بسته/انتخاب) با نسخه و اجزای ثابت، موجودی واقعی و قابلیت تحویل و مالک مشخص ثبت می‌شوند. درگاه مجاز تنها مبلغ snapshot مالک را می‌گیرد؛ retry همان عملیات، نه سفارش/رزرو/پرداخت دوم. پس از decision و receiptهای واقعی، سفارش قطعی و قابل بازخوانی می‌شود. شکست/انقضا/لغو، پرداخت دیرهنگام، مرجوعی جزئی/کامل، هدیه، refund و settlement از تخصیص واقعی تاریخی و سیاست مصوب مالک پیروی می‌کنند. وضعیت pending/unknown صادقانه و قابل بازیابی باشد؛ هیچ «موفق» از UI/status ساده یا HTTP200. Legacy همان رفتار/تاریخچه را حفظ می‌کند.

## ۳. معماری و نقاط commit

```mermaid
flowchart TD
  Q[S15 authoritative quote + explicit accept] --> O[Order: exact durable preparation H0]
  O --> N{Verified negative?}
  N -->|Yes| C[Exact no-claim V2 checkout]
  N -->|No| P[S14 accepted intent + Reserve receipt]
  P --> V[Verified allocation projection H1]
  V --> I[Inventory: exact paid + gift/component holds]
  C --> I
  I --> W[Order primary: immutable monetary/stock snapshot]
  W --> M[Payment: exact durable initiation and verify]
  M --> D{Actual owner finality}
  D -->|Ready before TTL| T[Order primary decision + outbox]
  T --> R[Promotion exact terminal receipt]
  R --> F[Confirm only durable finality + receipt]
  D -->|Known no-finality| X[Compensation proof + release or late barrier]
  M -->|Unknown| U[Pending / exact recovery]
  F --> B[Returns historical allocation H2]
  B --> Z[Payment refund + occurrence / Promotion reversal H3]
  Z --> S[Settlement exact attribution H4]
  F --> S
  U --> D
```

ترتیب بالا نمودار dependency است، **نه تعیین خودسرانهٔ moment of payment capture/finality**. براساس S14-S/T، تصمیم Commit داخل تراکنش اصلی Order قبل از external finality و قبل از TTL ثبت می‌شود؛ confirmation فقط با receipt دقیق Consumed و سایر owner final proofs. اگر provider پرداخت قبل از تصمیم، debit واقعی داشته و finality نامشخص است، آن را Paid financial fact جدا با PendingFinality/Blocked operation نشان بده؛ capture را انکار نکن و fulfillment/settlement قطعی نکن. زمان مجاز authorization/capture/consume برای روش آنلاین، دستی، Wallet موجود، مبلغ صفر و reservation mode باید در D01 تثبیت شود. هیچ charge بی‌برگشت با claim/stock منقضی یا بدون طرح recovery/compensation مجاز نیست.

### مرز مالکیت

| مالک | مسئولیت قطعی (بدون دسترسی به schema دیگر) |
|---|---|
| Promotion | candidate/money engine موجود، claim/capacity/coupon/funding/revision و immutable allocation/reversal route؛ terminal/reversal مستقل با proof؛ نه cashier، نه settlement ledger |
| Order | accepted quote و idempotency، checkout/cart conversion، fixed IDs، process/barrier/outbox، paid/seller/group/gift/bundle materialization، immutable allocations/financial history، finality و authorized cancellation |
| Inventory / Offer / Catalog | stock/physical holds، component pool و UOM، real supplier capability، fixed bundle revision؛ no independent parent-bundle stock |
| Payment | method authority، exact payable (Order snapshot)، initiation/verification/refund receipts، provider uncertainty؛ نه recompute price/discount |
| Tax / Shipping | tax basis/rule/version و captured group/price/eligible cost؛ نه فرض tax قانون جدید یا تعیین gift price از retail |
| Returns | eligibility/custody/resolution، return quantity و refund instruction/reservation ceiling و approval؛ نه re-run Promotion/Pricing |
| Settlement | commission/funding accrual and reversal، provider-account ledger/statement، reconciliation؛ نه Promotion credit/debit یا mutable repricing |
| Wallet / loyalty / referral | فقط port اقتصادی حقیقی و مجوز مستقل؛ refund-only Wallet contract برای cashback مجاز نیست. تا تصویب P32/P33/referral و owner واقعی gated، نه فروش فرضی |

### مرز تراکنش و idempotency

1. scope دقیق deployment/edition/tenant/store/market، buyer/customer/actor، cart/version، checkout/intent/operation/claim، payment method و idempotency و fingerprint قبلی validate و قبل از اولین اثر، material قابل replay ثبت شود؛ scope و actor دوباره قبل از side effect/پاسخ کنترل شوند. Same key + exact material => همان receipt؛ changed => conflict؛ ambiguous => pending. Negative quote، grant صفر و legacy distinct؛ negative V2 بدون Promotion claim.
2. هیچ Promo reserve/terminal یا provider call یا foreign transaction در ambient transaction Order. S14 CAS/receipt-first و Order lifecycle fence reuse؛ Order یک primary local transaction با version/locks و outbox؛ هر owner local durable transaction + idempotent receipt؛ تحویل outbox/inbox at-least-once، اثر exactly-once به معنای اثر تجاری، نه transport exactly-once.
3. هر مرحله قبل از I/O غیرقطعی، intent/operation ذخیره و پس از restart primary exact result recover. هیچ حدس release در timeout/لغو مرورگر، هیچ retry با key جدید تا receipt/decision مجاز. Pending old operations بعد از stop admission همچنان recover شوند.
4. Reserve کل paid و همهٔ gift/component obligations یا هیچ، lock canonical بر actual stock pool/Offer و محاسبه demand تجمیعی paid+gift+bundle direct. نتیجهٔ نامعلوم reserve را reconcile کن؛ acquired-only compensation با receipt، reused hold به اشتباه release نشود. عدم fulfillment یک جزء، bundle کامل نیست.
5. ثبت checkout با همان preallocated ID، تمام seller orders و immutable composition، snapshot money، proof references، inventory receipt mappings و captured shipping در transaction owner؛ cart convert فقط با barrier/identity مقرر، recovery در race همان winner. Order قبل از پرداخت «پایدار اما غیرقطعی» است. Payment initiation verified amount/currency, method, full seller/group allocation؛ no client amount/legacy re-evaluation for V2.
6. S14 post-checkout protocol: قبل از checkout در رد قطعی از MarkKnownOrderFailureAsync و CancelBeforeCheckoutAsync طبق authority واقعی؛ پس از checkout از OrderPromotionPostCheckoutRecorder.RecordAsync با complete seller set و accepted hash در همان primary tx decision + outbox. پس از Commit pending و TTL فقط exact recovery؛ late RecordLateCompensationAsync به شرط proof واقعی external compensation + no-finality و same transaction قبل از cancel همه sellerها؛ original Commit immutable. Consumed won => separate S16 reversal; Released/Expired never revived. Refund ≠ release claim. هیچ caller عمومی producer terminal authority نیست.
7. پس از actual final outcome، event/version با idempotent inbox و source read؛ seller isolation، duplicate/out-of-order و unknown receipt reconcile؛ fulfillment و payout متوقف در اختلاف. خطای مالی وضعیت paid واقعی را پاک نمی‌کند.

## ۴. H0: قراردادهای مشترک پیش از موازی‌سازی

H0 در PR/commit کوچک additive (هر lane قراردادهای ماژول خود) با معمار freeze شود. نام‌های H1–H4 شناسهٔ طراحی‌اند، نه ادعای interface موجود؛ names/types دقیق در freeze بر اساس Contracts موجود انتخاب شوند. یک schema/revision version و canonical vectors هم‌بسته، golden fixtures فقط tests. هر تغییر contract پس از H0 با تأیید معمار و هماهنگی دو lane، بدون دو implementation مستقل.

| seam | ارائه‌دهنده ← مصرف‌کننده | حداقل payload / نتیجه |
|---|---|---|
| H0 — Order continuation | A: existing IStorefrontPromotionCheckoutContinuation + owner Order durable capture | exact OrderPromotionCheckoutAcceptanceBinding، key/actor/scope/cart version و payment/shipping/gifts، fingerprint/material، quote window، accepted allocation and negative marker؛ typed Reprice/Conflict/Pending/Unavailable/Ready، primary receipt and status. Reuse Handoff/Coordinator؛ اگر capture فعلی فقط hash است، explicit command داخلی owner پیش از reserve؛ read-only readiness نباید اثر مالی داشته باشد. |
| H1 — verified claim allocation | B: Promotion.Contracts → A Order | read-only typed bounded projection از primary exact claim/receipt/accepted hash, currency/scale, version; revision/terms/benefit/allocation ids, paid line original/net/discount/qty & component, group pre/net, gift normalized supply/stock demand/valuation, funding shares + residual/dimension/policy + reversal routes, deferred gate. No raw code/foreign row JSON. Absence/unknown/old receipt denies, no partial grant. |
| H2 — historical Order allocations | A: Order.Contracts → B Returns / Settlement / Tax only via contracts; also Payment owned read | exact checkout/seller/orderLine, source line→order line, group→order group, price/tax rule/policy/version/market, canonical currency+scale, item qty/UOM/native, line/gift/bundle slices, original/discount/net/tax/actual paid/shipping attribution, funding & reversal bindings, immutable revision/claim/snapshot fingerprint, typed legacy/unknown/verified status and actual owner payment ref. B works against this read only, never writes Order. |
| H3 — occurrence-based reversal | B: Promotion.Contracts/Returns.Contracts → A Order/Payment as needed, B Settlement | unique owner event/return occurrence, original claim allocation + snapshot hash, expected qty/amount/revision and frozen route, reason, full vs partial, stable operation id and authoritative evidence, cumulative remaining limits, receipt/outbox. Distinct from existing Commit/Release; no claim/budget reset. No refund or payout implied by receipt. |
| H4 — refund/payment/settlement reconciliation | A: Payment.Contracts; B: Returns/Settlement.Contracts, consumers in owning modules | exact payment/attempt/provider outcome, currency and paid/refunded/pending-reserved amount, scope/seller/group allocations, original accrual/payment/return IDs, finalized compensation/no-finality proof; immutable posting/reversal details by funder/occurrence. Typed unknown vs definitive, no current commission/tax policy lookup in historical reversal. |

**Coordinate only these seams.** After both sides' required contract commits land, each writes its own implementation and independent contract fixtures; if counterpart absent, runtime adapter denies and lane tests prove own logic with test-only doubles. No production placeholder/AlwaysTrue, signers, mock approval, fake gateway enabled, second evaluator or duplicate ledger. Contract producer integration is mandatory at end H5. The seam is not a new public trading API.

## ۵. مدل مالی immutable و invariants

- Source-of-truth: approved quote/claim accepted receipt + owner Tax/Shipping/Inventory facts captured and stored by Order. مدل scalar legacy OrderLine (PromotionId first, DiscountAmount, pre/post) را برای history قدیمی حفظ کن؛ V2 additive versioned allocation rows/typed snapshots در owner Order و reference دقیق به claim. Versioned FK داخلی فقط owner schema؛ foreign reference IDs بدون FK به schema دیگر. Persist quantity native scale/step, exact effective unit + partial allocations و composition parent/child/version و stock receipt identity، not mutable catalog.
- Per paid line: original minor >= discount >= 0، net = original – sum(actual line discounts)، tax >=0 طبق مالک؛ shipping group pre >= discount، group net=pre-discount. Payable = sum(net paid goods) + sum(authorized tax components) + sum(net group charges) + only explicitly authorized other charges. No double tax/discount/shipping; accepted payable fingerprint/amount/currency EXACT. Gift customer consideration صفر (نه economic valuation صفر)؛ tax/shipping if any owner policy explicit، deferred value/points excluded from current payable. BPS sum/amount sum and deterministic remainder stable by allocation/slice ID. No float/implicit FX, IRR integer only per registry; checked minor arithmetic and numeric limits, explicit precision, no quantity coercion.
- Funding snapshots: benefit/campaign/revision/plan/allocation/dimension/provider/role/seller, consent/agreement/version, currency/scale, share BPS/actual minor/rounding residual, funding reversal route, valuation reference/authority per specific gift. Supplier ≠ funder, gift-only needs no sale price. Only actual positive approved shares; ledger balances follow owner policy. Reversal posts against original receipt/entry; never current campaign/default fee, no rewrite history.
- Bundle: Fixed single-seller non-nested homogeneous physical scope only; three use modes ordinary sale / economic bundle / GiftBundle through canonical Catalog revision and authorized component offers. Preserve parent package and exact component/kind/quantity/financial allocation for fulfillment/return; no duplicate pricing, no component double stock, no mutable substitution; choose-N, digital/service and mixed-seller are gated.
- Return: derive ceiling from original actual paid allocations + authorized historical tax/shipping adjustments; no unit price x returned quantity as V2 monetary truth. Partial quantity allocation deterministic with cumulative minor residual; total refunds incl pending/unknown authorized reservations <= actual paid and same allocated line/seller/group/currency. One refunded unit/occurrence cannot be repeated even across concurrent returns/cancel. Refund/return physical disposition/payment/financial settlement separate. Unknown legacy allocation explicitly unknown, keep legacy existing path only; never invent V2 history or backfill financial approval.
- Accrual and reversal: append-only, exact event/occurrence/source, original payment/accrual/claim/funder refs; mirror approved settled amounts by historic policy; balance reconciles and divergence stops affected admission/payout but not authorized exact recovery. Receipt, snapshot, ledger/funder per currency tied to independent primary reads. No new wallet/partner/points accounting channel unless approved.

## ۶. تصمیمات مالک (نه default پیاده‌سازی)

| ID | Contract/policy که باید قبل از اثر واقعی ثبت شود | بدون آن |
|---|---|---|
| D01 | Payment finality sequence per actual method: authorization/capture, verified event before/after claim consume, manual pending/unconfirm, late payment/expiry, zero payable, retries, request-to-reserve, compensation/cancellation cutover | آن mode blocked؛ بدون final success/charge risk؛ توسعهٔ pure/order code ادامه |
| D02 | Tax owner ordering (net taxable goods, gift and shipping taxation, co-funded basis, rule/version/rounding, historical correction/partial refund) | no tax guess or zero fallback |
| D03 | Gift stock, acceptance and shortage/substitution, valuation/fulfillment & keep/return policy, affected qualifying goods on partial return; fixed physical bundle component return/whole-package rule, decimal UOM | متاثر blocked؛ no substitute, no cash conversion or implicit clawback |
| D04 | Budget/coupon/quota and reversal policy per reason/timing (unpaid release vs consumed refund, first purchase history, re-eligibility); exact approved compensation proof | never reopen consumed or reset counters; no new grant |
| D05 | Funding settlement model (seller/platform/partner, commission basis incl tax/shipping, gift provider attribution, fee/return responsibility, original-policy reversals, payout/ledger eligibility) | no posting for unproved economic funding; legacy unchanged |
| D06 | Refund ceiling allocation/partial rounding, shipping share, refund destination/card vs existing Wallet approved refund, paid-order cancel and return policy, cumulative pending amounts | no excess refund, no guessed policy |
| D07 | Actual independent signed owner facts/keys, current consent/policy/publication/eligibility/stock leases, rate limits, worker authority incl scope, real provider and reconciliation source/allowed migration | all economic admission gated; no fake owner/provider/worker |
| D08 | Cashback future Wallet credit (hold/release after completion + verified return window/reverse), loyalty/referral true owner; no direct DB credits or refund-port substitution | P32/P33/referral and unsupported modes DEFERRED / explicit dependency |

هر تصمیم باید reference نسخه و scope/time و مالک حقیقی داشته باشد؛ مستندات پیشنهادی به خودی خود approval نیستند. اگر business rule تعیین نشده، lane executor کل task را متوقف نکند: کد مستقل، validation/typed blocker، migration-safe/contract tests و Handoff تکمیل شود؛ فقط slice وابسته BLOCKED ثبت گردد.

## ۷. تحویل و پذیرش

- بر اساس [نقشه اجرایی](EXECUTION-ROADMAP.md)، هر lane source commitهای واقعی با یک دفتر checkpoint اختصاصی A-HANDOFF.md / B-HANDOFF.md؛ معمار single final review & integration. No branch creation / merge Cloud / force push؛ ریموت lease، هر بسته قبل از chat limit push + SHA. اثر مشترک فقط معمار، هر تغییر با explicit ownership.
- معیار SOURCE_SCOPE_COMPLETE: تمام REQهای مستقل قابل کدنویسی تحقق واقعی با source trace، review diff و عدم bypass، پاسخ counterpart و tests authored؛ dependencies حرفی نیستند، با کد fail closed و ثبت دقیق. ایراد compiler/guard شناخته‌شده یا مسیر بی‌صاحب = SOURCE_SCOPE_INCOMPLETE.
- معیار ACCEPTED: تمام mandatory applicable matrix در exact SHA با runner مجاز، tests حقیقی و guards هشت‌گانه، migrations forward parity دو DEV، concurrency/recovery/outbox و owner-approved decisions؛ independent architect diagnosis, no FAIL/NOT_RUN/unsupported core mislabel. S17 و rollout جدا؛ هیچ status خودکار. Rollback فقط stop new admission + schema/worker compatibility/recovery، forward-only economic history. همه proofها مختصر و متناسب با ریسک؛ no duplicate evidence.
