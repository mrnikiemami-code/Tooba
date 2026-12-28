# S14 | نقشه اجرایی ترکیب مزایا و دفتر تعهدات Promotion

| مشخصه | مقدار |
|---|---|
| Task-ID | TOOBA-PROMOTION-S14-COMPOSITION-CLAIMS |
| Parent | TOOBA-PROMOTION-S11-S17-COMPLETION-PLAN.md / S14 |
| Branch | architect/s11-f04-f09-parallel |
| Expected-Base / مبنای ممیزی | 0dfc1ae20513327cff819863f616e67a75b04910 |
| وضعیت | IN_PROGRESS · S14-01 PARTIAL_SOURCE · ECONOMIC_EXECUTION_BLOCKED |
| دامنه | Backend ماژول Promotion، قرارداد Checkout/V2، persistence محلی و تست‌های مرتبط |
| ریسک | بحرانی مالی، تراکنش هم‌زمان، محرمانگی کوپن و جداسازی فروشندگان |

این فایل مرجع واحد طراحی، ترتیب اجرا و پذیرش S14 است. مجری از HEAD شاخه مجاز شروع کند، تغییرات نسبت به Expected-Base را بررسی و در همین فایل ثبت کند. کد اجرایی در این تحویل تغییر نکرده است. پذیرش S12 و S13، مجوز migration و انتشار اقتصادی از این سند حاصل نمی‌شوند. معمار فقط GitHub را بررسی کرده است. شواهد اجرای واقعی باید از runner مجاز بیایند.

## ۱. شواهد ممیزی و اثر تصمیم‌ها

مسیرهای کوتاه زیر نسبت به src/backend/Modules/Promotion/Tooba.Promotion.* هستند. D یعنی Domain، A یعنی Application/Promotions، I یعنی Infrastructure، C یعنی Contracts و T یعنی Tests. نام‌های پیشنهادی در بخش‌های بعد قراردادی برای پیاده‌سازی آینده هستند. مستند قدیمی در صورت تعارض با تصمیم متأخر مالک تقدم ندارد.

| مرجع واقعی در مبنا | یافته | الزام S14 |
|---|---|---|
| A/PromotionDecisionEngine.cs، C/Checkout/CheckoutPromotionContracts.cs | مسیر خطی قدیمی بر حسب Priority و Exclusive/Stackable با CouponCode و callback مصرف کار می‌کند | حفظ wire و schema 0. هیچ جمع، fallback یا اقتباس بی‌صدای اولویت V1 برای V2 |
| I/DependencyInjection/PromotionModule.cs، I/Directories/OpenPromotionUseCaseGuard.cs و DeferredPromotionRedemptionLedger.cs | guard قدیمی CompletedTask و CanRedeemAsync همیشه true است. هر دو در DI ثبت شده‌اند | مسیر V2 باید بدون این دو وابستگی باشد. regression اجباری با guardهای قدیمی که در صورت فراخوانی تست را fail می‌کنند |
| A/Commands/CampaignContractCommands.cs و I/Directories/CampaignContractStore.cs در TransitionAsync | confirm مواد را فریز می‌کند. published/active پلتفرم نیازمند مشارکت صریحاً رد می‌شود. مراجع و PublishBlockers/ActivationBlockers جدا هستند | اتصال بررسی انتشار به همین transaction، حفظ تمام ردهای فعلی. وضعیت active به‌تنهایی مجوز claim نیست |
| D/Aggregates/CampaignContractRevision.cs و D/Policies/CampaignContractFingerprint.cs | CombinableWithCampaigns در نسخه و اثرانگشت وجود دارد. RewardSnapshot به تنهایی حامل این flag نیست | خواندن دسته‌ای از همان revision دقیق، عدم استنتاج از legacy rule یا draft. flag گمشده مجوز ترکیب نمی‌دهد |
| I/Directories/CampaignContractStore.Reward.cs و CampaignRewardSnapshotReader.cs | کد کوپن در payload حذف شده و HasCoupon حفظ می‌شود. فقط RuleCount=1 با احراز کامل مجاز است | کد از payload بازیابی نشود. قرارداد چندقانونه یا فاقد قانون به مسیر reconfirm برود. هیچ انتخاب first rule |
| A/Ports/ICampaignRewardBatchReader.cs، I/Directories/CampaignRewardBatchReader.cs و CampaignRewardExecutionGatePolicy.cs | Status، RequestStatus، Eligibility، Facts، Terms، hash، proposalهای مستقل، LimitProposal و CostProposals موجودند. targeted gift read دامنه محدود دارد | تبدیل صریح به داده انتخاب، حفظ دلایل و هر دو نوع gate. داده targeted جای کل سبد را نمی‌گیرد. هیچ sum-all |
| D/Aggregates/CampaignLimitsAuthoring.cs و I/Persistence/CampaignContractMapping.cs | limited با مبلغ null در shape قدیمی قابل ذخیره است. coupon_code در limits فعلی متن است. D/Policies/CampaignRewardLimitPolicy.cs ظرفیت نامعلوم را رد می‌کند | در admission و publish دوباره اعتبارسنجی شود. هیچ تبدیل null به unlimited یا انتقال متن به دفتر. برخورد با داده پیشین در §۸ |
| D/Policies/CampaignRewardOrderCapPolicy.cs | پیاده‌سازی فعلی selected order را می‌خواهد. فقط درصدهای قابل تقسیم قابل کاهش‌اند | مصرف ApplyOrderCap با ترتیب اثبات‌شده، محاسبه مجدد و کنترل نهایی. قیچی‌کردن مبلغ fixed، هدیه یا بسته ممنوع |
| I/Persistence/PromotionDbContext.cs، CampaignWorkspaceTransaction.cs و Migrations | آخرین migration در این شاخه 20261227110000_CampaignRewardSnapshots است. جدول claim و movement جدید در مدل مشاهده نشد | تغییر رو به جلو در schema خود Promotion. از transaction و outbox فعلی استفاده شود. PromotionOperation فقط خطا را به Result نگاشت می‌کند |
| S13 plan، وضعیت زنده AO و اصلاح‌های پس از AN | ۴ مورد P0، ۹ مورد P1 و ۱ مورد P2 در سورس اصلاح شده‌اند. تغییر R14 در 1be657a56f خواندن تکراری freeze/recovery را حذف کرده است. اجرای واقعی تأیید نشده | مبنا را به AN برنگردان. پیش از پذیرش یکپارچه، R14 در محدوده S13 با fixture recovery و کنترل تعداد فراخوانی تعیین تکلیف و regressionهای R01–R13 اجرا شوند |

مراجع تصمیم‌ها در ریپو عبارت‌اند از docs/architecture/COMPOSABLE-PROMOTION-ENGINE.md به‌ویژه §§5, 11, 23، اسناد docs/opencode/tasks/TOOBA-PROMOTION-P0-HERMES شامل final-design/FINAL-DOMAIN-DESIGN.md §§1–4 و 8 و جداول 08 و 09، TOOBA-S11-A-ITEM-SCOPE-REFACTOR/OWNER-LIMITS-FORM-FINAL.md §§3–7، TOOBA-PROMOTION-S11-OPERATIONAL-CLOSURE/s11-contract.json، برنامه S12 و برنامه S13. Decision B برای Checkout/V2 لازم‌الاجراست. AGENTS.md و TOOBA-DELIVERY-ASSURANCE و ARCHITECT-QUALITY-GATE و skill بک‌اند بر اجرای بعدی اعمال می‌شوند.

## ۲. تصمیم‌های معماری و مالکیت

### REQ-01 | مرز سرویس و مجوز

- مالک یگانه انتخاب، حساب ظرفیت، coupon redemption و دفتر claim ماژول Promotion است. موتور دوم، پروژه جدید، سرویس مستقل، DB مشترک، join روی schema دیگر یا distributed transaction اضافه نشود. Domain سیاست خالص و state machine، Application هماهنگی مورد استفاده، Infrastructure خواندن/نوشتن و اتصال به Contracts، Host فقط composition.
- مسیر جدید C/Checkout/V2 با namespace متناظر. دو port جدا به نام IPromotionEvaluationV2 و IPromotionClaimsV2 تعریف شود. adapter در I/Adapters درخواست را با ISender به handler واقعی می‌دهد. A/Queries، A/Commands، A/Ports و A/Models در ساختار موجود. سیاست‌های خالص در D/Policies و D/ValueObjects، aggregate در D/Aggregates و mapping در I/Persistence. ثبت scoped در I/DependencyInjection/PromotionModule.cs. هیچ اشاره خارجی به Domain یا DbContext. evaluator مصرف‌کننده مستقیم handler دیگر نیست.
- از CommerceContext معتبر و StoreCommerce همان درخواست استفاده شود. Marketplace با Tenant=null و اتصال deployment، SingleStore با TenantId رشته‌ای فعال و اتصال دقیق همان tenant. در جدول تجاری tenant_id نساز. کلیدهای خارج DB، idempotency و job به namespace پایدار همان deployment/edition/tenant/store محدودند. hostname، هدر، locale، market یا seller مرجع اتصال نیستند. عوض شدن context در هر مرز I/O عملیات را بی‌اعتبار می‌کند. یک DbContext برای هر scope، بدون EF موازی.
- IPromotionClaimAuthorizer در A/Ports و adapter در I، منبع actor و service capability از context احرازشده و مالک use case. Checkout فقط reserve برای checkout خودش، Order فقط commit/release برای سفارش مرتبط، مسئول recovery فقط expire/reconcile همان scope، گزارش فقط مدیر مجاز یا فروشنده برای سهم خود. هیچ token کاربر، boolean یا caller name داخل DTO مجوز نمی‌دهد. admin simulator فقط read است. هر درخواست، حتی replay، ابتدا احراز مجدد و کنترل مالکیت می‌شود. شناسه ناشناخته و بی‌مجوز پاسخ همسان می‌گیرند. اگر قرارداد هویت service/checkout موجود نیست، adapter واقعی اجرا مسدود و تست با fixture محدود انجام شود. هیچ allow-all DI.
- S14 فاقد UI، route عمومی و تغییر V1 است. S15 storefront، simulator، پذیرش quote و انتخاب مشتری را متصل می‌کند. S16 مسئول inventory، مالیات، پرداخت، snapshot سفارش، بازگشت و settlement است. S17 مسئول پذیرش نهایی است.

