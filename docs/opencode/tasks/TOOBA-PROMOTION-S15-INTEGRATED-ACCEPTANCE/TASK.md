# TOOBA-PROMOTION-S15-INTEGRATED-ACCEPTANCE — پذیرش عملیاتی S14/S15

| فیلد | مقدار |
|---|---|
| Task-ID | TOOBA-PROMOTION-S15-INTEGRATED-ACCEPTANCE |
| Parent-Task | TOOBA-PROMOTION-S15-CART-CHECKOUT-V2؛ S14-COMPOSITION-CLAIMS prerequisite |
| Repository | mrnikiemami-code/Tooba |
| Branch | opencode/iso-agents-002 |
| Expected-Base-SHA | e3b28faa15c58304e42d1fb922b41a599b8b39e3 |
| Worker-Id / Channel | Claude / Claude Code تک‌مجری |
| Protocol | TOOBA-DELIVERY-001، AGENTS.md، AQ-01–08 |
| Status | ISSUED / READY_FOR_EXECUTION; STOP_FOR_ARCHITECT در پایان |
| automaticNextImplementationTask | NONE |

تاریخ: 2027-01-01. هدف: اجرای واقعی پذیرش یکپارچه S14/S15 و اصلاح هر defect مرتبط، نه توسعه جدید. مبنا: 35 تعارض رفع، 152 Promotion PASS/1 SKIP و 63 Order PASS، typecheck/build PASS و FE guard 10/11؛ FE-SIZE ده فایل از والد Claude unchanged. هیچ runtime accept/rollout اعلام نشده.

## قواعد اجرا
- AGENTS.md، CLAUDE.md، docs/architecture/TOOBA-DELIVERY-ASSURANCE.md، FRONTEND-ARCHITECTURE-STANDARD.md، docs/opencode/ARCHITECT-QUALITY-GATE.md، DEV-HOST-TEST-POLICY.md، skill pack مرتبط و plan/review اصلی S14/S15 را بخوان. Graphify offline orientation سپس source trace. قبل اصلاح production، برنامه کوتاه واقعی در ARCHITECTURE-PLAN.md و manifest طبق standard؛ بدون تغییر ورودی صادرشده.
- مسیر واقعی IPromotionQuoteV2 → PromotionQuoteV2Adapter؛ PromotionCheckoutCouponEndpoints → ApplyPromotionCouponCommand/validator؛ Order CheckoutDirectory.PromotionQuoteV2 → StorefrontStartPaymentComposer → OrderPromotionReserveCoordinator و durable intent/receipt. مسیر HTTP/DI/CQRS/permission و independent SQL/GET را از سورس تأیید کن. اصلاح فقط bug بازتولیدشده در Promotion/Cart/Order و owner contract/adapter ضروری Shipping/Payment/Tax/Pricing/Inventory؛ frontend approved admin-promotions و storefront/cart/shipping/payment/checkout و تست مالک. Shared change فقط کمترین اصلاح owner. احترام CQRS، DDD، Contracts، DS، RTL/i18n، security، design مصوب و هر 8 AQ؛ Host فقط composition. هیچ bypass runner/permissions یا guard/assertion/baseline، AGENTS، force، merge معمار/main، S16، rollout یا multi-campaign.
- محیط موجود Claude: Host :5088، Next :3000، PostgreSQL موجود SingleStore tooba_alpha و Marketplace tooba_marketplace. طبق standing DEV authority: ابتدا identity واقعی و candidate build/backup قابل restore؛ فقط همین دو DEV و همان Host، canonical Prepare/MigrationRunner، edition-specific applicable و zero pending. No new Host/DB/Testcontainers/production/staging/unknown target؛ cleanup/restore و health. DEV test authorization مجوز owner economic activation نیست؛ هیچ fake signer/key/approval/owner facts یا charge واقعی. مثبت اقتصادی فقط با مصوبه و گیت واقعی؛ در نبود آن negative/read-only اثبات و مثبت BLOCKED.
- همه مشکلات فنی عادی در دامنه مستقل رفع؛ فقط security/access/business decision واقعی blocker. کوچک‌ترین slice را block کن، بقیه را تمام کن. تایید میان‌مرحله‌ای ممنوع؛ یک handoff معمار در پایان.

