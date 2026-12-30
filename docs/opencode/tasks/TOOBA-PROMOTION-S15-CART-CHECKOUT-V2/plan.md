# S15 — اتصال واقعی موتور کمپین به Cart و Checkout V2

| مشخصه | مقدار |
|---|---|
| Task-ID پیشنهادی | TOOBA-PROMOTION-S15-CART-CHECKOUT-V2 |
| Parent | TOOBA-PROMOTION-S11-S17-COMPLETION-PLAN.md / S15 |
| Branch integration | architect/s11-f04-f09-parallel |
| Expected source-base | 6afe720caa43544e9e4d84fdfe253dc8dfc7ad68 |
| وضعیت | ARCHITECT_ROADMAP — SOURCE_AUDITED / آماده برنامه‌ریزی دو lane؛ نه صدور پذیرش یا فعال‌سازی |
| دامنه | Cart preview/checkout payment-draft، quote و قبول قیمت، gift/coupon، selection ارسال/پرداخت، simulator واقعی و shadow |
| ریسک | Critical: قیمت/موجودی/حریم کوپن، actor/seller/edition، stale quote، retry و double charge |
| تیم S15 | یک معمار + ایجنت ۱ (S15-CART-CHECKOUT) + ایجنت ۲ (S15-PROMOTION-SIMULATOR)، همزمان فقط برای این مرحله |

ممیزی مبنا و دلایل دقیق هر تغییر: [SOURCE-AUDIT.md](SOURCE-AUDIT.md). فایل‌های S14 و نقشه مادر تغییر نمی‌کنند. این برنامه مجوز شروع S16، اجرای migration/DB غیرمجاز، اقتصادی‌کردن مسیر یا تغییر AGENTS عمومی نیست. **تکمیل سورس مستقل ≠ پذیرش معمار ≠ مجوز rollout.**

## ۱. هدف قابل مشاهده و سیاست‌های قطعی

خریدار سبد واقعی را تغییر می‌دهد؛ سرور روی کل سبد (partitionهای معتبر، نه هر line مستقل) محاسبه می‌کند؛ هدیه ممکن را با هویت واقعی انتخاب و کد را به‌صورت امن اعمال می‌کند؛ انتخاب مقصد/گروه ارسال و روش پرداخت منجر به quote تازه می‌شود؛ مشتری جمع نهایی را می‌بیند و همان نسخه را صریح قبول می‌کند. اگر هر input معتبر، قیمت، policy/generation، ظرفیت، stock، quote یا selection در فاصله تا کلیک نهایی عوض شود، مبلغ جدید با توضیح عملیاتی نمایش داده و تأیید جدید خواسته می‌شود؛ هیچ سفارش/رزرو/پرداخت ناخواسته. شبیه‌ساز مدیریت با همان evaluator server و context جداگانه read-only، نتیجه/دلایل/تخصیص مجاز را برمی‌گرداند.

- S12 eligibility + S13 reward math + S14 single-winner/funding/capacity/claim/accepted facts/receiptها reuse؛ موتور front یا backend دوم ممنوع. Merchandising base price و economic campaign تفکیک، Pricing/Tax/Shipping/Payment/Inventory و Order صاحبان fact خود.
- **COMPOSITION_DEFERRED_UNTIL_OWNER_APPROVAL**: MaximumStack=1، تنها Best/NoPriority یا First/ExplicitOwnerOrder مطابق policy واقعی، چند مزیت یک کمپین ممکن. هیچ checkbox/stacking toggle، policy override یا path فعال‌ساز جدید حتی برای admin. P35 را به عنوان multi-campaign PASS نزنید.
- فقط اقلام/روش/selection واقعی و authorized. عدم قطعیت، owner approval غایب، stock/quote قدیمی، resource limit یا ambiguous verifier = حالت نامعتبر/در انتظار، نه صفر یا موفق. NoEligible فقط نتیجه کامل کسب‌وکار، نه خطای شبکه/function.
- quote read-only؛ coupon binding فرمان explicit با rate limit جدا؛ acceptance/intent فقط در مسیر Order با actor معتبر. هیچ رزرو/consume/release در reprice/read/simulator; S15 source handoff به S14 coordinator، lifecycle اجرا/compensation مالی/S16 جدا. در DEV کنترل‌شده، گیت safety و پیش‌نیازها قبل از اثر عملی؛ Production و approval خاموش بمانند.
- currency/decimal quantity بر مبنای minor unit و scale معتبر از مالک، rounding canonical؛ no client float arithmetic. Checkout جاری single-currency (mixed-cart gate موجود حفظ)، partitionهای جدا را نمی‌چسبانیم. مالیات tax-exclusive وارد Tax owner پس از تخصیص کالا؛ shipping discount فقط گروه منتخب، هدیه/credit/points به پول فرضی تبدیل نشوند.
- Legacy schema0 سازگار و مسیر recovery سفارش قدیمی بدون تغییر معنا؛ V1/V2 mutually exclusive، shadow read-only؛ در V2 pending/unknown هرگز fallback. تنها تصمیم صریح policy و mode مبتنی بر سرور مسیر legacy را انتخاب می‌کند، نه خطا یا toggle UI.

