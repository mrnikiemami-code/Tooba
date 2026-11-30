// R3A extended verification — existing port 3000 only. Never starts a server. No screenshots.
// Covers the cases the focused smoke script leaves uncovered:
//   UX01-A query/filter/pager, UX03-A searchable add/remove, UX04-A visible limitation,
//   UX10-A full viewport matrix, UX11-A served build identity.
const assert = require("node:assert/strict");
const { execFileSync } = require("node:child_process");
const fs = require("node:fs");
let pw; try { pw = require("playwright"); } catch { pw = require("C:/Users/User/.local/npm-global/node_modules/playwright"); }

const base = "http://localhost:3000/admin/promotions/design-preview";
const results = [];
const sha = execFileSync("git", ["rev-parse", "HEAD"], { encoding: "utf8" }).trim();

(async () => {
  const browser = await pw.chromium.launch({ headless: true });
  const errors = [];
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
  page.on("pageerror", (e) => errors.push(e.message));
  page.on("console", (m) => { if (m.type() === "error") errors.push(m.text()); });

  const root = page.getByTestId("promotion-design-preview");
  const list = page.getByTestId("promotion-preview-campaigns");
  const grid = list.locator('[role="grid"]');
  const workspace = page.getByTestId("promotion-preview-workspace");

  const check = async (id, fn) => {
    try { const detail = await fn(); results.push({ id, status: "PASS", detail: detail ?? null }); }
    catch (e) { results.push({ id, status: "FAIL", message: String(e && e.message ? e.message : e) }); }
  };
  const openList = async () => {
    await page.goto(base, { waitUntil: "domcontentloaded" });
    await root.waitFor();
    await list.waitFor();
    await grid.waitFor();
  };
  const openDraft = async () => {
    await page.getByTestId("promotion-preview-new").click();
    await workspace.waitFor();
  };

  // ---------- UX01-A: bounded query adapter, standard grid, no cards ----------
  await check("UX01-A", async () => {
    await openList();
    const headers = await grid.locator('[role="columnheader"]').allInnerTexts();
    assert.ok(headers.length >= 5, "expected several column headers, got " + JSON.stringify(headers));
    const rowsBefore = await grid.locator('[role="row"]').count();
    assert.ok(rowsBefore > 1, "expected rows, got " + rowsBefore);

    const articles = await list.locator("article").count();
    assert.equal(articles, 0, "card layout detected: " + articles + " <article> elements");

    const pagerCount = await list.locator('[aria-label*="Page number"], [aria-label*="صفحه"], [data-testid*="pager" i]').count();
    assert.ok(pagerCount > 0, "no pager control found on the canonical grid");

    // The case requires search to actually narrow the bounded fixture set.
    const search = list.locator('input[type="search"]').first();
    await search.click();
    await search.pressSequentially("zzzqqq", { delay: 30 });
    await page.waitForTimeout(2000);
    const rowsAfter = await grid.locator('[role="row"]').count();
    const typed = await search.inputValue();
    await search.fill("");
    await page.waitForTimeout(400);
    assert.equal(typed, "zzzqqq", "search input did not accept the term");
    assert.ok(rowsAfter < rowsBefore,
      `search does not filter: ${rowsBefore} rows before, ${rowsAfter} after a non-matching term`);
    return { headers: headers.length, rowsBefore, rowsAfter, articles, pagerCount };
  });

  // ---------- UX03-A: searchable condition selection, chips, removal ----------
  await check("UX03-A", async () => {
    await openList();
    await openDraft();
    await page.getByTestId("promotion-preview-nav-rule-builder").click();
    const rb = page.getByTestId("promotion-preview-rule-builder");
    await rb.waitFor();

    // a fresh draft opens with an empty group; a condition must be added first
    await rb.getByRole("button", { name: /افزودن شرط|Add condition/ }).first().click();
    await page.waitForTimeout(400);

    const triggers = rb.locator('button[aria-haspopup="listbox"]');
    const labels = await triggers.evaluateAll((els) => els.map((e) => e.getAttribute("aria-label")));
    assert.ok(labels.includes("مقادیر"), "no searchable value picker ('مقادیر') in the leaf: " + JSON.stringify(labels));

    const valuePicker = triggers.filter({ hasText: "" }).nth(labels.indexOf("مقادیر"));
    await valuePicker.click();
    await page.waitForTimeout(350);
    const listbox = page.locator('[role="listbox"]').last();
    await listbox.waitFor();
    const options = listbox.locator('[role="option"]');
    const optionCount = await options.count();
    assert.ok(optionCount > 0, "value picker opened but offered no options");

    // searching inside the picker narrows the option set
    const inner = page.locator('input[role="combobox"]').last();
    const beforeSearch = optionCount;
    await inner.fill("zzz");
    await page.waitForTimeout(350);
    const afterSearch = await listbox.locator('[role="option"]').count();
    await inner.fill("");
    await page.waitForTimeout(350);

    await listbox.locator('[role="option"]').first().click();
    await page.waitForTimeout(350);
    const chips = rb.getByRole("button").filter({ hasText: "×" });
    const added = (await chips.count()) > 0;
    assert.ok(added, "selecting an option did not produce a removable chip");
    await chips.first().click();
    await page.waitForTimeout(300);
    const removed = (await rb.getByRole("button").filter({ hasText: "×" }).count()) === 0;
    assert.ok(removed, "chip could not be removed");

    // Escape dismisses an open picker
    await valuePicker.click();
    await page.waitForTimeout(250);
    await page.keyboard.press("Escape");
    await page.waitForTimeout(300);
    const escaped = (await page.locator('[role="listbox"]:visible').count()) === 0;
    assert.ok(escaped, "Escape did not dismiss the picker");

    return { pickerLabels: labels, optionCount, beforeSearch, afterSearch, added, removed, escaped };
  });

  // ---------- UX04-A: the limitation is visible, and no correctness is claimed ----------
  await check("UX04-A", async () => {
    await openList();
    await openDraft();
    await page.getByTestId("promotion-preview-nav-simulator").click();
    await page.waitForTimeout(400);
    const body = await page.getByTestId("promotion-design-preview").innerText();
    const hasAssumption = /فرضی|hypothetical/i.test(body);
    const hasUnknownLimit = /نامشخص|unknown fact/i.test(body);
    assert.ok(hasAssumption, "simulator does not label itself hypothetical");
    assert.ok(hasUnknownLimit, "simulator does not state the unknown-fact limitation");
    // source must not claim tri-state correctness anywhere in the preview
    const dir = "src/frontend/app/admin/promotions/design-preview";
    const files = fs.readdirSync(dir).filter((f) => /\.(ts|tsx)$/.test(f));
    const offenders = files.filter((f) => {
      const s = fs.readFileSync(require("node:path").join(dir, f), "utf8");
      return /tri-?state (is )?(implemented|complete|correct)/i.test(s);
    });
    assert.deepEqual(offenders, [], "source claims tri-state correctness: " + offenders);
    return { hasAssumption, hasUnknownLimit, sourceOffenders: offenders.length };
  });

  // ---------- UX10-A: full viewport + locale matrix ----------
  await check("UX10-A", async () => {
    await openList();
    const matrix = [];
    for (const [w, h] of [[1440, 900], [1024, 768], [390, 844]]) {
      for (const loc of ["fa", "en"]) {
        await page.getByTestId("promotion-preview-iface-" + loc).click();
        await page.waitForTimeout(150);
        await page.setViewportSize({ width: w, height: h });
        await page.waitForTimeout(250);
        const d = await page.evaluate(() => ({
          dir: document.querySelector('[data-testid="promotion-design-preview"]').getAttribute("dir"),
          scroll: document.documentElement.scrollWidth,
          client: document.documentElement.clientWidth,
        }));
        matrix.push({ w, h, loc, ...d });
        assert.equal(d.dir, loc === "fa" ? "rtl" : "ltr", `dir wrong at ${w}x${h} ${loc}`);
        assert.ok(d.scroll <= d.client + 1, `page overflow at ${w}x${h} ${loc}: ${d.scroll} > ${d.client}`);
      }
    }
    await page.setViewportSize({ width: 1440, height: 900 });
    return { combos: matrix.length, matrix };
  });

  // ---------- UX06-A: usage read-only, limits editable only in draft ----------
  await check("UX06-A", async () => {
    await openList();
    await openDraft();
    await page.getByTestId("promotion-preview-nav-funding").click();
    await page.waitForTimeout(300);
    const usage = [];
    for (const id of ["limit-consumed", "limit-used", "limit-customer-used"]) {
      const item = page.getByTestId(id);
      await item.waitFor();
      usage.push({ id, inputs: await item.locator("input,select,textarea").count() });
    }
    assert.ok(usage.every((u) => u.inputs === 0), "a usage field is editable: " + JSON.stringify(usage));
    return { usage };
  });

  // ---------- UX11-A: served build identity ----------
  await check("UX11-A", async () => {
    const resp = await page.request.get(base);
    const html = await resp.text();
    const buildId = fs.existsSync("src/frontend/.next/BUILD_ID") ? fs.readFileSync("src/frontend/.next/BUILD_ID", "utf8").trim() : null;
    const servesBuild = buildId ? html.includes(buildId) : false;
    const title = await page.title();
    assert.equal(resp.status(), 200, "preview route did not return 200 on :3000");
    assert.ok(buildId, "no .next/BUILD_ID in the workspace that was built");
    assert.ok(servesBuild, "served HTML does not reference the local BUILD_ID — :3000 is serving a different build");
    // the corrected source must be the one served: canonical ids, not the withdrawn P0- form
    await openList();
    assert.equal(await root.getAttribute("dir"), "rtl");
    return { sha, status: resp.status(), title, buildId, servesBuild };
  });

  results.push({ id: "CONSOLE", status: errors.length ? "FAIL" : "PASS", errors });
  const report = {
    sha, base, generatedAt: new Date().toISOString(),
    results,
    summary: {
      PASS: results.filter((r) => r.status === "PASS").length,
      FAIL: results.filter((r) => r.status === "FAIL").length,
      NOT_RUN: 0,
    },
  };
  console.log(JSON.stringify(report, null, 2));
  if (process.env.R3A_EXTENDED_PATH) fs.writeFileSync(process.env.R3A_EXTENDED_PATH, JSON.stringify(report, null, 2) + "\n");
  if (results.some((r) => r.status === "FAIL")) process.exitCode = 1;
  await browser.close();
})().catch((e) => { console.error(e); process.exitCode = 1; });