### REQ-02 | قرارداد داده و نتیجه

| درخواست MediatR پیشنهادی | ورودی از طرف مجاز و کنترل سرور | نتیجه و اثر |
|---|---|---|
| EvaluateCheckoutQuery / EvaluateBatchQuery | CartId، ExpectedCartVersion، انتخاب‌های شناسه‌دار هدیه و روش ارسال/پرداخت، مرجع کوپن محافظت‌شده و mode تعیین‌شده توسط سرور. هویت و سبد از مالک | Result شامل EvaluationId، PlanFingerprint، IntentSchemaVersion، QuoteValidUntil، وضعیت، بخش‌های مستقل ارزی و خطوط تخصیص، دلایل و گیت‌های مجاز. صفر write اقتصادی |
| GetPromotionClaimQuery | ClaimId یا OperationId با identity و checkout binding | آخرین وضعیت معتبر، نسخه، زمان انقضا و رسید مجاز. recovery مستقل از پاسخ اولیه |
| ReserveClaimCommand | OperationId، ClaimId پایدار، CheckoutId، OrderIntentId، cart/version، accepted fingerprint و نسخه policy، انتخاب‌های مورد نیاز برای بازخوانی | رسید یک reservation سراسری برای همه campaignهای انتخاب‌شده همان checkout/ارز، یا رد کامل |
| CommitClaimCommand | OperationId، ClaimId، ExpectedClaimVersion، OrderId و مرجع رخداد نهایی معتبر از Order | تبدیل یک‌باره reserved به consumed، بدون محاسبه مجدد قیمت |
| ReleaseClaimCommand / ExpireClaimsCommand | اولی با expected version و علت typed مجاز، دومی با scope سیستم، ساعت معتبر و batch bounded | آزادسازی دقیق یک بار. terminal status و event id در رسید |
| GetPromotionUsageQuery / ReconcilePromotionClaimsQuery | دامنه مجاز، بازه محدود، cursor پایدار | گزارش خواندنی و کشف عدم توازن، بدون اصلاح خودکار مبالغ |

قراردادهای بین‌ماژولی فقط DTOهای versioned و شناسه‌های opaque هستند. مشتری هیچ amount، priority، seller scope، زمان ارزیابی، remaining، stock، policy یا تصمیم مجاز ارسال نمی‌کند. کلیدهای شناسه‌ها غیرتهی، مجموعه‌ها یکتا و bounded، version مثبت، decimal با precision واقعی و money فقط minor صحیح و checked. مدل مشتری و کاربر به‌صورت سروری به هم وصل می‌شوند. برای مهمان، CartAccess اثبات‌شده الزامی است و سقف وابسته به مشتری بدون شناسه معتبر مسدود است. شناسه کوکی یا IP جایگزین مشتری نمی‌شود.

وضعیت‌های evaluation شامل NoEligible، IncompleteFacts، ChoiceRequired، PolicyBlocked، ResourceLimit، RepriceRequired، Evaluated و Reservable است. Evaluated فقط تشخیص اقتصادی است. Reservable نیازمند تمام مدارک §۳–۶ و صلاحیت واقعی checkout است. command فقط Reserved، Consumed، Released یا Expired را پس از commit پایدار موفق برمی‌گرداند. خطاها با Result و کدهای module در C/Errors و C/Resources با registry واقعی زبان، از جمله stale، capacity، conflict، unauthorized و retryable infrastructure منتقل شوند. failure ناشناخته معادل رد قطعی نیست. خطای تجاری از متن exception استنتاج نشود.

## ۳. مسیر انتخاب قطعی

### REQ-03 | ورودی مشترک و اعتبار

۱. از مسیر مشترک CampaignCartEligibilityReader و CampaignRewardBatchReader یک ارزیابی کامل با زمان UTC واحد بساز. برای انتخاب هدیه، مسیر مشترک داخلی را با نگاشت immutable انتخاب‌های همان cart/version و benefit/row/commitment توسعه بده. batch همه خانواده‌ها باید با انتخاب معتبر دوباره ساخته شود. قرارداد targeted قبلی و محدودیت R09 محفوظ بماند. از بازپخش خروجی ناقص، owner read در حلقه کاندیدا و اجرای دوباره کل موتور برای هر گزینه پرهیز کن.

۲. قبل از تصمیم، RequestStatus، تطابق تعداد و شناسه‌ها، exact owner، revision number، seller role، consent و exclusion/approved replacement، RuleVersion، TermsFingerprint، payload hash، price provenance، scale و زمان را کنترل کن. با یک query دسته‌ای از projection نسخه دقیق، CombinableWithCampaigns و revision metadata را بگیر. برای هر نامزد BenefitId و نوع‌های مورد انتظار را با نتایج و costهای S13 تطبیق بده. تطبیق به چند proposal یک tier دارای هدیه توجه کند. تکمیل همه اجزای مورد انتظار و نبود ردیف اضافی لازم است. null مقدمات اقتصادی با صفر فرق دارد.

۳. False کنار گذاشته می‌شود. Unknown، تعارض اثبات، selection ناقص یا نبود داده‌ای که می‌تواند مجموعه برنده را عوض کند، مانع نتیجه قطعی است. برای هدیه‌ای که انتخاب لازم دارد فقط فهرست مجاز و ChoiceRequired به مصرف‌کننده مجاز برگردد. جایگزینی یا حذف خودکار هدیه ممنوع است. NoEligible فقط پس از ارزیابی کامل و اثبات نبود پیشنهاد مجاز صادر شود. گزینه غیرقابل‌اجرا با رد قطعی ثبت شود. خطای خواندن یا policy نامعلوم موجب انتخاب خودکار گزینه بعدی نمی‌شود.

۴. هر واحد تصمیم یک campaign/revision در partition دقیق currency/scale و مجموعه خطوط مجاز آن است. مقایسه بین ارزها و FX در S14 ممنوع. تا زمانی که Checkout پذیرش‌های مستقل و مرز تعهد هر ارز را تضمین نکرده، checkout چندارزی فقط preview تفکیک‌شده می‌گیرد و reserve کل درخواست رد می‌شود. یک سفارش نباید از دو partition به یک campaign دو بار اعتبار بدهد.

### REQ-04 | مدل تعارض، اولویت و بهترین پیشنهاد

- CampaignCompositionPolicy در Domain تابعی خالص با ورودی immutable CandidateSet، AuthorityFacts، CapacitySnapshot و PolicySnapshot باشد. PolicySnapshot از فهرست versioned و بازبینی‌شده در سرور می‌آید. مقادیر typed، بازه اثر، scope بازار/edition، نسخه، مرجع مصوبه و fingerprint اجباری‌اند. مجری حق ساخت پارامتر پنهان تجاری، فرمول پویا یا مقدار حدسی ندارد. نبود rule مصوب با reason متناظر به PolicyBlocked می‌رسد. رابط واقعی تا تصویب برای آن قابلیت بسته است. fixture فقط در پروژه تست.
- یک کمپین چند مزیت معتبر هم‌زمان دارد. کمپین پیش‌فرض غیرقابل‌ترکیب است. هر عضو ترکیب باید متقابلاً اجازه دهد. مالکیت دقیق منابع با کلیدهای line/quantity slice، bundle revision و component، shipment/group، gift supplier/Offer و grant dimension بررسی شود. تکرار استفاده از جزء یک بسته، مصرف مقدار مشترک بیش از موجود، قیمت قراردادی بدون تقدم مصوب، seller خارج از scope و stacking نامجاز رد می‌شود. جمع demand کالای پولی فقط یک بار برای کل سبد، سپس اجزای هدیه و بسته انتخابی طبق provenance افزوده شود. جزء paid اقتصادی مجدداً به‌عنوان stock جدید شمرده نشود.
- گراف ناسازگاری را با inverted index منابع بساز. دامنه رقابت و max stack فقط از policy مصوب. تمام singletonها و ترکیب‌های سازگار تا عمق مجاز را با DFS ترتیبی بدون تکرار پیمایش کن. حالت جست‌وجو immutable و برگشت‌پذیر، ایجاد همه زیرمجموعه‌ها در حافظه ممنوع. ترتیب پیمایش بر اساس tuple ثابت CampaignId/RevisionId/BenefitId با قالب GUID برابر N و مقایسه ordinal صرفاً برای بازتولید است. این ترتیب معیار برنده نیست. pruning تنها برای ناسازگاری قطعی یا کران بالای اثبات‌شده مجاز است. وابستگی‌های مشترک بودجه/stock اجازه جداسازی زیرگراف بدون اثبات استقلال نمی‌دهند.
- هر مجموعه قبل از مقایسه به‌طور خالص و کامل روی baseline یکسان بازقیمت‌گذاری شود. ظرفیت نامعلوم و tie تجاری حل‌نشده موجب Blocked هستند. معیار مقایسه، تقدم و جدول tie فقط با policy صریح. ارزش هدیه، مبلغ اعتبار یا points بدون سیاست هم‌ارزی در score پولی وارد نشوند. در تساوی نتیجه اقتصادی و تعهد یکسان می‌توان representation یکسان را deduplicate کرد. تساوی مبلغ با تأمین‌کنندگان یا تعهد متفاوت تصمیم تجاری لازم دارد. در test-only policy با هدف بیشترین کاهش قابل‌پرداخت، دو singleton با ۲۰ و ۲۵ و ترکیب مجاز ۳۰، برنده ۳۰ است. تغییر اجازه یکی به false باید ۲۵ بدهد. بدون تأیید objective هیچ‌کدام برنده اعلام نمی‌شوند.
- بودجه عملیاتی invocation را از CampaignRewardWorkBudget گسترش بده. قبل از ساخت index، زوج، شاخه جست‌وجو، تخصیص و evidence هزینه را charge کن. سقف work و bytes از همان settings معتبر. هیچ سقف فنی به‌معنی انتخاب اولین N نیست. اتمام budget کل تصمیم را ResourceLimit می‌کند، بدون winner/claim ناقص. cancellation در هر batch/loop و پیش از write. آزمایش مرز ۴۰ کارت، سبدهای پرکاندیدا و overlap متراکم، بدون N+1 یا recursion نامحدود.

