# طوبی — اجرای دو حالت توسعه

پس از پذیرش عملیاتی اولیه TB-297:

- Start-SingleStore.cmd — دیتابیس tooba_alpha، پنل http://127.0.0.1:3000/fa
- Start-Marketplace.cmd — دیتابیس tooba_marketplace، پنل http://localhost:3000/fa

یک Host روی 5088 و همان Next روی 3000. سوئیچ عادی بیلد و MigrationRunner یا ایجاد و Reset دیتابیس ندارد. پیش از سوئیچ تب‌های قبلی را ببندید. Originهای جدا کوکی و storage را جدا می‌کنند و مرز دسترسی نیستند.

Action Prepare آماده‌سازی اولیه/بیلد نسخه جدید، Action Stop توقف مدیریت‌شده، Action Status نمایش وضعیت. فایل‌های خصوصی و بکاپ و لاگ در .tmp-dev-dual-edition خارج از Git. هیچ دیتابیس موجود حذف یا تبدیل نمی‌شود.

مرجع پذیرش: docs/opencode/tasks/TB-297-DEV-DUAL-EDITION-SWITCH/TASK.md. هنوز تست عملیاتی نشده است.

Existing nonempty DEV Marketplace without a marker: refuse by default. Only after independent read-only provenance/migration-history and exclusive-use review, use Prepare with `-AdoptMarketplaceOid <actual OID> -ExpectedMarketplaceSystemId <verified system ID>`; exact target and backup are checked before ownership is recorded or migrations run. No reset/drop or manual marker. See TB-297 `ARCHITECT-REMEDIATION.md`.

Detached Host runs now have per-run private `*.launch.json`, native stdout and stderr logs; a native stderr line is not a PowerShell terminating error. The wrapper remains the verified parent until Host exit. A failed startup with an unconfirmed stop refuses rollback rather than creating a competing listener. No Prepare or rebuild for launcher-only updates.

Marketplace DataProtection already uses `App_Data/marketplace/dataprotection-keys` and `Tooba.Dev.Marketplace`; SingleStore retains `App_Data/dataprotection-keys` and `Tooba`. Both key directories are private runtime material, excluded from Git. No key copying or credential reset. See TB-297 fixture closure for connected proof.
