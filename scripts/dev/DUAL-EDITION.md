# طوبی — اجرای دو حالت توسعه

پس از اعتبارسنجی عملیاتی TB-297:

- Start-SingleStore.cmd — دیتابیس tooba_alpha، پنل http://127.0.0.1:3000/fa
- Start-Marketplace.cmd — دیتابیس tooba_marketplace، پنل http://localhost:3000/fa

یک Host روی 5088 و همان Next روی 3000. سوئیچ عادی بیلد و MigrationRunner یا ایجاد و Reset دیتابیس ندارد. پیش از سوئیچ تب‌های قبلی را ببندید. Originهای جدا کوکی و storage را جدا می‌کنند و مرز دسترسی نیستند.

Action Prepare آماده‌سازی اولیه/بیلد نسخه جدید، Action Stop توقف مدیریت‌شده، Action Status نمایش وضعیت. فایل‌های خصوصی و بکاپ و لاگ در .tmp-dev-dual-edition خارج از Git. هیچ دیتابیس موجود حذف یا تبدیل نمی‌شود.

مرجع پذیرش: docs/opencode/tasks/TB-297-DEV-DUAL-EDITION-SWITCH/TASK.md. شواهد عملیاتی هر دو حالت: FINAL-RESIDUAL-DEPLOYMENT-EVIDENCE.md در پوشه همان تسک (4d020cbf). پذیرش رسمی معماری جداگانه هنوز BLOCKED است.

Existing nonempty DEV Marketplace without a marker: refuse by default. Only after independent read-only provenance/migration-history and exclusive-use review, use Prepare with `-AdoptMarketplaceOid <actual OID> -ExpectedMarketplaceSystemId <verified system ID>`; exact target and backup are checked before ownership is recorded or migrations run. No reset/drop or manual marker. See TB-297 `ARCHITECT-REMEDIATION.md`.

Detached Host runs now have per-run private `*.launch.json`, native stdout and stderr logs; a native stderr line is not a PowerShell terminating error. The wrapper remains the verified parent until Host exit. A failed startup with an unconfirmed stop refuses rollback rather than creating a competing listener. No Prepare or rebuild for launcher-only updates.

Marketplace DataProtection already uses `App_Data/marketplace/dataprotection-keys` and `Tooba.Dev.Marketplace`; SingleStore retains `App_Data/dataprotection-keys` and `Tooba`. Both key directories are private runtime material, excluded from Git. No key copying or credential reset. See TB-297 fixture closure for connected proof.

## Mandatory dual-edition migration delivery (2026-11-30)
For any candidate changing database schema, use the same verified DEV PostgreSQL instance and both permanent business DBs: SingleStore tooba_alpha (store-alpha/tenant-alpha) and Marketplace tooba_marketplace (marketplace, no tenant). Stop the managed Host, verify target identities and restorable backups, then use the canonical MigrationRunner for each applicable target; shared migrations must be applied on both. Edition-specific migrations run only on their declared applicable targets; do not force identical histories where intentionally different. Verify per-module status/current migration and zero applicable pending migrations independently on both, preserve exact runner/candidate/backup evidence, and confirm both edition startups using the same prepared Host and Next. Only then mark migration-bearing DEV delivery ready; failure in either target blocks new-version rollout, retain recovery artifacts, diagnose and restore coherent state if necessary. Normal edition switch never builds or migrates. Use scripts/dev/switch-edition.ps1 -Action Prepare for an authorized new schema-bearing candidate, with managed Host stopped and recovery bundle retained; no database creation/reset for already provisioned targets. No migration is requested by this documentation-only update. Preserve separate transport routing, key rings, identity, and original task requirements. Applies on canonical OpenCode execution branch only; main/Cursor unchanged.


### Marketplace merchandising identity (explicit owner-approved DEV provisioning)

When the verified permanent Marketplace DEV has no merchandising campaigns and no existing merchandising StoreId configuration, the owner may explicitly commission its stable identity once with the normal `Prepare` action:

```powershell
.\scripts\dev\switch-edition.ps1 -Action Prepare -ProvisionMarketplaceMerchandising -MerchandisingExpectedOid <verified-marketplace-oid> -MerchandisingExpectedSystemId <verified-postgres-system-id>
```

The workflow verifies the existing DEV ownership marker, exact PostgreSQL system and DB OID, uses the normal backup/migration path, refuses any existing merchandising data or conflicting owner configuration, and creates one stable identity in the gitignored `.tmp-dev-dual-edition/marketplace-merchandising.json`. Subsequent Marketplace `Serve` uses that identity through `Tooba__StoreCommerce__MerchandisingStoreId`; SingleStore never inherits it. Repeating the explicit action reuses the same marker and never generates a second identity. No product fallback, production provisioning, or direct business-data write is introduced. Do not remove the marker or change its StoreId to bypass a scope failure. A fixture runner must read the same private marker and verify its DB binding, not generate another identity.