### REQ-05 | محاسبه انتخاب‌شده و آشتی ارقام

۱. ترتیب ثابت §23.2 با quote پایه معتبر و S12 آغاز می‌شود. سپس ارزیابی خالص هر ترکیب به ترتیب SetPrice، percentage/fixed/tier طبق سیاست مصوب، هدیه، shipping، cashback و loyalty است. قیمت‌گذاری خاص روی مقدار مورد استفاده اعمال می‌شود و هرگز مبلغ را بالا نمی‌برد. برای هر line/group وضعیت original، remaining، consumed quantity و provenance حفظ شود. قلمرو eligibility و قیمت مرجع اولیه تغییر نکند.

۲. CampaignSelectedPlanCalculator از همان math و allocator فعلی S13 با GlobalRoundingMode و scale واقعی استفاده کند. proposal مستقل دوباره جمع نشود. برای خانواده‌هایی که فقط CalculateIndependent دارند adapter خالص با ورودی remaining و ظرفیت مقدار به همان policy اضافه کن. اگر امکان بازحساب دقیق نیست ترکیب Blocked شود. حصار preview برای pending shipping/credit/points در S13 دست‌نخورده بماند. S14 کنترل مجزای CampaignSelectedPlanFence برای خروجی محاسبه‌شده بسازد. fee فقط از charge نهایی منتسب به گروه مجاز، credit و points از مبنای خالص تأییدشده پس از تخفیف مستقیم. بدهی deferred از payable کم نمی‌شود. مالیات را مالک Tax تعیین می‌کند.

۳. سقف هر benefit و tier در همان واحد خودش اعمال شود. CampaignRewardOrderCapPolicy.ApplyOrderCap را یک بار در سطح هر کمپین/سفارش برای مجموع actual merchandise + shipping + deferred credit با ordered demands مصوب اجرا کن. gift و points در این سقف پولی وارد نمی‌شوند. در RequiresRecalculation فقط با allowance مجاز کل زنجیره وابسته را از baseline محاسبه کن و نتیجه را دوباره راستی‌آزمایی کن. fixed، pack، free shipping و هدیه محافظت‌شده شکسته نشوند. اگر ترتیب نامعلوم، تغییر allocation غیرمجاز یا نتیجه نامعتبر بود، کل ترکیب رد شود. loop همگرایی و حذف گزینشی مزیت ممنوع.

۴. هزینه نهایی به‌ازای benefit از attribution واقعی به line/group/commitment استخراج شود. همان CampaignRewardCostPolicy و CampaignRewardFundingPolicy را با proof نهایی و PlanId معتبر مصرف یا با ورودی typed توسعه بده. هزینه با قیمت ناخالص یا مبلغ اسمی جایگزین نشود. جمع سهم‌های هر plan برابر هزینه همان بُعد و مجموع BPS معتبر 10000. برای هدیه از effective commitment و shares مصوب استفاده شود. seller واقعی هزینه، supplier واقعی هدیه و partner دارای تأیید معتبر لازم است. داده registry به‌تنهایی مجوز تأمین مالی نیست. برای هر سهم allocation id، policy version، residual و مسیر بازگشت در snapshot ثبت شود.

۵. خروجی immutable شامل line/quantity slice و original/discount/post، shipment، gift row/quantity/authority، selected net، deferred obligations، cost vector، funding shares، مصرف ظرفیت، reasons و تمام gates باشد. جمع allocation با total و جمع پرداخت‌پذیر با مبنای قبل از Tax تطبیق یابد. هر مبلغ بین صفر و ظرفیت اثبات‌شده آن بُعد بماند. اگر هیچ grant واقعی ایجاد نشد، counter یا redemption نساز.

## ۴. سیاست‌های مالک و گیت انتشار

### REQ-06 | تصمیم قطعی تا دریافت مصوبه

سیاست تجاری تأییدنشده را نمی‌توان از روی UI یا مثال تاریخی تعیین کرد. جدول زیر رفتار لازم امروز و قرارداد رفع وابستگی را تعیین می‌کند. شناسه‌های ستون اول پیشوند GATE- دارند. فایل s11-contract.json و guards تغییر نمی‌کنند. gateهای proof محلی S13 نیز باید جداگانه با proof معتبر پوشش داده شوند. هیچ gate ناشناخته‌ای نادیده گرفته نشود.

| شناسه | مدرک لازم و رفتار در غیاب آن |
|---|---|
| COMPOSITION-CONFLICT | مالک محصول/مالی باید دامنه رقابت، عمق، objective، priority، tie، price precedence، ترتیب تخفیف، floor و رفتار overlap را تصویب کند. بدون آن فقط diagnostics |
| COUPON-CODE-POLICY | مصوبه نوع، قالب، entropy، مالک، سقف، انقضا و نرخ. صدور و redemption خاموش |
| COUPON-ORDERING-EXCLUSIVITY | ترتیب coupon و auto، تعداد کد و exclusive winner. انتخاب سفارش کددار بسته |
| SETPRICE-UNCONVENTIONAL-THRESHOLD | آستانه و تأییدکننده معتبر، بدون آن انتشار SetPrice بسته |
| BUNDLE-CATALOG-CONTRACT | اثبات snapshot و رزرو یکپارچه component توسط S15/S16. read کافی نیست |
| CHOOSE-N | فقط fixed_all_of، تا تغییر مصوب مدل choose-N اجرا نشود |
| GIFT-SUPPLY-VALUATION-CONTRACT | approval مؤثر، عرضه، تعهد، موجودی، fulfillment و بازگشت. بدون آن هیچ هدیه اجرایی |
| SHIPPING-QUOTE-SCOPE | مبلغ نهایی، گروه و سهم فروشندگان، سیاست fixed چندگروهی. مبلغ فرضی ممنوع |
| CREDIT-REDEMPTION-RELEASE | مصوبه release، مصرف، ابطال و Wallet/Returns. بدون آن هیچ صدور |
| LOYALTY-PROGRAM-FUNDING | مالک برنامه و valuation معتبر. points بی‌ارزش‌گذاری، بدون تعهد پولی |
| MARGINAL-TIER | P07 و تخصیص ناهمگن نیاز به مصوبه دارند. final/cumulative قبلی محفوظ |
| BUDGET-FUNDING-RESIDUAL-REFUND | سیاست reserve/consume/expiry، عبور window، residual، exhaustion، partial، refund restore و settlement. هیچ write مالی بدون مصوبه |
| TAX-ORDERING | مدرک Tax برای ترتیب و مبنای کالا، ارسال و هدیه. بدون آن checkout نهایی بسته |
| REFUND-ALLOCATION | snapshot تخصیص واحد و قرارداد reversal مورد تأیید Returns/Settlement. بازگرداندن خودکار ظرفیت ممنوع |
| PARTICIPATION-LIFECYCLE-EDGES | رضایت دقیق، withdrawal، expansion و revocation. رد فعلی پلتفرم پابرجاست |
| PARTNER-MASTER-REGISTRY | registry فعال همراه توافق و تسویه معتبر. سهم partner بدون مجوز مسدود |

برای P30 اثبات روش پرداخت و مجوز بازار/تأیید مجدد Payment نیز الزامی است. برای P27 سهمیه واحد کالا در Limits v2 وجود ندارد. counter عمومی جای تعریف واحد، دامنه و مقدار مصوب را نمی‌گیرد. برای P34 referral قرارداد عملیاتی نداریم. این سه محدودیت مستقل از فهرست ۱۶ گیت‌اند.

