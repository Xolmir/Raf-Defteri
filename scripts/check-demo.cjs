// SPDX-License-Identifier: MIT
// Run against the local seeded demo with Playwright installed.
const { chromium } = require('playwright');
const assert = require('node:assert/strict');

async function verify(browser) {
    const page = await browser.newPage({ baseURL: process.env.DEMO_URL || 'http://127.0.0.1:5181' });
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
    await page.waitForSelector('.volume-summary');
    await page.waitForSelector('.volume-bio');
    await page.waitForSelector('.volume-related .tile');
    assert.equal(await page.innerText('.volume h1'), 'Dune');
    await check('/books?q=B-064', 375);
    assert.equal(await page.innerText('.tile h3'), 'Dune');
    await page.click('#theme-toggle');
    assert.equal(await page.getAttribute('html', 'data-theme'), 'light');
    await page.click('#theme-toggle');
    await check('/books');
    const genreOrder = await page.locator('.chips a').allTextContents();
    await page.click('.chips a:text-is("Distopya")');
    assert.deepEqual(await page.locator('.chips a').allTextContents(), genreOrder);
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
    assert.equal(await page.locator('.warning-group[open]').count(), 0);
    const card = await page.locator('.warning-group summary strong').first().innerText();
    await page.fill('.warning-filters input[name=q]', card);
    await page.selectOption('select[name=sort]', 'oldest');
    await page.click('.warning-filters button');
    await page.waitForURL('**/staff/warnings?**');
    assert.equal(await page.inputValue('[name=sort]'), 'oldest');
    assert.ok((await page.innerText('.warning-group')).includes(card));
    await check('/staff/warnings/new', 375);
    await page.fill('[data-target=warning-member]', 'Xolmir');
    await page.click('.suggest-item:has-text("Xolmir")');
    await page.waitForSelector('select[name=OduncId]');
    assert.ok(await page.inputValue('select[name=OduncId]'));
    assert.ok(await page.locator('select[name=OduncId] option').count() > 2);
    await check('/staff/return', 375);
    assert.deepEqual(await page.locator('.chips a').allTextContents(), genreOrder);
    await page.click('.chips a:text-is("Distopya")');
    assert.equal(await page.locator('.return-choice:has-text("Dune")').count(), 0);
    const suggestions = page.waitForResponse(r => r.url().includes('/suggest/open-loans') && r.url().includes('q=Dune'));
    await page.fill('#return-search', 'Dune');
    assert.deepEqual(await (await suggestions).json(), []);
    await page.click('.chips a:text-is("Bilim Kurgu")');
    await page.fill('#return-search', 'Dune');
    await page.press('#return-search', 'Enter');
    await page.waitForURL(url => url.searchParams.get('subject') === 'Bilim Kurgu' && url.searchParams.get('q') === 'Dune');
    assert.equal(await page.locator('.return-choice').count(), 2);
    await page.click('.return-choice:has-text("Özgür")');
    await page.waitForSelector('form[action="/staff/circulation/return"]');
    assert.equal(await page.inputValue('input[name=barcode]'), 'B-063');
    await check('/staff/lend?barcode=B-065', 375);
    assert.equal(await page.inputValue('input[name=Barcode]'), 'B-065');
    assert.equal(await page.inputValue('[data-target=selected-copy]'), 'Dune');
    await page.click('[data-days="365"]');
    assert.equal(await page.inputValue('[name=SureGun]'), '365');
    await page.fill('[name=SureGun]', '17');
    await page.waitForSelector('output.has-date');
    await page.click('[data-days=""]');
    assert.equal(await page.inputValue('[name=SureGun]'), '');
    await page.fill('[data-target=selected-member]', 'Ceren');
    await page.click('.suggest-item:has-text("Ceren")');
    assert.equal(await page.inputValue('input[name=CardNumber]'), 'U-007');
    assert.equal(await page.inputValue('[data-target=selected-member]'), 'Ceren Yıldız');
    await page.fill('[data-target=selected-copy]', '1984');
    await page.click('.suggest-item:has-text("1984")');
    assert.equal(await page.inputValue('[data-target=selected-copy]'), '1984');
    assert.ok((await page.inputValue('#selected-copy')).startsWith('B-'));
    await page.fill('[data-target=selected-copy]', 'another title');
    assert.equal(await page.inputValue('#selected-copy'), '');
    await check('/staff/loans', 375);
    await page.click('.report-options a[href*="groupBy=book"]');
    await page.locator('.report-group summary').first().press('Enter');
    await page.waitForSelector('.report-group h2 a[href^="/staff/books/"]');
    await check('/staff/debts', 375);
    const openDebts = Number(await page.innerText('.report-totals div:last-child dd'));
    await page.click('.report-options a:text-is("Tümü")');
    await page.locator('.report-group:has(td:text-is("Ödendi")) > summary').first().click();
    await page.waitForSelector('.report-group td:text-is("Ödendi")');
    assert.ok(Number(await page.innerText('.report-totals div:last-child dd')) > openDebts);
    await page.click('.report-options a:text-is("Ödenmemiş")');
    assert.equal(Number(await page.innerText('.report-totals div:last-child dd')), openDebts);
    for (const path of ['/staff/members/1', '/staff/books/27', '/books/27', '/authors/1', '/admin/audit']) {
        await check(path, 375);
        const groups = page.locator('details.fold');
        assert.ok(await groups.count() > 0, path);
        assert.equal(await page.locator('.fold[open]').count(), 0);
        await groups.first().locator(':scope > summary').press('Enter');
        await page.evaluate(() => window.dispatchEvent(new Event('beforeprint')));
        assert.equal(await page.locator('.fold:not([open])').count(), 0);
        await page.evaluate(() => window.dispatchEvent(new Event('afterprint')));
        assert.equal(await page.locator('.fold[open]').count(), 1);
        assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 375, path);
    }
    await check('/staff/members', 375);
    await page.waitForSelector('.member-report[data-status=yasakli][data-warned=yes]');
    for (const path of ['/staff/books?q=Dune', '/staff/authors?q=Frank']) {
        await check(path, 375);
        assert.equal(await page.locator('.fold[open]').count(), 0);
        for (const summary of await page.locator('.fold:has(.borrower-entry:has-text("Xolmir")) > summary').all()) await summary.click();
        await page.waitForSelector('.borrower-entry:has-text("Xolmir")');
    }
    await check('/', 1920);
    await page.click('.notification-toggle');
    await page.waitForSelector('.notification-item a[href^="/staff/loans"]');
    await page.click('.preferences form button');
    await page.waitForSelector('html[lang=en]');
    assert.ok(await page.evaluate(() => document.querySelector('.masthead-inner').offsetHeight < 100));
    await check("/staff/books/27/summary", 375);
    await page.fill("#summary-text", "bir iki üç");
    assert.match(await page.innerText("#summary-count"), /^3 words/);
    await check('/staff/books/new', 375);
    await page.fill('#author-filter', 'Orwell');
    await page.check('.author-picker label:visible input');
    await page.fill('#author-filter', 'Herbert');
    await page.check('.author-picker label:visible input:not(:checked)');
    assert.equal(await page.locator('.author-picker input:checked').count(), 2);
    await check('/account', 375);
    const member = await browser.newPage({ baseURL: process.env.DEMO_URL || 'http://127.0.0.1:5181' });
    await member.goto('/login');
    await member.fill('input[name=userName]', 'uye1');
    await member.fill('input[name=password]', 'Uye123!');
    await member.click('.editor button');
    await member.waitForURL('**/member');
    await member.click('.notification-toggle');
    await member.waitForSelector('.notification-item');
    assert.equal(await member.locator('.notification-item a[href^="/staff/"]').count(), 0);
    for (const path of ['/member', '/member/loans', '/member/debts', '/member/warnings']) {
        await member.goto(path);
        assert.ok(await member.locator('.fold').count() > 0, path);
        assert.equal(await member.locator('.fold[open]').count(), 0);
    }
    await member.close();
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