## ۲. معماری هدف (مرز ثابت دو lane)

```
Cart routes/events ── Cart owner snapshot/version (A reads; B owns mutation)
  └── Order-owned pre-payment/checkout quote application use case (B)
        ├── Promotion.Contracts V2 additive quote port (A)
        │     └── MediatR query → S12 batch → S13 reward → S14 singleton decision
        │         → exact line/group/gift/currency/funding projection, reason, plan identity
        ├── Pricing/Tax/Shipping/Payment/Inventory owner contracts (B)
        └── authoritative payable + quote identity/hash + expiry / invalidation (B)
              ├── storefront typed API/hook/approved UI (B)
              └── explicit final acceptance → OrderPromotionReserveCoordinator
                    → existing accepted intent/CAS/receipt; NO ambient tx (B)
Admin operational simulator (A) → Promotion module endpoint/authorized scenario query
    → same pure evaluator, scenario-only projection; never accepts/reserves
Protected coupon Apply (A) → owning command / rate / scoped reference
    → B uses only reference in next read-only quote
```

### H0 — قرارداد قفل‌شده قبل از اولین اتصال مشترک

نام پیشنهادی Port افزایشی A: `IPromotionQuoteV2` در `Tooba.Promotion.Contracts/Checkout/V2/`؛ موجود `IPromotionEvaluationV2` را با پول یا status جعلی overload نکند. A و B ابتدا نام‌گذاری/shape را در یک commit فقط Contract+contract-tests freeze کنند (اگر نام مناسب موجود پیدا شد آن را قبل H0 جایگزین کنند، نه دو interface). B مصرف‌کننده همین DTO است؛ نام endpointهای زیر پیشنهاد اجرایی در مالک module هستند، نه ادعای مسیر موجود یا public route برای internal claims.