یک GateDecision برای هر شناسه با وضعیت Blocked یا SatisfiedByApprovedEvidence، revision، scope، proof reference، بازه اثر و reason ثبت شود. فهرست اصلی immutable باقی بماند. وضعیت گذر فقط از verifier اختصاصی هر کد با سیاست نسخه‌دار و مدرک واقعی مجاز است. wildcard، bypass محیط، toggle عمومی، تصمیم از کلاینت و حذف رشته گیت ممنوع. در baseline هیچ مصوبه جدیدی صادر نشده است. در نتیجه خروجی S13 با گیت‌های سراسری فعلی به‌تنهایی Reservable نیست. آزمون positive برای ledger با aggregate و policy fixture محدود به تست انجام شود. صدور مجوز اجرای محصول نیازمند تغییر مصوب و review مجزای policy است.

## ۵. نسخه، انتشار و اعتبار پیشنهاد

### REQ-07 | مرز انتشار و تغییر نسخه

- مسیر معتبر CampaignContractStore.TransitionAsync و همان expected commercial revision را حفظ کن. شماره نسخه قرارداد، نسخه rule، نسخه تجاری campaign و نسخه claim چهار مفهوم مستقل‌اند. freeze در confirm و grant اقتصادی دو مرحله مجزا هستند. در publish/activate بدون تغییر lifecycle قدیمی، وجود header/rule/snapshot دقیق S12 و S13، hash، scale، currency، مراجع، eligibility، consent معتبر و policy مربوط را کنترل کن. در مسیر V2 یک publication immutable با کلید RevisionId و نسخه policy در همان transaction ایجاد کن. failure باید transition، publication و outbox مربوط را با هم rollback کند.
- برای activeهای قبلی، فعال‌شدن V2 فقط با فرمان داخلی مجاز و idempotent روی نسخه معلوم و همه proofهای لازم امکان دارد. در migration هیچ grant یا publication خودکار ساخته نشود. اگر hash/ماده/scale تاریخی اثبات نشد، ReconfirmRequired. نسخه موجود را از draft امروز بازسازی نکن. V1 و فعالیت S12 فعلی بدون پذیرش V2 تغییر نکنند.
- تمام تغییرات محلی شامل supersede، revoke، exclude، replacement، تغییر policy و pause/expiry باید همان ردیف campaign را پیش از mutation به ترتیب ثابت قفل و fence version را در transaction مربوط افزایش دهند. active pointer و epoch جدا از داده immutable باشند. تغییرات eligibility و مجموعه نامزدهای جدید با generation در سطح scope کنترل شود. برای اجرای ساده یک generation در هر DB مالک، خواندن FOR SHARE در reserve و افزایش در transaction تغییرات مؤثر با FOR UPDATE. افزایش generation محافظه‌کارانه مجاز است. هیچ قفل سراسری انحصاری برای هر reserve نگیر. invalidation از outbox پس از commit است و صحت به رسیدن cache event متکی نیست.
- publish ثبت مرجع immutability و admission اقتصادی مستقل‌اند. انتشار V2 نیازمند عبور gates مربوط به publish و activation علاوه بر checks فعلی است. reserve نیازمند عبور همه گیت‌های قابل اعمال در آن لحظه است. gateهای قدیمی را برای تست این مسیر خاموش نکن.

### REQ-08 | قرارداد fingerprint و آخرین کنترل

نسخه canonical v1 با serialization صریح UTF-8، ترتیب property ثابت، enum code ثابت، GUID به N lower، زمان UTC با precision واحد DB، minor و quantity scaled به صورت integer، null متمایز از صفر و empty. مجموعه unordered با کلید کامل مرتب، ترتیب اقتصادی و allocation order حفظ، شناسه تکراری رد. SHA-256 روی bytes canonical با domain prefix و schema version. hash مدرک احراز هویت نیست. دو hash مستقل نگهداری شود.

- PlanFingerprint از namespace، actor/buyer binding، CartId/Version، checkout/order intent، مقادیر و currency، source versions و price provenance، shipping/payment/choice، revision و TermsFingerprint و payload hash، seller consent/replacement، publication/epoch، policy، نتیجه allocation/funding و حدود زمانی مورد قبول. مقادیر تصادفی evaluation و زمان محاسبه مجدد وارد fingerprint تطبیق نشوند. پنجره اعتبار پذیرفته‌شده در intent ثابت و در بازخوانی فقط قابل کوتاه شدن است. اعتبار تا اولین انقضای proof/شرط زمانی/quote/offer/period/policy و TTL مصوب. نبود TTL یا مدرک زمانی الزامی یعنی Blocked. زمان‌ها از IClock معتبر و مرز end-exclusive.
- IntentHash از نوع command، scope، principal، checkout/order، claim، expected version، accepted plan hash و payload عملیاتی normalized. کلید تکرار، trace، retry timestamp و secret در آن نیستند. retry باید همان نتیجه durable را مستقل از تغییر clock برگرداند. کوپن فقط با مرجع محافظت‌شده bind شود. PlanId بر اساس هویت ثابت سناریو و جدا از hash خروجی تولید شود تا وابستگی حلقوی ایجاد نشود.
- پیش از reserve بازخوانی تازه از همان use case با accepted intent. اگر سبد، انتخاب، مالک یا نتیجه عوض شد RepriceRequired بدون انتخاب خودکار برنده دیگر. I/O مالک خارجی پیش از transaction با proof زمان‌دار و قابل fence انجام شود. داخل transaction فقط DB محلی، بررسی generation، campaign و consent/revision، اعتبار proof، ظرفیت و policy. نبود proof معتبر خارجی حتی پس از read موفق موجب منع reserve است. تضمین تا Order مستلزم barrier و compensation واقعی S15/S16 است. هیچ ادعای atomicity بین ماژول‌ها نشود.

## ۶. دفتر ظرفیت و تراکنش‌های قابل بازیابی

### REQ-09 | مدل persistence پیشنهادی

همه جدول‌ها در schema promotion و همان DB مالک‌اند. نام‌ها پیشنهادی فیزیکی این task هستند. کلیدهای owner خارجی فقط reference و بدون FK خارجی. ستون‌های زمان timestamptz، version مثبت bigint با concurrency token صریح، شناسه uuid، minor/count غیرمنفی با checked arithmetic و سقف domain. برای جمع lifetime فراتر از بازه bigint از numeric(38,0) با کنترل exact و عدم narrowing استفاده کن. کلید مرکب nullable نباشد. ستون‌های اختیاری خارج از کلید با CHECK شکل enforce شوند. projectionها قابل بازسازی از journal هستند.

| جدول | کلیدها، داده و قید |
|---|---|
| campaign_publications | PK revision_id، FK محلی به نسخه، campaign_id، fingerprint، rule identity، payload hash، combinable، policy version/hash، published_at و actor reference. فقط insert، بدون cascade delete |
| campaign_execution_state و promotion_generation | اولی PK campaign_id با current revision و epoch، دومی singleton version در DB مالک. به‌روزرسانی فقط با lifecycle transaction |
| promotion_claims | PK claim_id، checkout_id، order_intent_id، buyer binding، accepted hash، currency/scale، state، version، created_at، expires_at، consumed_order_id، terminal_at، reason. unique partial روی checkout و order_intent برای Reserved/Consumed و روی order_id مصرف‌شده. index (expires_at,claim_id) برای Reserved |
| promotion_claim_campaigns | PK (claim_id,campaign_id)، revision_id، terms/policy/evidence hashes، window و quota provenance. FK به claim و publication. برای سفارش مصرف‌شده unique (campaign_id,order_id) |
| promotion_claim_allocations | PK (claim_id,campaign_id,ordinal)، شناسه benefit/component/line/group/commitment و بُعد، quantity/amount، pre/post، funder/share، residual و immutable snapshot versioned. تفکیک allocation از سهم با row_kind و parent key. جمع ردیف پایه با سهم دوباره جمع نشود |
| promotion_capacity | PK (campaign_id,bucket_key)، نوع، واحد، scope مرجع، window_start/end، reserved، consumed، version. bucket_key از tuple نوع‌دار canonical با مؤلفه طول‌دار و تمایز null. ردیف مرجع و key دقیق تطبیق داده شوند. check غیرمنفی. index گزارش محدود campaign+kind+window |
| promotion_claim_demands | PK (claim_id,campaign_id,bucket_key)، مقدار دقیق مثبت و نسخه تعریف cap/period. freeze همان bucket هنگام reserve برای release/commit. FK به ظرفیت و عضویت claim |
| promotion_capacity_movements | PK (claim_id,campaign_id,bucket_key,transition_version)، operation_id، نوع، delta reserved/consumed، زمان و reason. append-only، FK به demand و unique transition. read index (campaign_id,bucket_key,occurred_at,claim_id) |
| promotion_operation_receipts | PK (trusted_namespace,principal_scope,operation_id)، kind، intent_hash، claim_id، نتیجه typed، result_version و committed_at. unique claim identity مستقل از operation. بدون raw coupon/guest secret. حفظ receipt تا پایان بازه مالی و replay مصوب، پیش‌فرض بدون حذف خودکار |
| promotion_coupon_tokens / promotion_coupon_redemptions | token_id، lookup digest و key_version، campaign/revision، binding، validity و version، unique lookup در namespace کد. redemption به claim و token متصل، قید یک active/consumed برای حالت one-time، quotaهای دیگر در همان capacity. حالت‌های بدون مصوبه غیرفعال |
| outbox فعلی Promotion | event id یکتا و deterministic از claim + transition version + kind، aggregate version، metadata کمینه و reference به snapshot. همان SaveChanges و transaction محلی. جدول outbox موازی نساز |

