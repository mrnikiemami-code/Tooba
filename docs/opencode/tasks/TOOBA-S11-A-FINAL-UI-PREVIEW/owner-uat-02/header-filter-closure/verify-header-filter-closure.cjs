// TOOBA-S11-A OWNER-UAT-02 — shared selection dialog verification (G01–G06, G08).
// Real clicks only (no forced clicks / DOM injection). Preview on existing Next :3000.
const fs = require('fs');
const { chromium } = require('D:/Users/User/source/repos/SarvNewVer-opencode-iso-002/docs/ai/tasks/TB-SELLER-OFFER-SAFE-EDIT-AND-INVENTORY-INTEGRITY-283/browser/node_modules/playwright');

const out = require('path').join(__dirname, 'evidence');
fs.mkdirSync(out, { recursive: true });
const base = 'http://127.0.0.1:3000';
const checks = [];
const customerNetwork = [];
const ok = (id, pass, detail) => checks.push({ id, pass, detail });
const shot = (page, name) => page.screenshot({ path: `${out}/${name}.png`, fullPage: true });

async function gotoCustomers(page, locale = 'fa', owner = null) {
  await page.goto(`${base}/${locale}/admin/promotions/design-preview${owner ? '?previewOwner=' + owner : ''}`, { waitUntil: 'networkidle', timeout: 60000 });
  await page.waitForSelector('[data-testid="promotion-preview-campaigns"]', { timeout: 60000 });
  await page.click('[data-testid="promotion-preview-select-campaign-draft-bundle"]');
  await page.click('[data-testid="promotion-preview-nav-customers"]');
  await page.waitForTimeout(400);
  await page.click('[data-testid="promotion-target-mode-dynamic"]');
  await page.waitForTimeout(300);
}

async function addDirectCustomer(page, locale = 'fa', scope = 'include') {
  const testId = scope === 'include' ? 'promotion-target-include-builder-add-condition' : 'promotion-target-exclude-builder-add-condition';
  const label = locale === 'fa' ? 'انتخاب مستقیم مشتری' : 'Direct customer selection';
  await page.selectOption(`[data-testid="${testId}"]`, { label });
  await page.waitForTimeout(300);
}

async function openPicker(page) {
  const button = page.locator('[data-testid="promotion-customer-open-picker"]').last();
  await button.click();
  await page.waitForSelector('[data-testid="promotion-customer-picker-grid"]', { timeout: 30000 });
  await page.waitForSelector('[data-testid="promotion-customer-picker-grid"] .ag-row', { timeout: 30000 });
  await page.waitForTimeout(600);
}

const assert = require('node:assert/strict');
async function verify(browser, locale, width) {
  const context = await browser.newContext({ viewport: { width, height: 900 }, locale: locale === 'fa' ? 'fa-IR' : locale === 'ru' ? 'ru-RU' : 'en-US' });
  try {
    const page = await context.newPage();
    await gotoCustomers(page, locale);
    await addDirectCustomer(page, locale);
    await openPicker(page);
    const picker = page.getByTestId('promotion-customer-picker');
    const dialog = picker.locator('xpath=ancestor::dialog[1]');
    // AG Grid virtualizes columns: at narrow widths the status column is not rendered until the body scrolls.
    if (await picker.getByTestId('header-filter-trigger-status').count() === 0) {
      await picker.evaluate(() => {
        const viewport = document.querySelector('[data-testid="promotion-customer-picker-grid"] .ag-grid-viewport');
        if (viewport) viewport.scrollLeft = -5000;
      });
      await page.waitForTimeout(500);
    }
    const trigger = picker.getByTestId('header-filter-trigger-status');
    const popup = dialog.getByTestId('header-filter-popover-status');
    const count = picker.getByTestId('promotion-customer-picker-count');
    const selectionBefore = await count.innerText();
    const before = await dialog.boundingBox();
    const open = async () => { await trigger.click(); await popup.waitFor(); };
    const assertClosed = async () => { await popup.waitFor({ state: 'detached' }); assert.equal(await dialog.evaluate(node => node.open), true); };
    const hit = async () => popup.evaluate(node => {
      const box = node.querySelector('input[type="checkbox"]');
      if (!box) return false;
      const r = box.getBoundingClientRect();
      const hit = document.elementFromPoint(r.left+r.width/2,r.top+r.height/2);
      return hit === box || box.contains(hit);
    });
    await open();
    assert.equal(await hit(), true, 'checkbox must be hit-testable inside owning picker');
    const checkbox = popup.locator('input[type="checkbox"]').first();
    await checkbox.check();
    assert.equal(await checkbox.isChecked(), true);
    await page.waitForTimeout(200); // let the controlled checkbox state commit before Apply
    await shot(page, 'header-filter-'+locale+'-'+width);
    const apply = popup.getByRole('button', {name: locale === 'fa' ? 'اعمال' : 'Apply', exact: true});
    await apply.click();
    await assertClosed();
    await page.waitForFunction(() => document.querySelector('[data-testid="promotion-customer-picker"] [data-testid="header-filter-trigger-status"]')?.getAttribute('data-filter-active') === 'true');
    await open();
    await popup.getByRole('button', {name: locale === 'fa' ? 'پاک کردن' : 'Clear', exact: true}).click();
    await assertClosed();
    await page.waitForFunction(() => document.querySelector('[data-testid="promotion-customer-picker"] [data-testid="header-filter-trigger-status"]')?.getAttribute('data-filter-active') === 'false');
    await open();
    await page.keyboard.press('Escape');
    await assertClosed();
    await open();
    await popup.getByRole('button', {name: 'بستن', exact: true}).last().click();
    await assertClosed();
    assert.equal(await count.innerText(), selectionBefore);
    const after = await dialog.boundingBox();
    assert.ok(before && after && Math.abs(before.height-after.height)<=1 && Math.abs(before.width-after.width)<=1);
    await picker.getByTestId('promotion-customer-picker-cancel').click();
    await dialog.waitFor({state:'hidden'});
    ok('G03-G08-'+locale+'-'+width,true,{hitTest:true,apply:true,clear:true,escape:true,close:true,stableDimensions:true});
  } finally { await context.close(); }
}
(async()=>{
  const browser=await chromium.launch();
  try {
    for(const [locale,width] of [['fa',1440],['fa',768],['fa',390],['en',1440],['ru',1440]]) {
      try { await verify(browser,locale,width); } catch(error) {ok('G03-G08-'+locale+'-'+width,false,String(error.stack||error));}
    }
  } finally {
    await browser.close();
    fs.writeFileSync(require('path').join(out,'header-filter-closure.json'),JSON.stringify({checks},null,2));
    console.log(JSON.stringify({checks},null,2));
    if(checks.some(row=>!row.pass))process.exitCode=1;
  }
})().catch(error=>{console.error(error);process.exitCode=1;});
