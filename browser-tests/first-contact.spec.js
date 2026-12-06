const { readFileSync } = require('node:fs');
const { join } = require('node:path');
const { test, expect } = require('@playwright/test');

const campaign = 'lantern-browser';
const players = ['weir-reader-one', 'weir-reader-two'];
const secret = process.env.GAE_FIRST_CONTACT_BROWSER_PLAYER_PASSWORD;

// Drive the same browser views before and after a real dashboard process restart.
test.describe('First Contact', () => {
  test.skip(process.env.GAE_FIRST_CONTACT_BROWSER !== '1', 'Run scripts/test-first-contact.ps1 against an isolated model-backed stack.');

  async function login(page, username, password) {
    const response = await page.request.post('/api/dashboard/auth/login', { data: { username, password } });
    expect(response.ok()).toBeTruthy();
    await page.goto('/');
    await page.getByRole('link', { name: 'First Contact' }).click();
    await expect(page.getByRole('heading', { name: 'First Contact' })).toBeVisible();
  }

  async function explore(page, destination) {
    await page.getByLabel('Place or alias').fill(destination);
    await page.getByRole('button', { name: 'Travel' }).click();
    await expect(page.getByRole('heading', { name: 'Pump Gallery' })).toBeVisible({ timeout: 45_000 });
  }

  test('imports reviewed evidence and shares a playable scene', async ({ browser, page }) => {
    const contexts = await Promise.all(players.map(() => browser.newContext({ baseURL: process.env.PLAYWRIGHT_BASE_URL })));
    try {
      const memberPages = await Promise.all(contexts.map(context => context.newPage()));
      for (let index = 0; index < players.length; index++) {
        const response = await memberPages[index].request.post('/api/dashboard/auth/register',
          { data: { username: players[index], password: secret } });
        expect(response.ok()).toBeTruthy();
      }
      await login(page, process.env.GAE_DASHBOARD_ADMIN_USERNAME, process.env.GAE_DASHBOARD_ADMIN_PASSWORD);
      await page.getByText('Manage campaign', { exact: true }).click();
      const create = page.locator('#create');
      await create.getByLabel('ID', { exact: true }).fill(campaign);
      await create.getByLabel('Name', { exact: true }).fill('The Lantern Weir');
      await create.getByLabel('Narrator voice').fill('Quiet, salt-weathered, and observant');
      await create.getByRole('button', { name: 'Create', exact: true }).click();
      await expect(page.getByRole('combobox', { name: 'Campaign', exact: true })).toHaveValue(campaign);
      for (const player of players) {
        await page.getByLabel('Dashboard username').fill(player);
        await page.getByRole('button', { name: 'Enrol player' }).click();
        await expect(page.getByRole('status')).toHaveText('Player enrolled.');
      }
      const source = readFileSync(join(__dirname, '..', 'tests', 'GAE.Integration.Tests', 'Fixtures',
        'FirstContact', 'lantern-weir.md'), 'utf8');
      await page.locator('#import').getByLabel('Source ID').fill('atlas');
      await page.locator('#import').getByRole('combobox', { name: 'Access', exact: true }).selectOption('public');
      await page.getByLabel('Source text').fill(source);
      await page.getByRole('button', { name: 'Compile draft' }).click();
      await expect(page.getByRole('status')).toContainText('Draft compiled.', { timeout: 65_000 });
      await expect(page.locator('#entries')).toContainText('Keeper Sedge');
      await page.getByRole('button', { name: 'Publish reviewed revision' }).click();
      await expect(page.getByRole('status')).toHaveText('Revision published.');

      const [first, second] = memberPages;
      await Promise.all(memberPages.map((member, index) => login(member, players[index], secret)));
      await explore(first, 'Lantern Landing');
      await explore(second, 'Pump Gallery');
      await expect(second.locator('#location')).toContainText('Bronze Valve is inactive.');
      await first.getByRole('button', { name: 'Talk to Keeper Sedge' }).click();
      await expect(first.locator('#dialogue')).toContainText('Keeper Sedge', { timeout: 45_000 });
      await first.getByRole('button', { name: 'Activate Bronze Valve' }).click();
      await expect(first.locator('#location')).toContainText('Bronze Valve is active.');
      await second.getByRole('button', { name: 'Look', exact: true }).click();
      await expect(second.locator('#location')).toContainText('Bronze Valve is active.');
    } finally {
      await Promise.all(contexts.map(context => context.close()));
    }
  });

  test('recovers the same scene and shared state after restart', async ({ page }) => {
    await login(page, players[1], secret);
    await expect(page.getByRole('heading', { name: 'Pump Gallery' })).toBeVisible();
    await expect(page.locator('#location')).toContainText('Bronze Valve is active.');
    await expect(page.locator('#entries')).toContainText('Lantern Landing');
  });
});