برای claims، CHECK روی Reserved بدون terminal_at، Consumed با OrderId و terminal_at، Released/Expired با terminal_at و بدون OrderId مصرف‌شده الزامی است. delta معتبر با CHECK و منع UPDATE/DELETE journal و allocation با trigger مطابق الگوی snapshot فعلی. هیچ cleanup نسخه‌ای referenced history را حذف نکند. FK، unique و indexها در mapping، migration و model snapshot همگی موجود باشند.

مرز ظرفیت برای هر نوع یکسان است. کلیدها به صورت LifetimeBudget(campaign,currency)، OrderCount(campaign)، CustomerCount(campaign,customer,period,startUtc)، FunderCost(campaign,providerRole,actualProvider,currency)، CouponUses(token) و در صورت وجود مصوبه UnitQuota(campaign,reference,unit,scale,window) ساخته می‌شوند. برای حد کلی مشتری window از نوع campaign است. همه bucketها قبل از lock با کلید ثابت مرتب شوند. نرخ محلی یا مقیاس جدید نباید راهی برای ساخت سطل جایگزین یک تعهد قدیمی باشد.

### REQ-10 | تعریف مصرف و سقف

- campaign lifetime با CampaignId ثابت است. ایجاد revision جدید شمارنده را صفر نمی‌کند. در تغییر پول، مقیاس، تعریف واحد یا تقویم ناسازگار با تعهدات قبلی، publish اقتصادی تا تطبیق مصوب مسدود است. cap جدید کمتر از reserved + consumed موجب ظرفیت جدید صفر و توقف admission می‌شود. تعهد قبلی دستکاری نشود. تغییر تعریف window بدون migration وضعیت معتبر باعث reset نمی‌شود.
- budget یک مقدار برای کل هزینه تأمین‌شده campaign، شامل سهم همه طرف‌ها، ارسال، هدیه و اعتبار طبق تعهد معتبر است. محاسبه یک بار از vector نهایی، کنترل برابری با مجموع shares. قیمت ناخالص و دوباره‌شماری سهم ممنوع. points با ارزش نامعلوم برای تصمیم وابسته به مبلغ Blocked است. limited null نامعتبر، صفر ظرفیت مثبت ندارد، unlimited صریح از آزمون cap معاف ولی movement حسابرسی حفظ شود.
- چهار محدودیت مالک شامل distinct granted order، دفعات مشتری در campaign/day/week/month، دوره مشتری و سقف مبلغ همان سفارش است. bucket مشتری با شناسه معتبر پایدار، timezone رسمی و window نیمه‌باز محلی تبدیل‌شده به UTC. week start و calendar از policy مصوب، بدون حدس locale. DST، leap و midnight تست شوند. حداکثر expiry رزرو از پایان window مؤثر عبور نکند. یک سفارش دارای چند benefit از همان campaign یک واحد ظرفیت order و یک واحد مشتری مصرف می‌کند. grant صفر بدون مزیت واقعی هیچ مصرفی نمی‌سازد. entitlement با هدیه واقعی حتی اگر discount نقدی صفر باشد جداگانه ارزیابی شود.
- سقف هر funder با کلید canonical واقعی همان provider در کل campaign. استثنای seller جای default همان seller را می‌گیرد، حد قراردادی معتبر با min اعمال می‌شود. sellerهای A و B هرکدام cap پیش‌فرض مستقل دارند. سهم چند نقش یک هویت فقط یک بار در bucket واقعی جمع شود. بودجه Platform و Store بر حسب edition، بدون GUID ساختگی. مبلغ تعهد ناشناخته با «بدون محدودیت» یکی نیست.
- Available = cap − reserved − consumed. برای cap=100 و consumed=60 و reserved=30، درخواست 11 رد و 10 قابل پذیرش است. release از reserved کم می‌کند. consume همان مقدار را از reserved به consumed انتقال می‌دهد. هیچ کسر ثانویه‌ی released و هیچ به‌روزرسانی با مبلغ تازه بر روی demand قبلی مجاز نیست.

### REQ-11 | پروتکل نوشتن و هم‌زمانی

۱. validate و authorize، سپس lookup رسید با scope واقعی. replay یکسان پیش از ارزیابی زمان‌دار به همان پاسخ ثبت‌شده برگردد. اختلاف IntentHash با همان کلید Conflict است. در نبود رسید، proof و محاسبه خالص بیرون transaction. برای هر write handler یک unit of work صریح Promotion، برای claimها isolation پیش‌فرض PostgreSQL READ COMMITTED به‌همراه row locks و unique constraints. تراکنش Serializable فعلی confirm/recovery حفظ شود. در نوشتن claim هیچ فراخوانی شبکه یا انتظار کاربر زیر قفل نباشد.

۲. ترتیب سراسری قفل در تمام writerها، حتی job، به‌صورت receipt → generation → campaign/state به ترتیب ID → claim → coupon token → bucket به ترتیب کلید کامل است. writerهای lifecycle که receipt ندارند از generation شروع کنند. زیرمجموعه قفل‌ها همان ترتیب را نگه دارد. برای terminal transition شناسه‌های campaign را از membership immutable بخوان و پس از قفل claim مجدد تطبیق بده. برای reserve ردیف اولیه receipt با INSERT ... ON CONFLICT DO NOTHING و reread روی رقابت، در همان transaction بدون pending پایدار. جلوگیری از رقابت checkout با unique partial و claim header. کلید جدید و ClaimId قبلی حق ایجاد تعهد تازه نمی‌دهد. یک checkout با intent متفاوت تا release/expiry قبلی اجازه reserve دیگری ندارد.

۳. generation و state را با lock مناسب بازبینی کن. ظرفیت‌های غایب را به ترتیب پایدار با upsert idempotent مقدار صفر بساز. برای تمام کلیدهای demand ردیف‌ها را با ترتیب صریح و FOR UPDATE بگیر. SQL پارامتری و set-based، هیچ roundtrip به ازای benefit یا seller. قبل از mutation تجمع duplicate bucket، currency و واحد، همه سقف‌ها و وضعیت token را مجدداً بررسی کن. update شرطی با expected version، مقدار و count دقیق فقط اگر هر bucket جا دارد. mismatch موجب rollback کل واحد است. در رقابت ظرفیت، هیچ downgrade منتخب یا رزرو جزئی رخ ندهد.

برای جلوگیری از نادیده‌گرفتن رقیبی که ظرفیتش پس از preview آزاد شده، نسخه ظرفیت تمام منابع مؤثر در نتیجه، شامل نامزدهای کنارگذاشته‌شده صرفاً به دلیل ظرفیت، باید بازبینی شود. snapshot مربوط به کلید غایب با مقدار اولیه صفر و version آغازین مشخص تعریف شود. در reserve کلیدهای مؤثر دیگر هم در همان ترتیب قفل و با snapshot سنجیده شوند. فقط تقاضای برنده حرکت مالی دارد. تغییر مؤثر موجب RepriceRequired است. اگر این مجموعه از budget فنی عبور کرد عملیات بدون اثر متوقف شود.

۴. claim، عضویت، تخصیص، demand، حرکت، redemption، receipt نهایی و outbox یک‌جا commit شوند. برای رد تجاری قطعی پس از اخذ receipt، rollback به savepoint قبل از هر effect و ثبت فقط نتیجه رد با همان operation id. رد authentication و شکست فنی پیش از commit اثر اقتصادی ندارند. read-only query هیچ receipt یا hold نمی‌نویسد. خطای constraint به کد شناخته‌شده، بدون متن SQL. در deadlock/serialization شناخته‌شده حداکثر سه تلاش کل با backoff و jitter، context تازه و همان کلید، پس از بررسی receipt و اعتبار proof. در timeout یا قطع اتصال با commit نامعلوم، ابتدا read receipt از primary همان scope و سپس replay همان intent. اگر دسترسی ممکن نیست UnknownOutcome و بازیابی با GetPromotionClaimQuery، بدون شناسه تازه. cancellation پس از commit نتیجه قطعی را لغو نمی‌کند.

| مبدأ | عملیات/شرط | مقصد و اثر |
|---|---|---|
| absent | Reserve با proof و ظرفیت کامل | Reserved v1، افزایش reserved، snapshot و expiry |
| Reserved | Commit با order event معتبر و پیش از expiry، version مطابق | Consumed v2، انتقال به consumed، ثبت order id |
| Reserved | Release با مجوز و علت معتبر | Released v2، کاهش reserved |
| Reserved | Expire در now >= expires_at | Expired v2، کاهش reserved |
| terminal | همان operation و intent | همان receipt، بدون delta و event جدید |
| terminal | command متعارض یا version قدیمی | Conflict، وضعیت نهایی بدون تغییر |