| پیام/مسیر | قرارداد مشترک |
|---|---|
| Promotion economic proposal/read | cart locator + expected cart version + server-resolved verified scope/actor/context + shipping selection revision + canonical payment method reference + protected coupon ref + exact gifts؛ immutable terms/current policy/window؛ no browser monetary values, no approval claim. Mode Storefront یا AdminScenario server-side و با permission، نه user boolean. |
| نتیجه Promotion | variant discriminated: NoEligible / ChoiceRequired / IncompleteFacts / PolicyBlocked / RepriceRequired / ResourceLimit / Quoted (نام wire نهایی H0). Quoted فقط اگر full candidate set + authoritative facts و policy اجازه proposal دقیق دهد. planId/accepted-plan material fingerprint (canonical S14)، campaign/revision، deterministic allocations per stable line/group/currency/quantity، gift offers/bundles + eligibility، funding فقط role-appropriate، expiry/time/reference/revision؛ همه read-only. اگر گیت پذیرش/مالی ناقص، quote نهایتاً غیرقابل‌قبول/غیرقابل‌پرداخت؛ هیچ payable جعلی. |
| Order quote/read (B) | از endpointهای موجود Order /checkout/preview و /cart/{cartId}/payment-draft، سازگاری wire حفظ؛ برای V2 از POST body typed versioned مسیر مالک در صورت نیاز استفاده شود تا اطلاعات حساس در query نشود. quote locator + version + opaque fingerprint/expiry + item/shipping/tax totals/discount/final payable، reasons/choice state و canAccept فقط سرور. quoteId locator نه auth. Cart snapshot ownership read; authoritative amounts از ownerها. |
| Coupon Apply/Remove (A API، B client) | پیشنهاد POST /v1/storefront/promotion/checkout/coupon (مسیر نهایی در freeze) با cartId/version و raw code فقط body یک‌بار، actor/session server-side، no echo؛ response opaque protected ref + expiry/status. Rate/subject/key/owner proof موجود. Remove reference را دیگر مصرف نکند؛ semantic revoke فقط در مالک و در صورت نیاز به scope جاری. No raw coupon in storage/URL/log, no probe leak. |
| Admin simulator (A) | پیشنهاد POST /v1/admin/promotions/{campaignId}/simulate، exact persisted draft/revision یا published campaign با scope/authorization و scenario inputs صریح (فرضی/واقعی جدا)، IDها معتبر، زمان فرضی فقط server scenario؛ no write/reserve/claim/seller consent. خروجی read-only یک evaluator؛ سناریوی فرضی هرگز active quote/acceptance token نیست. |
| Price acceptance/final-click (B) | نسخه‌دار server fingerprint/quoteId، cartId/version، selection revision و canonical method و gift/coupon reference، idempotency key؛ UI فقط «همین قیمت را قبول دارم». canonical hash شامل deployment/edition/tenant/store/market/channel/actor/customer/cart/version، currency scale، pricing/offer/qty/seller، campaign revision + policy + generation + allocation + gift terms/stock proof + shipping group/rate/destination/revision + payment id + protected ref + Tax/payable/validity. دو fingerprint: plan متعلق Promotion و final payable متعلق Order؛ bind و verify هر دو، نه مقایسه کل مبلغ فقط. |
| پذیرش پایدار | «quote پیش از قبول» ساخت plan/hash pure؛ «پس از قبول» Order server stable operation/claim/checkout identity و actual material proof را می‌سازد، same exact plan replay از OrderPromotionReserveCoordinator.AcceptAsync و سپس ReserveAcceptedAsync. endpoint نهایی Order باید thin باشد و مسیر handler/Result/validation واقعی (CQRS) را مصرف کند؛ direct composer موجود مبنای رفتار است نه مجوز bypass handler برای مسیر V2 جدید. Producer معتبر باید واقعی و owner-approved باشد، projection امضاشده prior S14 خوانده و کنترل شود؛ هیچ چرخه‌ای که بدون acceptance quote نسازد یا self-sign شود. A مالک canonical plan/verification/projection DTO و reader Promotion است؛ B مالک actual checkout/payable/material producer و durable acceptance در Order است؛ approval signer و financial subject فقط از owner مجاز، نه A/B یا UI. A از B فقط از طریق Order.Contracts read/verified facts می‌گیرد؛ proposal hash و final payable hash با purpose/version جدا، سپس exact binding در acceptance. اگر مستندات امضاشده نیازمند policy تجاری جدید شدند، آن قسمت BLOCKED_DEPENDENCY بماند. اگر gate owner facts/approval غایب، quote/intent قابل commit نیست و کدنویسی مستقل بقیه ادامه می‌یابد. |

H0 response mapping typed Result/semantic error بر اساس catalog واقعی، HTTP conflict برای stale/changed intent طبق الگوی مالک، denial عمومی بدون leak. No raw code, HMAC key, signed owner envelope, protected payload، private seller funding or diagnostics در DTO/browser. Unknown success ممنوع؛ receipt durable برای retry. حفظ API legacy بدون پذیرفته‌کردن schema1 توسط V1.

## ۳. مدل همکاری دقیق: دو ایجنت، یک شاخه ریموت، یک قرارداد

### نام ثابت و فرمان شروع مالک

- **ایجنت ۱ — `S15-CART-CHECKOUT`** (Lane B): Cart / Checkout / Storefront، زیرمرحله‌های S15-07 تا S15-13. فرمان مالک: «ایجنت ۱ شروع کن».
- **ایجنت ۲ — `S15-PROMOTION-SIMULATOR`** (Lane A): Promotion Core / Coupon / Admin Simulator، زیرمرحله‌های S15-01 تا S15-06. فرمان مالک: «ایجنت ۲ شروع کن».
- S15-00 و S15-14 مشترک و تحت مسئولیت معمار؛ رسید صدور/پذیرش مستقل محفوظ. نام Lane A/B در قرارداد و ماتریس قبلی تغییر معنی نمی‌دهد. شروع یک ایجنت مجوز تغییر مسیرهای ایجنت دیگر نیست. هر دو می‌توانند مستقل precheck و کار غیر وابسته را آغاز کنند؛ H0 قفل فنی مشترک است.

