// SPDX-License-Identifier: MIT
// Run against the local seeded demo with Playwright installed.
const { chromium } = require('playwright');
const assert = require('node:assert/strict');

async function verify(browser) {
    const page = await browser.newPage({ baseURL: 'http://127.0.0.1:5181' });
    page.setDefaultTimeout(6000);
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    page.on('response', response => {
        if (response.status() >= 400) errors.push(response.url());
    });
    async function check(path, width = 1280) {
        await page.setViewportSize({ width, height: 860 });
        const response = await page.goto(path);
        assert.equal(response.status(), 200);
        assert.equal(new URL(page.url()).pathname, path.split('?')[0]);
        assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), width, path);
        console.log(width, path);
    }

    await check('/');
    await check('/', 375);
    await page.click('[data-step="1"]');
    assert.equal(await page.innerText('.slide:visible h1'), 'Solaris');
    await page.click('.slide:visible .bookmark');
    await check('/saved', 375);
    assert.equal(await page.innerText('.tile h3'), 'Solaris');
    await page.click('.tile .bookmark');
    assert.equal(await page.locator('.tile').count(), 0);

    await check('/');
    await page.fill('.quick-search input', 'B-064');
    await page.waitForSelector('.suggest-item img');
    await page.click('.suggest-item');
    await page.waitForSelector('text=B-064');
    assert.equal(await page.innerText('.book-detail h1'), 'Dune');
    await check('/books?q=B-064', 375);
    assert.equal(await page.innerText('.tile h3'), 'Dune');
    await page.click('#theme-toggle');
    assert.equal(await page.getAttribute('html', 'data-theme'), 'light');
    await page.click('#theme-toggle');
    await check('/books');
    await page.click('.chips a:text-is("Distopya")');
    assert.equal(await page.innerText('.chips [aria-current]'), 'Distopya');
    await page.click('.preferences form button');
    await page.waitForSelector('html[lang=en]');
    await page.click('.preferences form button');
    await page.waitForSelector('html[lang=tr]');

    await check('/login');
    await page.fill('input[name=userName]', 'admin');
    await page.fill('input[name=password]', 'Admin123!');
    await page.click('.editor button');
    await page.waitForURL('**/admin');
    await check('/admin');
    await check('/admin', 375);
    await check('/staff');
    await check('/staff/warnings', 375);
    assert.ok(await page.locator('.warning-entry.is-active').count() > 0);
    const card = (await page.innerText('.warning-entry:first-of-type > a')).split(' · ').pop();
    await page.fill('.warning-filters input[name=q]', card);
    await page.selectOption('select[name=sort]', 'oldest');
    await page.click('.warning-filters button');
    await page.waitForURL('**/staff/warnings?**');
    assert.equal(await page.inputValue('[name=sort]'), 'oldest');
    assert.ok((await page.innerText('.warning-entry:first-of-type')).includes(card));
    await check('/staff/return', 375);
    await page.fill('#return-search', 'Dune');
    await page.press('#return-search', 'Enter');
    await page.waitForURL('**/staff/return?q=Dune');
    await page.click('.return-choice:has-text("Dune")');
    await page.waitForSelector('form[action="/staff/circulation/return"]');
    assert.equal(await page.inputValue('input[name=barcode]'), 'B-063');
    await check('/staff/lend?barcode=B-064', 375);
    assert.equal(await page.inputValue('input[name=Barcode]'), 'B-064');
    await check('/staff/books/new', 375);
    await page.fill('#author-filter', 'Orwell');
    await page.check('.author-picker label:visible input');
    await page.fill('#author-filter', 'Herbert');
    await page.check('.author-picker label:visible input:not(:checked)');
    assert.equal(await page.locator('.author-picker input:checked').count(), 2);
    await check('/account', 375);
    assert.deepEqual(errors, []);
}

(async () => {
    const browser = await chromium.launch();
    try { await verify(browser); }
    finally { await browser.close(); }
})().catch(error => {
    console.error(error);
    process.exitCode = 1;
});
