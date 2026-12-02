import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import test from "node:test";
import { fileURLToPath } from "node:url";
import { LANDING_SECTION_CHOICES } from "./landing-section-catalog.ts";
import { consumeLandingWizardIntent, saveLandingWizardIntent } from "./landing-wizard-handoff.ts";

const dir = dirname(fileURLToPath(import.meta.url));
const list = readFileSync(join(dir, "admin-landing-pages-screen.tsx"), "utf8");
const composer = readFileSync(join(dir, "admin-landing-page-composer.tsx"), "utf8");
const forms = readFileSync(join(dir, "admin-landing-section-forms.tsx"), "utf8");
const catalog = readFileSync(join(dir, "landing-section-catalog.ts"), "utf8");
const compositionCatalog = readFileSync(join(dir, "admin-composition-catalog.ts"), "utf8");
const api = readFileSync(join(dir, "admin-landing-pages-api.ts"), "utf8");
const wizard = readFileSync(join(dir, "admin-section-wizard.tsx"), "utf8");

test("landing admin list is human-readable and hides page ids", () => {
  assert.match(list, /عنوان/);
  assert.match(list, /آدرس صفحه/);
  assert.match(list, /صفحه اصلی؟/);
  assert.match(list, /ایجاد صفحه/);
  assert.doesNotMatch(list, />شناسه صفحه<|>Page ID</);
  assert.doesNotMatch(list, /textarea.*config|JSON\.stringify\(config\)/);
});

test("composer uses wizard + resource selector (no fake sources)", () => {
  assert.match(composer, /افزودن بخش/);
  assert.match(composer, /AdminSectionWizard|LANDING_SECTION_CHOICES|adminSelectableSectionTypes/);
  assert.match(composer, /شروع از صفحه خالی|start-blank/);
  assert.match(composer, /شروع از قالب آماده|start-from-template|template-picker/);
  assert.match(wizard, /composition-variant-picker|edit-variant-picker/);
  assert.match(forms, /AdminResourceSelector|landing-product-multi-picker|landing-category/);
  assert.match(forms, /banner-slot-editor|story-display-only-hint/);
  assert.match(catalog, /انتخاب دستی/);
  assert.match(catalog, /StoryRail|BannerShowcase/);
  assert.doesNotMatch(forms, /BestSelling|Featured|Discounted/);
  assert.doesNotMatch(compositionCatalog, /BestSelling|Featured|Discounted|MostViewed|HotTrending/);
  assert.doesNotMatch(composer, /dangerouslySetInnerHTML|contentEditable|BestSelling/);
});

test("section chooser has Persian labels and no raw JSON editor", () => {
  const hero = LANDING_SECTION_CHOICES.find((choice) => choice.type === "Hero");
  assert.equal(hero?.label, "اسلایدر اصلی");
  assert.equal(hero?.testId, "add-section-hero");
  assert.match(catalog, /مجموعه کالا/);
  assert.match(compositionCatalog, /nameFa|اسلایدر|نمایش کالا/);
  assert.match(wizard, /data-variant-key/);
  assert.doesNotMatch(api, /localStorage/);
  assert.match(api, /\/v1\/admin\/pages/);
});

test("TB-P10-T022 ordinary-user Admin UX: no technical leakage + empty category/brand hints", () => {
  assert.doesNotMatch(composer, />SectionType<|>VariantKey<|>ResponsiveContract</);
  assert.doesNotMatch(composer, /breakpoint|JSON\.stringify|customCss/i);
  assert.doesNotMatch(wizard, /breakpoint|JSON\.stringify|customCss/i);
  assert.doesNotMatch(forms, /breakpoint|JSON\.stringify|customCss/i);
  assert.match(forms, /empty-state-category-source/);
  assert.match(forms, /empty-state-brand-source/);
  assert.match(forms, /empty-state-product-source/);
  assert.match(catalog, /بدون قالب‌بندی خام/);
  assert.doesNotMatch(catalog, /بدون HTML/);
});

test("TB-FE-ADMINRESULT-NARROWING-001 failure messages come from the result that actually failed", () => {
  // پیش‌تر پیام از شاخهٔ ok خوانده می‌شد؛ باید هر AdminResult مستقل narrow شود.
  assert.doesNotMatch(list, /pageResult\.ok \? sectionResult\.message : pageResult\.message/);
  assert.match(list, /if \(!pageResult\.ok\) \{\s*setBusy\(false\);\s*setMessageTone\("error"\);\s*setMessage\(pageResult\.message\);/);
  assert.match(list, /if \(!sectionResult\.ok\) \{\s*setBusy\(false\);\s*setMessageTone\("error"\);\s*setMessage\(sectionResult\.message\);/);
});

test("TB-FE-ADMINRESULT-NARROWING-001 retry button does not leak a MouseEvent into refresh", () => {
  assert.doesNotMatch(list, /onClick=\{refresh\}/);
  assert.match(list, /onClick=\{\(\) => refresh\(\)\}/);
});


test("create wizard handoff stores only navigation intent, scoped to the page, and consumes once", () => {
  const entries = new Map<string, string>();
  const storage = {
    getItem: (key: string) => entries.get(key) ?? null,
    setItem: (key: string, value: string) => { entries.set(key, value); },
    removeItem: (key: string) => { entries.delete(key); },
  };
  saveLandingWizardIntent(storage, "page-a", 0);
  assert.deepEqual(JSON.parse(entries.get("tooba.landing.openWizard.page-a")!), { insertAt: 0, mode: "create" });
  assert.equal(consumeLandingWizardIntent(storage, "page-b"), null);
  assert.deepEqual(consumeLandingWizardIntent(storage, "page-a"), { insertAt: 0, mode: "create" });
  assert.equal(consumeLandingWizardIntent(storage, "page-a"), null);
  saveLandingWizardIntent(storage, "page-a", null);
  assert.deepEqual(consumeLandingWizardIntent(storage, "page-a"), { insertAt: null, mode: "create" });
  for (const invalid of ["not json", "null", '{"mode":"edit","insertAt":0}', '{"mode":"create","insertAt":"0"}']) {
    storage.setItem("tooba.landing.openWizard.page-a", invalid);
    assert.equal(consumeLandingWizardIntent(storage, "page-a"), null);
    assert.equal(storage.getItem("tooba.landing.openWizard.page-a"), null);
  }
});