| Lane | ایجنت ۲ — S15-PROMOTION-SIMULATOR (A) | ایجنت ۱ — S15-CART-CHECKOUT (B) |
|---|---|---|
| محدوده انحصاری | src/backend/Modules/Promotion/**؛ src/frontend/features/admin-promotions/**؛ مسیر admin/promotions و lib/i18n/promotion-* مربوط به همین feature؛ تست‌های همین owner | src/backend/Modules/Cart/** و Order/**؛ Shipping/Payment صرفاً owner contract/adapter کوچک ضروری و تست مرتبط؛ src/frontend/app/storefront/**، app/cart/**، app/shipping/**، app/payment/**، app/checkout/** و i18n storefront مربوط |
| شاخه تحویل ریموت هر دو | `architect/s11-f04-f09-parallel` | `architect/s11-f04-f09-parallel` |
| Worktree مستقل (نام محلی پیشنهادی) | `s15-agent-2-promotion-simulator` | `s15-agent-1-cart-checkout` |
| مالکیت interface | A مالک Promotion.Contracts و H0؛ B فقط consume، تغییر درخواست از B به A | B مالک Order/Cart Contracts و shipping/payment selection contract؛ A فقط consume، تغییر درخواست از A به B |
| ممنوع | foreign internal layers، Order process یا shared storefront، fake approval/key/producer، UI طراحی جدید | هیچ تغییر Promotion Domain/Contracts/DI و هیچ calculator جدید در UI یا Order، raw coupon یا fallback |
| خروجی | quote واقعی pure + protected coupon + read-only shadow + operational simulator + targeted tests | cart mutation/selection→quote + accepted payable/checkout revalidation + real handoff + targeted tests |

1. هر دو از آخرین HEAD شاخه معمار **پس از commit این برنامه** در worktree/index مستقل شروع کنند؛ یک remote branch مشترک، نه دو remote branch؛ Git اجازه checkout همزمان یک local branch در دو worktree را نمی‌دهد، بنابراین detached HEAD یا local-only work refs یکتا استفاده شود. SHA مبنای سورس محفوظ. AGENTS و fenced lane runner مطابق repo؛ Graphify offline orient هر دو قبل raw search. هیچ shared index/file edit، stash/reset/force، merge به main/cloud ممنوع.
2. شروع همزمان: A00/B00 precheck و مسیرهای مستقل؛ A اول H0 قرارداد Promotion را در کامیت کوچک push کند؛ B در همان زمان audit/Cart state، owner fact resolution، shipping/payment و تست‌های مستقل را انجام دهد. سپس ایجنت ۱ (B) آخرین HEAD مشترک حاوی commit H0 را fetch و کار اختصاصی خود را با آن همگام کند؛ dependent integration تا H0 compile نشود. اگر B port مالک لازم دارد B commit کوچک counterpart را منتشر می‌کند؛ A فقط آن را مصرف می‌کند. No placeholder provider به‌عنوان production.
3. پس از H0، هیچ تغییر uncoordinated contract؛ موارد minor در owner همان lane، درستی نیازمند قرارداد مشترک از طریق یک تغییر versioned و اطلاع هر دو. مشترک unavoidable: central registry/Host config/global tests فقط **معمار در ادغام ترتیبی روی شاخه مشترک** با diff دقیق یا واگذاری تک‌مالک، نه همزمان دو agent. بی‌دلیل Host business endpoint یا تغییر .csproj/guard مشترک ممنوع.
4. سلامت پیشرفت: هر slice منطقی با commit کوچک متعلق به ایجنت و SHA؛ فقط یک publish lane در هر لحظه با lease runner res:git-index/res:git-ref/res:git-remote طبق AGENTS. پیش از push، fetch HEAD ریموت و بررسی parent/path ownership، rebase/cherry-pick فقط commitهای خود روی HEAD فعلی در worktree ایزوله، conflict واقعی به تک‌مالک اعلام؛ تغییرات همکار هرگز overwrite نشود. push fast-forward به ref مشترک (خروجی HEAD و تطابق ریموت را ثبت کند)، عدم force و عدم merge commit غیرضروری. اگر ریموت جلو رفت، fetch و reconcile و retry نوبتی، نه push کور. مشکلات compile/endpoint/validator/DI معمول در scope مستقل رفع شود؛ فقط access/security/حکم کسب‌وکار واقعی escalation و ادامه safe slice. هر ایجنت یک گزارش نهایی مختصر شامل commits/changed paths, test results, unmet dependencies؛ نه evidence انبوه.
5. H1 = contract + pure evaluator/coupon test/API ready؛ H2 = B wired cart/checkout + A simulator integration؛ H3 = بازبینی معمار از HEAD مشترک پس از تحویل هر دو lane، تطبیق commitهای ایجنت ۱ و ۲، کنترل دقیق diff مالکیت و قرارداد؛ بدون merge بین شاخه‌های ریموت، بدون force، no main/Cloud merge. فقط سپس build/integrated matrix در مالک runner و one offline Graphify update. final candidate SHA به owner داده شود.
6. no intermediate owner approval برای مراحل عادی؛ **یک پذیرش نهایی مستقل** پس از source integration (و environment/runner gate if available). پذیرش/rollout S14/S15 همچنان گیت واقعی الزامی. کامیت اختصاصی ایجنت که روی HEAD/ancestry ریموت مشترک تأیید نشده، تحویل محسوب نمی‌شود.

## ۴. ۱۵ زیرمرحله یک تسک، معیار خروج دقیق

| SL | Lane | ورودی → اقدام اجرایی (owner paths) | معیار خروج / REQ |
|---|---|---|---|
| S15-00 | مشترک؛ معمار | preflight SHA، Graphify query، OpenSpec و S14 gate ledger، قرارداد H0 و path map، requirement/test IDs، fixture فقط authorized | قرارداد freeze با SHA واقعی، شواهد قبلی حفظ؛ هیچ economic gate تغییر نکند. REQ-01 |
| S15-01 | ایجنت ۲ (A) | Promotion.Contracts/V2 additive quote/response، Application query/validator/Result، endpoint registration/DI به سبک owner | types/status/version و no-write/no-sensitive wire؛ compile contract؛ H0 commit اول. REQ-02 |
| S15-02 | ایجنت ۲ (A) | طراحی pure projection از CampaignRewardBatchReader + S14 selection/accepted-plan policy، price proof & all candidates؛ cart-wide partition | یک evaluator، maxstack=1، exact line/group/gift allocation و minor sums، unknown/limit closed. REQ-03 |
| S15-03 | ایجنت ۲ (A) | accepted-plan quote producer read before acceptance، identity/hash/expiry/current policy، real proof bindings، shadow comparison same input | deterministic hash/revision; missing signed facts blocked; V1/V2 shadow no writes و no fake funding parity. REQ-04 |
| S15-04 | ایجنت ۲ (A) | GiftChoice و protected Coupon command/validator/applier adapter از PromotionProtectedCouponUseCase، scope/rate/key، opaque ref | explicit choice، actual gift/pack identity، no gift recursion/false stock، coupon no raw echo/log، invalid/foreign/revoked closed. REQ-05 |
| S15-05 | ایجنت ۲ (A) | Promotion admin simulator endpoint/authorized query → همان evaluator؛ same input parity، scenario simulation pure | admin role، persisted revision، فرضی واضح و no economic acceptance token، بدون هیچ mutation. REQ-06 |
| S15-06 | ایجنت ۲ (A) | features/admin-promotions operational typed API/hook + reuse approved simulator layout؛ جایگزین unavailable فقط پس از real API؛ design-preview جدا | 8 tab + DS / registry / RTL preserved؛ loading/error/stale/role handled؛ probe/fixtures not production; H1. REQ-07 |
| S15-07 | ایجنت ۱ (B) | Cart snapshot/add/change/remove/merge/auth event، quote ownership orchestration از Cart/Order Contracts، merchandising base untouched | هر cartId/version/customer/currency change invalidate/requote؛ no promotion write into paid lines، no per-line evaluation؛ mixed currency guard preserved. REQ-08 |
| S15-08 | ایجنت ۱ (B) | Shipping projection/selection via captured group/revision & goods echo؛ owner read authoritative rate/dest؛ Payment contract canonical selectable id | P24/P25/P28/P30 re-evaluate؛ unknown shipping/payment no charge/discount; exact group/rev/method, invalid stale selection blocked. REQ-09 |
| S15-09 | ایجنت ۱ (B) | Order StorefrontCheckoutService/CheckoutDirectory quote refactor seam؛ single batch evaluator H0 → line/group allocations → canonical Tax owner → payable | use V2 monetary projection once، no V1 additive، preserve legacy schema0 + tax error/rounding, authoritative sums، read-only draft. REQ-10 |
| S15-10 | ایجنت ۱ (B) | Order payable envelope quote identity/hash/TTL, explicit acceptance + stale version/price/stock/policy/generation/selection/gift/coupon | rejection/reprice no reservation/payment/order؛ stable hash same material no double confirm; user sees changed payable then accepts fresh. REQ-11 |
| S15-11 | ایجنت ۱ (B) | typed storefront cart/shipping/payment APIs and feature state hook/controller؛ latest-wins, clear changed actor/cart; pick gift, apply/remove coupon A API | server totals render، preserve geometry, single pending state, back/remount/error/retry، privacy + DS + languages؛ no client arithmetic. REQ-12 |
| S15-12 | ایجنت ۱ (B) | /payment cart-centric final click (StartPaymentComposer) → revalidate quote before commit; stable identity/AcceptedPromotionIntent/Coordinator + existing durable receipt, nonambient | exact accepted plan and final payable binding; same key/material replay، changed key/material conflict، unknown recover primary؛ no side effects until required gates satisfied. REQ-13 |
| S15-13 | ایجنت ۱ (B) | legacy checkoutId/recovery compatibility؛ shipping/submit/start-payment entrances and anti-bypass guard؛ actual shipping/payment draft UI integration؛ focused test and no duplicate requests | all old entrances honor same authority or reject V2, no bypass/retry/charge duplication, unrelated legacy behavior preserved. H2. REQ-14 |
| S15-14 | معمار + هر دو | host/service resolution path, independent merge diff, source check/guards, cross-lane parity, combined acceptance matrix/code SHA, offline Graphify refresh once | S15 SOURCE_SCOPE_COMPLETE only when all source work done؛ final runtime ACCEPT separate after real matrix+AQ؛ economic activation not authorized. REQ-15 |

## ۵. اجرای آزمون با حداقل ابزار و حداکثر پوشش لازم

Draft mapping (پیش از production به immutable contract حاکمیت موجود تبدیل و schema/REQ/test ids را پیش‌بررسی کنید): [ACCEPTANCE-MATRIX-DRAFT.json](ACCEPTANCE-MATRIX-DRAFT.json). این فایل نقشه ریسک/سناریو است، **نه** نتیجه تست، receipt یا ماشینی gate اجراشده. برای صدور رسمی طبق Delivery Method، Task/MATRIX و criteria دقیق و gate input معتبر قبل از dispatch ثابت شود؛ اگر owner اجرای فقط سورس را انتخاب کند، وضعیت پذیرش همچنان NOT_RUN.

- A: runner روی owned Promotion targeted tests (existing PromotionCheckoutAssessmentTests، PromotionClaimV2ContractTests، CampaignCompositionGateTests، PromotionOwnerAcceptedCaptureTests، existing reward/choice/selection tests + focused tests precisely matrix)؛ simulator role/query/mapper و mount واقعی. نه اجرای کل suite در هر commit.
- B: CartEligibilityAccessTests، CartMulticurrencyTests، CartPresentationAndErrorTests؛ Order StorefrontCapturedCouponParityTests، CapturedCheckoutGateTests، StorefrontPaymentDraftTests، StorefrontStartPaymentComposerTests، OrderPromotionReserveCoordinatorTests، OrderPromotionReserveGatewayTests و relevant Payment/Shipping owner cases؛ FE storefront-cart.mount.test، checkout-api، shipping-captured-revalidation، payment-page/handoff and relevant typed client state. Assert actual owner call, not source regex as behavior. Backend guard tests مربوط و frontend `npm run test:architecture` در مسیر src/frontend؛ `npm run test:promotion-i18n` از prebuild و typecheck; critical storefront فقط اگر shared critical surfaces تغییر کرد. No graph baseline/guard weakening.
- مرحله ادغام: one final changed-project backend build/DI، one final frontend build (typecheck separately فقط coverage لازم)، one connected HTTP proof واقعی روی هر دو Edition و authenticated customer (guest فقط behavior موجود و V2 fail-closed). Browser حداقلی لازم مطابق parent S15: مسیر واقعی cart→gift/coupon→shipping→payment-method→accept/reprice و simulator روی approved routes، desktop/mobile RTL/LTR در حد ریسک. انجام در DEV مجاز و واقعی؛ عدم دسترسی به runner = NOT_RUN، بدون evidence جعلی. مرورگر اضافه/اسکرین‌شات تکراری/اجرای کل repo لازم نیست، اما gate اجباری حذف نشود.
- DB/financial mutation: تنها fixture کنترل‌شده/rollback-only در DEV واقعی پس از اجازه و migration eligibility؛ prove no quote side effects و no order/reserve/charge on stale/unknown. برای claim replay/changed intent/concurrency همان provider واقعی/SQL و receipt موجود را reuse؛ V01–V13 S14 فقط گپ‌های لازم با run/provenance واقعی، نه بازسازی همه تست‌ها از صفر. خطای انتقال و retry دقیق را از success فرضی تفکیک کنید.
- Scale: batches برای candidate/fact/quote; query counts بر حسب cart lines/group/candidates و 40-card batch، no per-item V2 query یا N+1 جدید؛ representative Marketplace seller skew و SingleStore، p95 cart <100ms و checkout eval <150ms فقط **اهداف برنامه‌ریزی غیر مصوب/اندازه‌گیری‌نشده** طبق canonical §11؛ نه شرط جعلی PASS. Missing benchmark = NOT_MEASURED; preserve S12/S13 performance gaps.
- معماری AQ-01 registry و no technical UI copy (MessageBox/Toast موجود، آرایش RTL و LTR)، AQ-02 Domain/Application/Contracts/Infrastructure/Endpoints، AQ-03 owner API/hook/render، AQ-04 MediatR+typed Result+validators / no read writes، AQ-05 Design System reuse، AQ-06 canonical paths/namespace، AQ-07 LOC/guards (new <=800 و oversized shrink-only طبق baseline؛ فایل 795-line رشد نامجاز نکند)، AQ-08 Contracts-only / clean Host. گیت‌های لازم PASS واقعی یا N/A موجه؛ هیچ FAIL/NOT_RUN قابل تبدیل به ACCEPT نیست.

## ۶. وابستگی‌های واقعی و تصمیم پایان

| گیت | اگر در اجرا فراهم نیست | ادامه مستقل |
|---|---|---|
| S14 runtime acceptance/owner-approved policy, owner facts, keys, real publisher/consumer/TTL/calendar | ECONOMIC_EXECUTION_BLOCKED، no actual reserve/charge; عدم جعل issuer/signature/approval | quote read-only، UI/API mapping، contract tests، simulator scenario، selection/lifecycle checks با گیت سالم |
| Gift bundle/stock, funding, reversal, tax/shipping policies و owner contract | عدم نمایش مزیت قطعی یا reserve؛ وضعیت dependency / unsupported | سایر reward/quote modes allowed، no cash conversion |
| Deferred Wallet/loyalty/referral، choose-N digital/service، multi-campaign | همچنان disabled/gated | هیچ توسعه خارج از scope؛ S16/S17 فقط با authority مشخص |
| Owner runner Graphify/DB/Browser unavailable | NOT_RUN / no ACCEPT | تمام سورس مستقل، commit و review remote؛ اجرای الزامی به مجری مجاز انتقال |

**تعریف خروج S15:** ۱۵ substep با commitهای واقعی A+B، diff مستقل و AQ source review، قرارداد واحد و مسیر محصول بدون fake/fallback، no multi-campaign، receipt واقعی runner برای هر mandatory matrix یا فهرست دقیق موارد BLOCKED/NOT_RUN، no hidden debt. تنها یک review نهایی؛ اگر runtime هنوز باز است SOURCE_SCOPE_COMPLETE فقط برای سورس واقعیِ تکمیل‌شده، نه قبول اجرایی. S16 و تغییر وضعیت rollout خودکار شروع نمی‌شوند.