زمان تصمیم terminal پس از قفل از مرجع زمان واحد DB در همان transaction گرفته شود. اگر commit دیر رسید، انتقال به Expired و رسید رد در همان واحد، بدون consume. هیچ احیای claim منقضی یا release بعد از consumed. refund پس از consume در S16 با سند جبرانی مجزا، بدون ویرایش journal و بدون restore حدسی. در رقابت با پرداخت دیرهنگام، Order مالک compensation و reconcile است. expiration فقط با TTL و قرارداد barrier مصوب مجاز است. تغییر کمپین پس از رزرو تعهد معتبر را خاموش بازقیمت‌گذاری نمی‌کند. در revocation متعارض، commit بدون مجوز lifecycle ممنوع و وضعیت برای پیگیری Order قابل مشاهده می‌ماند.

### REQ-12 | بازیابی و نظارت

- reaper در سازوکار کار پس‌زمینه فعلی، با scope مجاز هر DB و cursor (expires_at,claim_id)، حداکثر ۱۰۰ شناسه در هر نوبت. ابتدا scan بدون قفل و سپس واحد مستقل طبق همان ترتیب و بازخوانی version/state. هنگام contention از SKIP LOCKED روی claim بعد از قفل‌های قبلی استفاده شود، مورد ردشده در دور بعد از ابتدای overdue دوباره دیده شود. شناسه عملیات expire از claim/version مشتق شود. انقضای عقب‌افتاده فقط ظرفیت را موقتاً کمتر نشان می‌دهد. دور زدن شمارنده ممنوع.
- outbox با تحویل حداقل یک‌بار، dedup سمت مصرف‌کننده با EventId و version، رخداد دیررس یا خارج از ترتیب موجب re-read authoritative می‌شود. crash بین reserve و inventory در S15/S16 با release idempotent یا expiry جبران می‌شود. تأیید نهایی Order تا receipt معتبر معلق بماند. هیچ distributed lock یا دو commit وابسته در Promotion.
- reconciliation خواندنی در snapshot سازگار DB، مقایسه reserved با جمع demand باز، consumed با جمع نهایی، deltaهای journal با balance و token با claim. هر اختلاف مالی، مصرف یتیم یا تکراری، علت توقف admission همان دامنه و هشدار بحرانی است. repair فقط با عملیات جبرانی مصوب و audit مجزا. شمارنده منفی، تکثیر نتیجه و outbox بدون claim باید صفر باشند. latency، lock waits، stale، resource exhaustion، backlog و age قدیمی‌ترین hold گزارش شوند. بدون PII، secret و شناسه با cardinality بالا در metric labels.

## ۷. امنیت و مالکیت کوپن

### REQ-13 | کوپن یک محرک احرازشده است

- مسیر جدید فقط در C/Checkout/V2، transport عمومی در S15. پذیرش canonical input مطابق CampaignContractRules.NormalizeCouponCode و قید واقعی S11، رد طول، فاصله و شکل غیرمجاز قبل از lookup. هیچ Unicode folding یا تبدیل اضافی حدسی. نوع public، اختصاصی و یکبارمصرف به policy معتبر نیاز دارد. اگر دامنه lookup یک کد به چند campaign فعال برسد، هیچ‌کدام انتخاب نشوند.
- اعتبارسنجی را به use case مستقل محافظت‌شده متصل کن. ابتدا actor/cart proof، سپس rate limit مشترک و bounded بر مبنای scope، subject و منبع شبکه تأییدشده در مرز موجود. بدون سرویس معتبر یا نرخ مصوب پذیرش بسته است. برای محافظت از preview، ثبت attempt فقط در مرز حفاظت درخواست پیش از query انجام شود. evaluator هرگز شمارنده مالی، کد مصرفی یا receipt ایجاد نمی‌کند. پیام عمومی کد ناشناخته، منقضی، مصرف‌شده، سهمیه تمام، غیرمجاز و متعلق به دیگری یکسان باشد. فقط reason داخلی کمینه با دسترسی محدود.
- lookup با HMAC-SHA-256 استاندارد، کلید مدیریت‌شده مجزا از DB و versioned، namespace + normalized code با encoding قطعی. در rotation lookup با نسخه جاری و قبلی در بازه محدود، اعتبارسنجی عدم تکثیر در تمام نسخه‌های فعال، صدور فقط روی نسخه جاری با writer واحد و قفل نسل rotation. یک token_id پایدار و aliasهای versioned دارای unique (key_version,digest) در جدول promotion_coupon_lookup، redemption به token_id پایدار وابسته است. collision/ambiguity موجب رد و alert. کلید، raw code، digest، cookie و guest proof در log، trace، URL، outbox، خطای عمومی، snapshot، ToString یا cache قرار نگیرند. خروجی فقط مرجع opaque کوتاه‌عمر متصل به actor/cart/revision و زمان اعتبار داشته باشد. انقضا، revoke و binding دوباره داخل reserve بررسی شوند.
- وجود HasCoupon یا claim_policy=code بدون proof معتبر هرگز auto نیست. کد نامعتبر موجب fallback تخفیف دیگری تحت همان پذیرش نمی‌شود. مصرف فقط همراه claim، با همان lock و receipt و movement. release token را فقط طبق مجوز صریح policy آزاد کند. سیاست بازاستفاده نامعلوم مانع admission اولیه است. صدور کد تصادفی، bulk و سیاست‌های فروش خارج از مصوبه خاموش باقی بمانند.

## ۸. استقرار، سازگاری و بازگشت

### REQ-14 | مسیر migration و قطع امن

- M1 افزایشی برای publication، execution state/generation، claims، membership، allocations، capacity، demands، movements و receipts. M2 افزایشی برای tokens، lookup aliases و redemption. از مکان و namespace فعلی I/Persistence/Migrations و PromotionDbContextModelSnapshot و الگوی mapping محلی استفاده کن. نام timestamp باید بعد از آخرین migration واقعی در زمان اجرا باشد. هیچ ویرایش migration گذشته، حذف داده، history repair یا seed ظرفیت ساختگی. mapping و constraints هر مرحله با تست PostgreSQL و model parity در همان مرحله تحویل شوند.
- پیش از تغییر، گزارش شمارشی read-only از limited/null، codeهای مبهم، نسخه‌های فاقد snapshot، policy و تعهدات قبلی بگیر. برای سوابق نامعلوم ظرفیت، صفر فرض نشود. campaign تازه با اثبات نبود تعهد تاریخی از صفر آغاز می‌شود. برای سوابق موجود فقط import قابل ممیزی با opening balance و reconciliation مجاز است. در نبود مدرک، admission آن campaign بسته می‌ماند. کد قبلی S11 به‌صورت متن در limits وجود دارد. تبدیل به token فقط با فرمان مجاز scoped و idempotent، بدون تغییر snapshot/fingerprint تاریخی یا export متن انجام شود. حذف متن قدیمی و تغییر قرارداد نمایش نیازمند task مجاز مستقل است. تا احراز الزامات نگهداری و محرمانگی، کد legacy وارد اجرای اقتصادی نشود.
- استقرار به ترتیب schema سازگار → binary با admission بسته → ارزیابی shadow بدون اثر → بررسی اختلاف و مجوز مستقل هر scope → فعال‌سازی صرفاً قابلیت مصوب. در S14 هیچ switch عمومی Checkout فعال نشود. S15 یک مسیر اقتصادی انتخاب می‌کند. schema0 و V2 برای یک سفارش هم‌زمان award نمی‌دهند. اختلاف shadow به تفکیک تصمیم، مبلغ، attribution و علت ثبت شود.
- توقف اضطراری ابتدا reserve جدید را ببندد. read receipt، release، expiry، recovery و commit مجاز قبلی طبق نسخه فریز شده ادامه یابد. بازگشت binary فقط به نسخه‌ای که تعهدات باز و journal را می‌فهمد، وگرنه ابتدا تخلیه و reconciliation. نسخه V1 نمی‌تواند claim باز را مصرف یا جایگزین کند. down مخرب روی داده مالی ممنوع. در حادثه، مرجع رسید primary، journal، outbox و گزارش reconciliation همان scope است.

## ۹. توالی قابل اجرای تحویل

یک Task-ID، یک مالک ادغام، بدون توسعه موازی روی فایل مشترک. قبل از اولین تغییر محصول، مجری در همین پوشه ARCHITECTURE-PLAN.md مطابق سند تحویل، صرفاً delta مسیر واقعی و مسئول verification را بر مبنای این سند ثبت کند. برای هر مرحله والد، SHA، فایل‌ها، تست واقعی، نتیجه و مانع باقی‌مانده را در checkpoint همین سند ثبت کند. اجرای مستقل روی policy و fixture مجاز می‌تواند با رفع وابستگی‌ها پیش برود. مسیر زنده و پذیرش نهایی به شواهد مراحل قبلی وابسته‌اند.

