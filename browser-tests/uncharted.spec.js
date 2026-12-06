const { readFileSync } = require('node:fs');
const { join } = require('node:path');
const { test, expect } = require('@playwright/test');

const campaign = 'unmapped-department';
const players = ['expedition-one', 'expedition-two'];
const secret = process.env.GAE_FIRST_CONTACT_BROWSER_PLAYER_PASSWORD;
const baseURL = process.env.PLAYWRIGHT_BASE_URL;
const scripted = process.env.GAE_UNCHARTED_BROWSER_SCRIPTED === 'true';
const root = '/api/first-contact/';
const header = { 'X-GAE-Request': 'first-contact' };

test.describe('Uncharted Territory', () => {
  test.skip(process.env.GAE_UNCHARTED_BROWSER !== 'true', 'Use the disposable Uncharted demo launcher.');

  async function signIn(page, username, password) {
    const result = await page.request.post('/api/dashboard/auth/login', { data: { username, password } });
    expect(result.ok()).toBeTruthy();
    await page.goto('/');
    await page.getByRole('link', { name: 'First Contact' }).click();
    await page.getByRole('link', { name: 'Uncharted Territory' }).click();
    await expect(page.getByRole('heading', { name: 'Uncharted Territory' })).toBeVisible();
  }

  async function send(page, text) {
    const response = page.waitForResponse(reply => reply.url().endsWith('/uncharted/turns') && reply.request().method() === 'POST');
    await page.getByLabel('Your action').fill(text);
    await page.getByRole('button', { name: 'Act', exact: true }).click();
    const reply = await response;
    expect(reply.ok()).toBeTruthy();
    await expect(page.getByRole('button', { name: 'Act', exact: true })).toBeEnabled();
    return reply.json();
  }

  async function preview(page, mode) {
    await page.getByText('Generative Origins', { exact: true }).click();
    await page.getByRole('combobox', { name: 'Starting mode' }).selectOption(mode);
    await page.getByRole('button', { name: 'Preview origin' }).click();
    await page.getByRole('button', { name: 'Accept and begin' }).click();
    await expect(page.getByRole('status')).toHaveText('Your private introduction begins.', { timeout: 65_000 });
    return page.locator('#place').textContent();
  }

  test('plays and shares an uncharted scene', async ({ browser, page }) => {
    const contexts = await Promise.all(players.map(() => browser.newContext({ baseURL })));
    try {
      const [first, second] = await Promise.all(contexts.map(context => context.newPage()));
      for (const [index, player] of [first, second].entries()) {
        const registered = await player.request.post('/api/dashboard/auth/register',
          { data: { username: players[index], password: secret } });
        expect(registered.ok()).toBeTruthy();
      }
      await signIn(page, process.env.GAE_DASHBOARD_ADMIN_USERNAME, process.env.GAE_DASHBOARD_ADMIN_PASSWORD);
      const created = await page.request.post(root + 'campaigns', { headers: header, data: {
        id: campaign, name: 'Department of Downward Mobility', voice: 'Dry corporate absurdism'
      } });
      expect(created.ok()).toBeTruthy();
      for (const actor of players)
        expect((await page.request.put(root + campaign + '/members/' + actor, { headers: header })).ok()).toBeTruthy();
      const text = readFileSync(join(__dirname, '..', 'tests', 'GAE.Integration.Tests', 'Fixtures', 'Uncharted',
        'department-of-downward-mobility.md'), 'utf8');
      expect((await page.request.post(root + campaign + '/sources', { headers: header, data: {
        sourceId: 'department', text, format: 'markdown', visibility: 'public', expectedRevision: 0
      } })).ok()).toBeTruthy();
      expect((await page.request.put(root + campaign + '/sources/department/publish/1', { headers: header })).ok()).toBeTruthy();
      await page.goto('/uncharted.html');
      await page.getByText('GM controls', { exact: true }).click();
      await expect(page.getByLabel('Starting rules')).toHaveValue(/.+/);
      await page.getByRole('button', { name: 'Pin rules for this campaign' }).click();
      await expect(page.locator('#ruleset-preview')).toContainText('Pinned revision');
      await Promise.all([signIn(first, players[0], secret), signIn(second, players[1], secret)]);
      const starts = await Promise.all([preview(first, 'random'), preview(second, 'high-chaos')]);
      expect(starts[0]).not.toBe(starts[1]);
      await Promise.all([send(first, 'go expedition trail'), send(second, 'go expedition trail')]);
      const explored = await send(first, 'Follow the ventilation shaft.');
      if (explored.outcome === 'blocked') {
        const control = first.locator('#entities li').filter({ hasText: 'Release for' });
        await control.getByRole('button', { name: 'Activate', exact: true }).click();
        await expect(control.getByRole('button', { name: 'Deactivate', exact: true })).toBeVisible();
        expect((await send(first, 'follow the ventilation shaft')).outcome).toBe('arrived');
      } else {
        expect(explored.outcome).toBe('arrived');
      }
      expect((await send(second, 'follow ventilation shaft')).outcome).toBe('arrived');
      expect(await first.locator('#place').textContent()).toBe(await second.locator('#place').textContent());
      if (scripted)
        await expect(first.locator('#place')).toHaveText('Bureau of Unauthorized Air');
      let feature = first.locator('#entities li').filter({ has: first.getByRole('button', { name: 'Activate', exact: true }) }).first();
      if (await feature.count() === 0) {
        await send(first, 'Search for a ventilation switch.');
        feature = first.locator('#entities li').filter({ has: first.getByRole('button', { name: 'Activate', exact: true }) }).first();
      }
      await feature.getByRole('button', { name: 'Activate', exact: true }).click();
      await expect(first.getByRole('button', { name: 'Deactivate', exact: true })).toBeVisible();
      await second.getByRole('button', { name: 'Look', exact: true }).click();
      await expect(second.getByRole('button', { name: 'Deactivate', exact: true })).toBeVisible();
    } finally {
      await Promise.all(contexts.map(context => context.close()));
    }
  });

  test('recovers the uncharted scene after restart', async ({ page }) => {
    await signIn(page, players[1], secret);
    await expect(page.getByRole('button', { name: 'Deactivate', exact: true })).toBeVisible();
    if (scripted) await expect(page.locator('#place')).toHaveText('Bureau of Unauthorized Air');
  });
});