## ۱۵ زیرمرحله یک تسک

| REQ | مرحله | اقدام/معیار خروج | تست‌های الزام‌آور |
|---|---|---|---|
| REQ-01 | Preflight | تطبیق HEAD و Graphify offline، identity واقعی Host/Next/DB و backup هر دو DEV؛ S12/S13 و owner gate. gate غایب فقط اثر اقتصادی همان slice را مسدود کند. | S15-PRECHECK-BASE، S15-PRECHECK-GATE، S14-V01 |
| REQ-02 | V2 و مجوز | DI/MediatR، scope/actor/tenant/store/seller/edition، validation و typed status؛ assessment فاقد مبلغ و fail-closed. | S15-V2-STATUS، S15-V2-INVALID، S14-V02 |
| REQ-03 | Eligibility و تک‌برنده | S12 batch + S13 rewards + S14 Best/First فقط MaximumStack=1؛ candidate کامل، deterministic و bounded؛ ترکیب چندکمپین DEFERRED. | S15-SINGLE-WINNER، S15-STACK-REJECT، S15-LIMIT-UNKNOWN، S14-V04، S14-V05 |
| REQ-04 | Quote و Shadow | hash/version/expiry/generation/window و owner proof؛ تغییر ماهوی stale، shadow read-only و NotComparable واقعی. | S15-QUOTE-DETERMINISTIC، S15-QUOTE-FENCE، S15-SHADOW-PARITY، S14-V03 |
| REQ-05 | هدیه/کوپن | انتخاب صریح واقعی، stock/bundle، apply/remove مالک، scope-bound opaque ref، rate/quota/rotation/revoke/M2 اتمیک؛ بدون raw code در log/storage/URL. | S15-GIFT-SELECTION، S15-GIFT-REJECT، S15-COUPON-APPLY، S15-COUPON-REJECT، S14-V11 |
| REQ-06 | Simulator backend | همان evaluator، persisted revision، authorization، role projection، parity و عدم reserve/write. | S15-SIM-PARITY، S15-SIM-DENY |
| REQ-07 | Simulator UI | تب operational با typed API، latest-wins، RTL/LTR، layout مصوب و DS، جدایی preview fixture. | S15-SIM-MOUNT |
| REQ-08 | Cart | add/change/remove/merge/auth و cart version→requote، threshold، currency partitions، mixed-cart gate؛ base price مستقل. | S15-CART-REQUOTE، S15-CART-CURRENCY |
| REQ-09 | Shipping/Payment | گروه/مقصد/rate/revision و canonical payment method واقعی؛ تغییر→quote تازه؛ stale/unknown→رد بدون اثر. | S15-SHIP-REQUOTE، S15-SHIP-REJECT، S15-PAYMENT-REQUOTE، S15-PAYMENT-REJECT |
| REQ-10 | Payable | line/group/quantity/currency minor units، funding/cap هر seller و Tax owner؛ جمع دقیق، no V1+V2، no client math. | S15-ALLOCATED-PAYABLE، S15-TAX-FAIL-CLOSED، S14-V06 |
| REQ-11 | Accept/اعتبار مجدد | explicit ack هر دو hash plan/payable؛ هر drift ولو مبلغ برابر→reprice و تایید مجدد؛ صفر order/reserve/pay. | S15-ACCEPT-CURRENT، S15-ACCEPT-STALE |
| REQ-12 | Storefront end-to-end | cart→gift/coupon→shipping→payment→accept/reprice، race/back/error/remount، server amounts؛ browser فقط حداقل اجباری متصل و RTL/LTR. | S15-STOREFRONT-RACE، S15-STOREFRONT-FLOW |
| REQ-13 | Claim/Recovery | PG دو connection، capacity/window/counter، exact intent/receipt، replay/conflict/unknown، CAS، commit/release/expire/outbox؛ no S16 fake proof. | S15-RESERVE-REPLAY، S15-RESERVE-CONFLICT، S15-RESERVE-UNKNOWN، S14-V07، S14-V09، S14-V10 |
| REQ-14 | Legacy/anti-bypass | schema0/recovery حفظ، V1/V2 mutually exclusive، تمام entranceهای قبلی همان authority یا typed denial. | S15-LEGACY-COMPAT، S15-V2-FINAL-BYPASS |
| REQ-15 | پذیرش نهایی | migration/DI/model-snapshot/rollback safe هر دو Edition، همه 8 AQ، FE-SIZE، query counts، Graphify refresh، commit/push و STOP_FOR_ARCHITECT. | S15-COMBINED-END-TO-END، S15-ARCH-BOUNDARY، S15-BATCH-COUNTS، S14-V08، S14-V12، S14-V13 |