| مرحله | پیش‌نیاز و فایل‌های پیشنهادی | خروجی قابل بررسی | آزمون |
|---|---|---|---|
| S14-00 | HEAD، S12 و S13، AGENTS، diff بعد از مبنا | inventory تغییرات، disposition چهارده ایراد AO، مرز authorization و وضعیت مدرک دو DEV | V01 |
| S14-01 | 00، C/Checkout/V2، A/Ports و Models، I/Adapters و DI | قرارداد versioned، validator، error resources، authorization منفی، بدون handler صوری یا route جدید | V02 |
| S14-02 | 01، D/ValueObjects و Policies، A/Queries | PolicySnapshot، GateDecision، canonical writer، identity و typed status با fixtureهای مصوب تست | V03 |
| S14-03 | 02، CampaignRewardBatchReader و I/Directories/CampaignCompositionInputReader | ورودی کامل دقیق، انتخاب هدیه در evaluation کامل، منابع، versions و scope با یک pass | V04 |
| S14-04 | 03، D/Policies/CampaignCompositionPolicy | گراف، سازگاری متقابل، enumeration bounded، exclusive، tie و خروجی incomplete | V05 |
| S14-05 | 04، CampaignSelectedPlanCalculator و CampaignSelectedPlanFence | بازحساب خانواده‌ها، order cap، هزینه، سهم، funded demand و fingerprint قطعی | V06 |
| S14-06 | 02 و 05، D/Aggregates/PromotionClaim، D/Policies/PromotionCapacityPolicy | state machine، bucket و window، invariant مثبت و منفی مستقل از DB | V07 |
| S14-07 | 06، M1، I/Persistence و CampaignContractStore | انتشار immutable، epoch، mapping، index، transaction و migration parity | V08 |
| S14-08 | 07، A/Commands، I/Persistence/PromotionClaimStore | reserve اتمیک، receipt/replay، concurrency، unique و journal | V09 |
| S14-09 | 08، Commit/Release/Expire و I/Messaging | کنترل terminal، outbox و recovery، query رسید و reconciliation | V10 |
| S14-10 | 08–09، M2 و adapter محافظت‌شده کوپن | token binding، rate boundary، expiry و redemption اتمیک در همان UoW | V11 |
| S14-11 | 03–10، A/Queries و I/Adapters | ترکیب واقعی portها در DI، آزمون route-to-handler، shadow parity و throughput محدود | V12 |
| S14-12 | همه مراحل | بررسی دو edition، migration، guard و شواهد مستقل معمار، ثبت exact SHA | V13 |

### آزمون‌ها و معیار عبور

کلاس‌های جدید پیشنهادی در T/Behavior به نام CampaignCompositionPolicyTests، CampaignSelectedPlanTests، PromotionClaimLifecycleTests، CampaignCouponPolicyTests و در T/Development به نام PromotionClaimPostgresTests و PromotionV2IntegrationTests. از T/Architecture/PromotionArchitectureGuardTests و fixtureهای S12/S13 موجود استفاده شود. fixture جایگزین اثبات provider واقعی نمی‌شود.

| ID و الزامات | آزمون مثبت و منفی لازم |
|---|---|
| V01 / ورود | log مبنای واقعی، S12 targeted validation، StoreId/timezone/FX، سه migration پیش‌نیاز، S13 T01–T09 و AO، read مستقل از DbContext جدید. بدون شواهد صریح وضعیت NOT_RUN بماند |
| V02 / REQ-01,02 | هر دو edition، A/B با ID مشابه و داده متفاوت، tenant غیرفعال، actor عوض‌شده، seller خارجی، checkout جعلی، guest فاقد proof، replay غیرمجاز و نبود هر دو stub قدیمی در V2. query بدون تغییر DB |
| V03 / REQ-06,08 | ۱۶ ID ثابت، gate محلی و ناشناخته، policy قدیمی/منقضی، ترتیب متفاوت ورودی hash ثابت، تغییر یک qty/price/seller/consent/share hash متفاوت، timestamp متغیر retry پایدار |
| V04 / REQ-03 | false و unknown، candidate حذف‌شده، duplicate، targeted انتخاب ناقص، fingerprint و stock تغییرکرده، عدم انتخاب خودکار، currency A/B و absence proof. count واقعی owner call و عدم query داخل search |
| V05 / REQ-04 | همه حالات دو checkbox، کمپین‌های همپوشان، priority/tie بدون مجوز، best singleton در برابر ترکیب، دامنه فروشندگان مستقل، conflict چندطرفه موجودی، خروجی ثابت در shuffle. مقایسه با exhaustive oracle کوچک فقط تست. budget ناکافی هیچ winner نمی‌دهد |
| V06 / REQ-05 | مبنای ۱۰۰۰ با SetPrice به ۸۰۰ و ۱۰٪ مجاز روی مانده برابر ۷۲۰، در نبود مجوز overlap مسدود. سقف ۱۰۰ و مقادیر ۶۰ کالا + ۲۰ ارسال + ۳۰ اعتبار نیازمند بازحساب، هدیه جزو cap پولی نیست. fixed محافظت‌شده نباید نصف شود. تطابق مجموع BPS، سهم line، هزینه و quantity. مثال‌ها فقط fixture |
| V07 / REQ-09,10 | limited null، zero، unlimited، guest، DST و مرز هفته/ماه، revision جدید بدون reset، سفارش چندمزیتی فقط یک count، seller A/B با default مستقل و override، cap قراردادی کمتر، بودجه ۱۰۰/۶۰/۳۰، overflow |
| V08 / REQ-07,14 | migration هر دو DB و replay بدون اثر، publish هم‌زمان با اصلاح، rollback بین freeze و outbox، inactive و late consent، exclusion و تغییر generation حین ارزیابی. active قدیمی بدون proof حق reserve ندارد |
| V09 / REQ-09,11 | دو connection مستقل با barrier روی آخرین ظرفیت، فقط یک reserve موفق، چندین retry یک کلید فقط یک اثر، همان کلید و intent متفاوت conflict، دو کلید برای یک checkout، تقابل bucketهای A/B، injected failure بعد از هر write، قطع ارتباط بعد commit و recovery مستقل |
| V10 / REQ-11,12 | commit در برابر release و expire، now=expiry، replay پس از terminal، crash worker، دو reaper، duplicate/reordered event، startup با backlog، journal reconciliation و عدم restore دوباره |
| V11 / REQ-13 | یکبارمصرف هم‌زمان با دو checkout، کد منقضی/باطل/مالک دیگر، canonical collision یا rotation، مرز rate، نبود policy، redaction در logs/errors/outbox و rollback توأم token+capacity |
| V12 / REQ-01–13 | فراخوانی واقعی MediatR/DI با قرارداد مالک، schema0 regression و simulation بدون hold، تغییر آخرین state و RepriceRequired، قطع owner، cancellation و stale بعد auth. ظرفیت بار مطابق §11 و FD14 شامل ۱۰۰۰ فروشنده، ۵۰۰هزار محصول متمایز و ۵۰۰هزار target، تعداد Variant و Offer جدا، ۴۰ کارت، اندازه‌گیری نمایش query، lock و حافظه در runner مجاز. بدون داده مجاز ادعای scale نشود |
| V13 / REQ-14 | migration و model parity، توقف reserve با recovery فعال، rollback امن، audit diff، evidence SHA و guards مستقل. هیچ FAIL یا NOT_RUN اجباری برابر پذیرش نیست |

### اجرای کنترل و پذیرش

- روی محیط مجاز، ابتدا Graphify آفلاین برای orientation، سپس تطبیق source. mutation shell از lane رسمی AGENTS با resource مربوط، build فقط پروژه‌های اثرپذیرفته، migration فقط با مسیر رسمی Prepare/MigrationRunner دو DEV موجود، پس از build تست‌های focused با dotnet test --no-build و فیلتر کلاس‌های بالا. هیچ production/shared DB و reset یا تضعیف guard. برای هر slice فقط آزمون اثرپذیرفته و در پایان یک بررسی ادغام، guardهای backend و graphify update آفلاین. push عادی با بررسی HEAD و parent، بدون force و overwrite، SHA ریموت را پس از هر slice مقایسه کن.
- AQ-01 برای کدهای خطا، registry و fallback زبان و تقویم معتبر اعمال می‌شود. AQ-02 مالکیت، Result، permission و transaction، AQ-04 CQRS، AQ-06 مسیر و namespace، AQ-07 cohesion و LOC و AQ-08 مرز Contracts/Host با شواهد واقعی. AQ-03 و AQ-05 و بخش UI از AQ-01/07 در این task به دلیل نبود FE و فرم N/A هستند. اگر دامنه تغییر کرد guardهای لازم دوباره تعیین شوند. عدم تغییر baseline الزامی است.
- خروجی هر گروه شامل SHA دقیق اجرا، پروژه، فرمان، provider و edition بدون اسرار، PASS/FAIL/SKIP/BLOCKED/NOT_RUN و مانع، شمار حرکت و رسید و outbox در تست تراکنش، pre/post migration و cleanup است. هیچ توکن یا داده مشتری در evidence ثبت نشود. صرف مستند یا عدد پوشش جای تست نیست.
- وضعیت‌های تحویل DESIGN_READY → IN_PROGRESS → SOURCE_READY_FOR_REVIEW → VERIFIED_FOR_ARCHITECT → ACCEPTED با پذیرش مستقل معمار. اگر هر dependency لازم اثبات نشده، وضعیت اجرایی BLOCKED_DEPENDENCY بماند و دامنه دقیق مانع ثبت شود. تغییر سیاست تجاری با مصوبه نسخه‌دار در همان محل policy و تست ضمیمه انجام شود. آزادسازی اقتصادی جداگانه و فقط بعد از مجوز واقعی است. S15 خودکار شروع نشود.

## ۱۰. نقطه بازیابی برای ادامه

