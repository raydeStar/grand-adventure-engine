const { readFileSync } = require('node:fs');
const { join } = require('node:path');
const { test, expect } = require('@playwright/test');

const campaign = 'harbor-library';
const players = ['library-reader-one', 'library-reader-two'];
const password = process.env.GAE_FIRST_CONTACT_BROWSER_PLAYER_PASSWORD;
const usesCodex = process.env.GAE_FIRST_CONTACT_BROWSER_CODEX === 'true';

// Exercise the production dashboard and its real PostgreSQL state with a disposable campaign.
test.describe('Great Library', () => {
  test.skip(process.env.GAE_GREAT_LIBRARY_BROWSER !== 'true', 'Run scripts/test-first-contact.ps1 -Library -Scripted.');

  async function login(page, username, secret) {
    const response = await page.request.post('/api/dashboard/auth/login', { data: { username, password: secret } });
    expect(response.ok()).toBeTruthy();
    await page.goto('/first-contact.html');
    await expect(page.getByRole('heading', { name: 'First Contact' })).toBeVisible();
  }

  async function travel(page, destination) {
    await page.getByLabel('Place or alias').fill(destination);
    await page.getByRole('button', { name: 'Travel' }).click();
  }

  test('reviews a library upload and visits the same grounded location as two members', async ({ browser, page }) => {
    if (usesCodex) test.setTimeout(180_000);
    const contexts = await Promise.all(players.map(() => browser.newContext({ baseURL: process.env.PLAYWRIGHT_BASE_URL })));
    try {
      const readers = await Promise.all(contexts.map(context => context.newPage()));
      for (const [index, username] of players.entries()) {
        const response = await readers[index].request.post('/api/dashboard/auth/register', { data: { username, password } });
        expect(response.ok()).toBeTruthy();
      }
      await login(page, process.env.GAE_DASHBOARD_ADMIN_USERNAME, process.env.GAE_DASHBOARD_ADMIN_PASSWORD);
      await page.getByText('Manage campaign', { exact: true }).click();
      const create = page.locator('#create');
      await create.getByLabel('ID', { exact: true }).fill(campaign);
      await create.getByLabel('Name', { exact: true }).fill('Harbor Archive');
      await create.getByLabel('Narrator voice').fill('Quiet and salt-weathered');
      await create.getByRole('button', { name: 'Create', exact: true }).click();
      await expect(page.getByRole('combobox', { name: 'Campaign', exact: true })).toHaveValue(campaign);
      for (const username of players) {
        await page.getByLabel('Dashboard username').fill(username);
        await page.getByRole('button', { name: 'Enrol player' }).click();
        await expect(page.getByRole('status')).toHaveText('Player enrolled.');
      }

      const sentences = readFileSync(join(__dirname, '..', 'tests', 'GAE.Integration.Tests', 'Fixtures',
        'FirstContact', 'lantern-weir.md'), 'utf8').trim().split(/\r?\n/).slice(1);
      const html = '<article><h1>Harbor Ledger</h1>' + sentences.map(sentence => '<p>' + sentence + '</p>').join('') + '</article>';
      const upload = page.locator('#library-import');
      await upload.getByLabel('Source ID').fill('harbor-ledger');
      await upload.getByLabel('Format').selectOption('html');
      await upload.getByLabel('Access').selectOption('public');
      await upload.getByLabel('Document').setInputFiles({ name: 'harbor-ledger.html', mimeType: 'text/html', buffer: Buffer.from(html) });
      await upload.getByRole('button', { name: 'Queue import' }).click();
      await expect(page.locator('#library-jobs')).toContainText('complete', { timeout: usesCodex ? 120_000 : 45_000 });

      const source = page.locator('#sources li').filter({ hasText: 'harbor-ledger' });
      await source.getByText('Authority and release', { exact: true }).click();
      await source.getByLabel('Setting priority').fill('60');
      await source.getByLabel('Release at point').fill('2');
      await source.getByRole('button', { name: 'Save authority' }).click();
      await expect(page.getByRole('status')).toHaveText('Source authority saved.');
      await source.getByRole('button', { name: 'Review claims' }).click();
      const entries = page.locator('#entries > li');
      const pendingEvidence = entries.filter({ has: page.locator('small').filter({ hasText: ' · Source evidence · pending · ' }) });
      await expect(pendingEvidence).toHaveCount(sentences.length);
      if (!usesCodex) await expect(entries).toHaveCount(sentences.length);
      const sound = pendingEvidence.filter({ hasText: /Pump Gallery · sound · (?:a )?slow bell/ });
      await expect(sound).toHaveCount(1);
      await sound.getByText(/harbor-ledger · revision 1 · Harbor Ledger · offset/).click();
      await expect(sound.locator('blockquote')).toHaveText('The sound of Pump Gallery is a slow bell.');
      await sound.getByText('Review claim', { exact: true }).click();
      await sound.getByLabel('Decision').selectOption('corrected');
      await sound.getByLabel('Corrected value').fill('three quiet bells');
      await sound.getByRole('button', { name: 'Save claim' }).click();
      await expect(entries.filter({ hasText: 'Pump Gallery · sound · three quiet bells' })).toBeVisible();
      for (let left = sentences.length - 1; left > 0; left--) {
        const next = pendingEvidence.first();
        await next.getByText('Review claim', { exact: true }).click();
        await next.getByLabel('Decision').selectOption('approved');
        await next.getByRole('button', { name: 'Save claim' }).click();
        await expect(pendingEvidence).toHaveCount(left - 1);
      }

      const [first, second] = readers;
      await Promise.all(readers.map((reader, index) => login(reader, players[index], password)));
      await expect(first.locator('#entries > li')).toHaveCount(0);
      await travel(first, 'Lantern Landing');
      await expect(first.locator('#status')).toHaveAttribute('data-error', 'true');
      await page.getByLabel('Current point').fill('2');
      await page.getByRole('button', { name: 'Advance release point' }).click();
      await expect(page.getByRole('status')).toHaveText('Source release point saved.');

      await travel(first, 'Lantern Landing');
      await travel(second, 'Pump Gallery');
      const travelTimeout = usesCodex ? 45_000 : 5_000;
      await expect(first.locator('#location')).toContainText('Keeper Sedge', { timeout: travelTimeout });
      await expect(second.locator('#location')).toContainText('Bronze Valve is inactive.', { timeout: travelTimeout });
      await first.getByRole('button', { name: 'Activate Bronze Valve' }).click();
      await expect(first.locator('#location')).toContainText('Bronze Valve is active.');
      await second.getByRole('button', { name: 'Look', exact: true }).click();
      await expect(second.locator('#location')).toContainText('Bronze Valve is active.');
    } finally {
      await Promise.all(contexts.map(context => context.close()));
    }
  });

  test('restores reviewed claims and the shared change after restart', async ({ page }) => {
    await login(page, players[1], password);
    await expect(page.locator('#location')).toContainText('Bronze Valve is active.');
    await expect(page.locator('#entries')).toContainText('Pump Gallery · sound · three quiet bells');
    await expect(page.locator('#entries')).not.toContainText(' · Inference · ');
  });
});
