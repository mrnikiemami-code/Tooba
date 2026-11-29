# طوبی — اجرای دو حالت توسعه

پس از پذیرش عملیاتی اولیه TB-297:

- Start-SingleStore.cmd — دیتابیس tooba_alpha، پنل http://127.0.0.1:3000/fa
- Start-Marketplace.cmd — دیتابیس tooba_marketplace، پنل http://localhost:3000/fa

یک Host روی 5088 و همان Next روی 3000. سوئیچ عادی بیلد و MigrationRunner یا ایجاد و Reset دیتابیس ندارد. پیش از سوئیچ تب‌های قبلی را ببندید. Originهای جدا کوکی و storage را جدا می‌کنند و مرز دسترسی نیستند.

Action Prepare آماده‌سازی اولیه/بیلد نسخه جدید، Action Stop توقف مدیریت‌شده، Action Status نمایش وضعیت. فایل‌های خصوصی و بکاپ و لاگ در .tmp-dev-dual-edition خارج از Git. هیچ دیتابیس موجود حذف یا تبدیل نمی‌شود.

مرجع پذیرش: docs/opencode/tasks/TB-297-DEV-DUAL-EDITION-SWITCH/TASK.md. هنوز تست عملیاتی نشده است.
