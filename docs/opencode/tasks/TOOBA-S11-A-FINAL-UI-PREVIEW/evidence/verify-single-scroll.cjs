// Verifies the offer-selection dialog has exactly one scroll region (no nested/double scroll).
const fs = require('fs');
const { chromium } = require('D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright');

const out = 'D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/opencode/tasks/TOOBA-S11-A-FINAL-UI-PREVIEW/evidence';
const base = 'http://127.0.0.1:3000';
const checks = [];
const ok = (id, pass, detail) => checks.push({ id, pass, detail });

const measure = () => {
  const dialog = document.querySelector('dialog[open]');
  if (!dialog) return { error: 'no dialog' };
  const styleOf = (el) => getComputedStyle(el);
  const scrollables = [...dialog.querySelectorAll('*')]
    .filter((el) => {
      const overflowY = styleOf(el).overflowY;
      if (!(overflowY === 'auto' || overflowY === 'scroll') || el.scrollHeight <= el.clientHeight + 1) return false;
      // AG Grid keeps a hidden vertical-scroll sync element; it never shows a scrollbar.
      return !el.closest('.ag-body-vertical-scroll');
    })
    .map((el) => ({
      testid: el.getAttribute('data-testid'),
      cls: String(el.className).slice(0, 80),
      overflowY: styleOf(el).overflowY,
      scrollHeight: el.scrollHeight,
      clientHeight: el.clientHeight,
      barWidth: el.offsetWidth - el.clientWidth,
    }));
  const grid = dialog.querySelector('[data-testid="promotion-condition-offer-selector-grid"]');
  return {
    dialogScrolls: dialog.scrollHeight > dialog.clientHeight + 1,
    dialogOverflowY: styleOf(dialog).overflowY,
    bodyOverflow: document.body.style.overflow,
    gridFound: Boolean(grid),
    wrapperScrolls: grid ? grid.scrollHeight > grid.clientHeight + 1 : null,
    scrollables,
  };
};

async function openPicker(page) {
  await page.goto(`${base}/fa/admin/promotions/design-preview`, { waitUntil: 'networkidle', timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 60000 });
  await page.click('[data-testid="promotion-preview-select-campaign-draft-bundle"]');
  await page.waitForSelector('[data-testid="promotion-preview-nav-rule-builder"]', { timeout: 60000 });
  await page.click('[data-testid="promotion-preview-nav-rule-builder"]');
  await page.waitForTimeout(600);
  await page.getByText('انتخاب نوع شرط', { exact: true }).last().click();
  await page.waitForTimeout(400);
  await page.getByText('پیشنهاد فروش', { exact: true }).first().click();
  await page.waitForSelector('[data-testid="promotion-offer-open-picker"]', { timeout: 20000 });
  await page.click('[data-testid="promotion-offer-open-picker"]');
  await page.waitForSelector('[data-testid="promotion-condition-offer-selector-grid"]', { timeout: 20000 });
  await page.waitForTimeout(800);
}

(async () => {
  const browser = await chromium.launch();
  try {
    for (const [label, viewport] of [['desktop', { width: 1440, height: 700 }], ['narrow', { width: 390, height: 760 }]]) {
      const context = await browser.newContext({ viewport, locale: 'fa-IR' });
      const page = await context.newPage();
      await openPicker(page);
      const shotBefore = `${out}/screens/single-scroll-${label}.png`;
      await page.screenshot({ path: shotBefore });
      const desktop = await page.evaluate(measure);
      const single = desktop.scrollables && desktop.scrollables.length === 1
        && desktop.scrollables[0].testid === 'promotion-condition-offer-selector-grid';
      ok(`single-scroll:${label}`, Boolean(single && !desktop.dialogScrolls && desktop.dialogOverflowY === 'hidden' && desktop.bodyOverflow === 'hidden' && desktop.wrapperScrolls === true), desktop);
      await page.click('[data-testid="promotion-condition-offer-selector-cancel"]');
      await page.waitForTimeout(500);
      const restored = await page.evaluate(() => ({ bodyOverflow: document.body.style.overflow, dialogOpen: Boolean(document.querySelector('dialog[open]')) }));
      ok(`scroll-restore:${label}`, restored.bodyOverflow !== 'hidden' && !restored.dialogOpen, restored);
      await context.close();
    }
  } catch (error) {
    checks.push({ id: 'exception', pass: false, detail: String(error && error.stack || error) });
  } finally {
    fs.writeFileSync(`${out}/single-scroll-evidence.json`, JSON.stringify({ checks }, null, 2));
    await browser.close();
    const failed = checks.filter((row) => !row.pass);
    console.log(JSON.stringify({ total: checks.length, failed }, null, 2));
  }
})().catch((error) => { console.error(error); process.exit(1); });