اولین کار بعدی S14-00 است. مجری آخرین HEAD را با مبنا تطبیق دهد، وضعیت زنده S13-R14 و شواهد اجرای S12/S13 را بررسی کند و delta را زیر همین بخش بنویسد. در پایان هر مرحله یک ردیف با stage، parent، commit، مسیرهای تغییر، آزمون و نتیجه واقعی، وابستگی مانده و مرحله بعد اضافه کند. در صورت تغییر هم‌زمان، تغییرات طرف دیگر حفظ و مقایسه مجدد انجام شود.

| مرحله | وضعیت | شاهد و ادامه |
|---|---|---|
| DESIGN | DESIGN_READY | ممیزی ریموت و تصمیم‌های معماری این فایل. هیچ build، تغییر محصول، اجرای Graphify، migration یا تست عملیاتی در این تحویل انجام نشده است. SHA از تاریخچه همین مسیر قابل بازیابی است. |
| S14-00 | SOURCE_REVIEWED · V01 BLOCKED_DEPENDENCY | والد 18426745f86f3140eb79b68f4a4cdec4ac3b3e71. Delta فقط سند S14. ممیزی پیش‌نیاز و مسیر اجرا در ARCHITECTURE-PLAN.md ثبت شد. S12 باز، R01–R14 در سورس اصلاح شده‌اند. شواهد دو DEV، Build، آزمون‌ها و Graphify در این اجرا NOT_RUN. ادامه مستقل S14-01 با قرارداد خواندنی. |
| S14-01a | PARTIAL_SOURCE · V02 NOT_RUN | والد b2d3346ab16ceef86437eba82da6485adb51ea32. IPromotionEvaluationV2.AssessCartAsync → PromotionEvaluationV2Adapter در PromotionModule → EvaluateCheckoutQuery → ICampaignRewardBatchReader. فقط خواندن سبد، کنترل هویت و نسخه. تصمیم مثبت PolicyBlocked است. بدون route، انتخاب یا رزرو. پنج آزمون PromotionCheckoutAssessmentTests افزوده شد. Build، آزمون، گاردها و DEV اجرا نشده‌اند. ادامه S14-01b با قرارداد کارت دسته‌ای، اثبات ورودی و اختیار انتخاب، خطاها و آزمون منفی دسترسی. شناسه کامیت از تاریخچه همین مسیر. |
| S14-01b | PARTIAL_SOURCE · V02 NOT_RUN | والد 705e04d81f0abf4ba756b9e2f2bf85449b76f9bf. CardAssessmentRequest/Result → AssessCardsAsync → EvaluateBatchQuery → ICampaignCardAssessmentReader → CampaignCartEligibilityReader. اعتبارسنجی ۱–۴۰ شناسه یکتا (snapshot پیش از I/O)، principal واقعی و کنترل drift، تطبیق کامل شناسه‌های پاسخ و currency، عدم افشای داده کمپین؛ unavailable/unknown از NoEligible کارت جدا و مثبت PolicyBlocked. مصرف همان budget S13 از discovery تا fence (رضایت فروشنده) و projection، ResourceLimited بدون ردیف. مسیر S12 با budget=null حفظ شد، DI همان instance scoped. هفت متد آزمون PromotionCardAssessmentTests شامل مرز ۴۰، رد ورودی/هویت، guest، drift، تطبیق داده و budget/edition ایجاد شد؛ هیچ آزمون یا Build یا guard یا DEV اجرا نشده. مجوز claims، قرارداد نتیجه نهایی و کدهای آن هنوز تکمیل نشده‌اند. ادامه S14-01c با بررسی capability مالک Checkout/Order، proof انتخاب و error catalog؛ تا نبود proof معتبر هیچ command یا DI مجوزدهنده اضافه نشود. شناسه این commit از تاریخچه همین مسیر. |
| S14-01c | PARTIAL_SOURCE · V02 NOT_RUN · CLAIM_CAPABILITY BLOCKED_DEPENDENCY | والد 378890d5cb753bfff58af24ed5eb65204c878c5a. قرارداد مستقل IPromotionClaimsV2 همراه reserve/commit/release/recovery و receipt رد ثبت‌شده، validator شکل و snapshot انتخاب (حد فنی باید از بودجه سرور تأمین شود). IPromotionClaimAuthorizer تعریف شده ولی عمداً هیچ implementation/DI و handler مالی ندارد. IPromotionCheckoutOwnershipReader و adapter scoped فقط مالکیت بازیابی را از ICustomerCheckoutOwnershipReader.GetAsync (Order AsNoTracking) و برای مهمان ICheckoutPaymentAccessReader.GetOwnedAsync (CheckoutPaymentAccessBridge→Cart ownership) با CartId اجباری، principal معتبر و fence scope/actor اثبات می‌کنند. اثبات مالکیت Checkout به‌تنهایی مجوز lookup claim یا replay/command نیست. IOrderStorefrontActor و ICheckoutActorPolicyPort سیاست هویت کاربر هستند؛ هیچ‌یک service capability و رویداد نهایی Order با binding claim/intent ارائه نمی‌کند. S14-01c انتخاب صریح payment را از همان S13/S12 و stamp/final fence می‌خواند، عدم stamp به IncompleteFacts، stale مالک به RepriceRequired، cart missing/foreign به کد واحد، duplicate decision رد می‌شود. هفت کد ثبت‌شده در PromotionErrorCodes/catalog/resx و regression منابع. آزمون‌های PromotionClaimV2ContractTests و PromotionCheckoutOwnershipTests و گسترش Checkout/Card tests اضافه شد. Build، آزمون، guard، DEV و registry فعال NOT_RUN. مالکیت، validation شکل و error registry در سطح سورس آماده‌اند؛ capability واقعی، ledger و فعال‌سازی اقتصادی مسدود هستند. انتخاب همه هدایا/ارسال و coupon در S14-03/S14-10 با proof مالک و بودجه مشترک تکمیل می‌شود. مرحله مستقل بعد S14-02 (policy snapshot/gates/canonical fingerprint) قابل شروع است؛ هیچ port تعهد مالی به DI وصل نشود تا proof مالک Checkout/Order/recovery و handler پایدار موجود باشد. |
| S14-02a | PARTIAL_SOURCE · V03 NOT_RUN · APPROVALS BLOCKED_DEPENDENCY | والد 26c1210678de6f29dd66d56bf24ebe02504abeb0. CampaignExecutionGateCatalog شامل ۱۶ ID منطبق S11 و چهار gate proof محلی S13؛ چهار gate عمومی همان S13 از منبع مشترک خوانده می‌شود و رفتار قدیمی ثابت است. CampaignCompositionPolicySnapshotFactory نسخه/namespace/مصوبه/بازه و تنظیمات typed بدون default تجاری را freeze و با CampaignCanonicalWriter (UTF8 نوع‌دار، length prefix، integer، GUID N، UTC microsecond، SHA256 و domain/schema) hash می‌کند. CampaignExecutionGatePolicy فقط verifier اختصاصی و proof دقیق gate/revision/scope/policy/end-exclusive را می‌پذیرد. unknown، duplicate verifier، نبود مصوبه/نسخه جاری/مدرک مسدود؛ هیچ verifier یا provider تأییدشده به DI افزوده نشده و حالت PolicyBlocked V2 پابرجاست. بودجه مشترک CampaignRewardWorkBudget با interface Domain و بدون تغییر سقف‌ها. شش آزمون CampaignCompositionGateTests شامل تطبیق واقعی S11، fixture مثبت محدود به تست، انقضا، بافت، unknown و resource/cancel. Build/آزمون/guards/DEV NOT_RUN. ادامه S14-02b با PlanFingerprint/IntentHash typed و جداسازی پول/quantity/funding/provenance و آزمون ترتیب، null و retry؛ S14-03 مصرف واقعی را متصل می‌کند. |
| S14-02b | SOURCE_IMPLEMENTED · V03 NOT_RUN · ECONOMIC_EXECUTION_BLOCKED | والد 1279957eb45c8c2afd761c861010418f7c84a674. CampaignPlanMaterial (namespace/actor/cart/checkout/intent/currency/scale/generation/approved window، line+price+quantity، source، candidate revision/publication/epoch، consent، shipping/payment/gift/coupon، ordered allocation/funding، capacity و gate) با CampaignPlanFingerprint.Compute و schema1 canonical writer به PlanId و PlanFingerprint مستقل تبدیل می‌شود. collectionهای unordered با key یکتا مرتب و ordered اقتصادی ثابت؛ microsecond UTC lossless، null جدا از صفر، quantity/scales از S13، چهار gate عمومی برای هر revision منتخب لازم. CampaignClaimIntentHash.Reserve/Commit/Release از کلید تکرار، secret و ساعت retry مستقل است؛ service principal و subject/scope و payload normalized را bind می‌کند. همه محاسبات از همان work/byte budget، بدون RTT و بدون grant. پنج آزمون CampaignPlanFingerprintTests برای permutation، order، quantity/price/seller/consent/funding/capacity، null، scope، clock/window، duplicate/exhaustion و retry. هنوز اجرای واقعی Build و V03/guard/DEV انجام نشده؛ آزمون fixture جای verifier واقعی نیست. S14-03 باید ورودی کامل و provenance را از S12/S13 بسازد، همه gateهای applicable و policy source معتبر را resolve کند، داده‌های فاقد proof یا TTL را مسدود کند؛ S14-05 آشتی کامل money/capacity قبل از hash و S14-08/09 اتصال receipt. Expire intent داخلی همراه worker در S14-09. هیچ تغییر به S11/route/DI مالی. |