## معیار پایان
- ACCEPTANCE-MATRIX.json حاوی 37 سناریوی S15 و 13 گروه S14 V01–V13؛ تمام subcaseهای parent plan و proof grade حفظ. نتیجه به تفکیک Edition و test ID، independent read واقعی، no mock=provider. دلیل یک SKIP و FE-SIZE را بررسی کن. violation مرتبط داخل scope را با extraction cohesive رفع؛ ده فایل بدهکار unchanged را با path/LOC تفکیک؛ بدون تغییر baseline/threshold یا waiver. گارد قابل اعمال FAIL/NOT_RUN = عدم پذیرش. 
- focused tests موجود reuse؛ test فقط برای defect یا mandatory gap؛ نه full-suite بی‌هدف. یک build نهایی پروژه‌های اثرپذیرفته + DI، frontend typecheck/Fast Build برای candidate served؛ یک اجرای متصل هر دو Edition؛ browser فقط مسیر ضروری parent S15 و simulator، desktop/mobile RTL/LTR به قدر ریسک. query counts 1/40 card، cart growing و seller skew؛ V12 scale فقط با داده واقعی مجاز، p95 فقط measured؛ عدم اندازه‌گیری NOT_MEASURED. 
- ابتدا counterexample، اصلاح، targeted rerun. یک اصلاح تجمیعی و rerun متاثر پس از matrix نهایی؛ Graphify update offline یکبار بعد source changes. نه اویدنس انبوه، نه screenshot بی‌هدف، نه graph artifacts یا secrets. نتیجه فقط manifest/جدول مختصر testId، Edition، command، SHA، PASS/FAIL/SKIP/BLOCKED/NOT_RUN و حداقل proof/hash ضروری طبق standard.
- قبل حد نصاب chat commit/push fast-forward به همین branch، verify remote SHA؛ هیچ تغییر خارج scope. READY_FOR_ARCHITECT_REVIEW تنها با گیت‌های اجباری PASS، 8 AQ، دو Edition و cleanup/recovery معتبر. اگر access/security/owner dependency واقعی باقی ماند PARTIAL/BLOCKED دقیق پس از اتمام کار مستقل، SHA گزارش شود. STOP_FOR_ARCHITECT؛ worker ACCEPT صادر نکند. S16 خودکار شروع نشود.

مراجع immutable: [S14 plan](../TOOBA-PROMOTION-S14-COMPOSITION-CLAIMS/plan.md)، [S14 review](../TOOBA-PROMOTION-S14-COMPOSITION-CLAIMS/ARCHITECT-REVIEW.md)، [S15 plan](../TOOBA-PROMOTION-S15-CART-CHECKOUT-V2/plan.md)، [S15 matrix draft](../TOOBA-PROMOTION-S15-CART-CHECKOUT-V2/ACCEPTANCE-MATRIX-DRAFT.json)، [merge review](../TOOBA-PROMOTION-S15-CART-CHECKOUT-V2/ARCHITECT-REVIEW.md).
