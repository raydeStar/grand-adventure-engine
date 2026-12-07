const { readFileSync } = require('node:fs');
const { join } = require('node:path');
const { test, expect } = require('@playwright/test');

const campaign = 'unmapped-department';
const players = ['expedition-one', 'expedition-two'];
const secret = process.env.GAE_FIRST_CONTACT_BROWSER_PLAYER_PASSWORD;
const baseURL = process.env.PLAYWRIGHT_BASE_URL;
const scripted = process.env.GAE_UNCHARTED_BROWSER_SCRIPTED === 'true';
const directedPassages = scripted && process.env.FirstContact__Uncharted__EncounterConsequences?.toLowerCase() === 'true'
  && process.env.FirstContact__Uncharted__EncounterDirector?.toLowerCase() === 'true'
  && process.env.FirstContact__Uncharted__EncounterPalette__0 === 'mechanism';
const sidePassages = directedPassages || scripted && process.env.FirstContact__Uncharted__ConsequentialPassages?.toLowerCase() === 'true';
const sideDiscoveries = directedPassages && process.env.FirstContact__Uncharted__SidePassageDiscoveries?.toLowerCase() === 'true';
const clueFollowUps = scripted && process.env.FirstContact__Uncharted__ClueFollowUps?.toLowerCase() === 'true';
const routeAwareClues = clueFollowUps && process.env.FirstContact__Uncharted__RouteAwareClues?.toLowerCase() === 'true';
const roomLeads = scripted && process.env.FirstContact__Uncharted__RoomLeads?.toLowerCase() === 'true';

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

  async function previewInUserFlow(page, username) {
    const result = await page.request.post('/api/dashboard/auth/login', { data: { username, password: secret } });
    expect(result.ok()).toBeTruthy();
    await page.goto('/');
    await page.getByRole('link', { name: 'Department of Downward Mobility', exact: true }).click();
    await expect(page.locator('#workspace-user')).toBeVisible();
    await expect(page.locator('#command-input')).toBeDisabled();
    await page.getByLabel('Starting mode').selectOption('random');
    const previewed = page.waitForResponse(response => response.url().endsWith('/uncharted/origin/preview'));
    await page.getByRole('button', { name: 'Preview origin' }).click();
    const { draft } = await (await previewed).json();
    for (const possession of draft.possessions) await expect(page.locator('#campaign-origin-draft')).toContainText(possession);
    await page.getByRole('button', { name: 'Accept and begin' }).click();
    await expect(page.locator('#command-input')).toBeEnabled({ timeout: 65_000 });
    await expect(page.locator('#story-log')).toContainText(draft.hook);
    const sheet = await page.request.get('/api/first-contact/' + campaign + '/uncharted/sheet');
    expect((await sheet.json()).inventory.map(item => item.name)).toEqual(draft.possessions);
    return page.locator('#room-name').textContent();
  }

  async function publishSource(page, id, access, text) {
    const source = page.locator('#import');
    await source.getByLabel('Source ID').fill(id);
    await source.getByLabel('Access').selectOption(access);
    await source.getByLabel('Source text').fill(text);
    await source.getByRole('button', { name: 'Compile draft' }).click();
    await expect(page.getByRole('status')).toContainText('Draft compiled.');
    const revision = page.locator('#sources li').filter({ hasText: id });
    await revision.getByRole('button', { name: 'Publish reviewed revision' }).click();
    await expect(revision).toContainText('Published');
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
      await page.getByRole('link', { name: 'First Contact' }).click();
      await page.getByText('Manage campaign', { exact: true }).click();
      const create = page.locator('#create');
      await create.getByLabel('ID', { exact: true }).fill(campaign);
      await create.getByLabel('Name', { exact: true }).fill('Department of Downward Mobility');
      await create.getByLabel('Narrator voice').fill('Dry corporate absurdism');
      await create.getByRole('button', { name: 'Create', exact: true }).click();
      await expect(page.getByRole('combobox', { name: 'Campaign' })).toHaveValue(campaign);
      for (const actor of players) {
        const enrol = page.getByRole('button', { name: 'Enrol player' });
        await page.getByLabel('Dashboard username').fill(actor);
        await enrol.click();
        await expect(enrol).toBeEnabled();
        await expect(page.getByRole('status')).toHaveText('Player enrolled.');
      }
      const text = readFileSync(join(__dirname, '..', 'tests', 'GAE.Integration.Tests', 'Fixtures', 'Uncharted',
        'department-of-downward-mobility.md'), 'utf8');
      await publishSource(page, 'department', 'public', text);
      await page.getByRole('link', { name: 'Uncharted Territory' }).click();
      await page.getByText('GM controls', { exact: true }).click();
      await expect(page.getByLabel('Player agency')).toHaveValue(/.+/);
      await page.getByLabel('Humor').fill('Give exhausted clerks a dry wit and let quiet exchanges stay quiet.');
      await page.getByRole('button', { name: 'Save personality' }).click();
      await expect(page.getByRole('status')).toHaveText('Personality saved for future discoveries.');
      await expect(page.getByLabel('Starting rules')).toHaveValue(/.+/);
      await page.getByRole('button', { name: 'Pin rules for this campaign' }).click();
      await expect(page.locator('#ruleset-preview')).toContainText('Pinned revision');
      await signIn(second, players[1], secret);
      const starts = await Promise.all([previewInUserFlow(first, players[0]), preview(second, 'high-chaos')]);
      expect(starts[0]).not.toBe(starts[1]);
      if (scripted) {
        await page.getByRole('link', { name: 'First Contact' }).click();
        await page.getByText('Manage campaign', { exact: true }).click();
        await publishSource(page, 'night-docket', 'restricted', 'The night docket waits under a blue lamp.');
        const grant = page.locator('#grant');
        await grant.getByLabel('Source ID').fill('night-docket');
        await grant.getByLabel('Reader type').selectOption('npc');
        await grant.getByLabel('NPC name or location').fill('Temporary Stamp');
        await grant.getByRole('button', { name: 'Find NPCs' }).click();
        const picker = grant.getByRole('combobox', { name: 'NPC', exact: true });
        const matches = picker.locator('option').filter({ hasText: 'Temporary Stamp' });
        await expect(matches).toHaveCount(2);
        const chosen = matches.filter({ hasText: players[0] });
        await expect(chosen).toContainText(starts[0]);
        const npcId = await chosen.getAttribute('value');
        await picker.selectOption(npcId);
        const saving = page.waitForResponse(response => response.url().endsWith('/sources/night-docket/grant'));
        await grant.getByRole('button', { name: 'Save access' }).click();
        const saved = await saving;
        expect(saved.ok()).toBeTruthy();
        expect(saved.request().postDataJSON()).toEqual({ kind: 'npc', subject: npcId, granted: true });
        await expect(page.getByRole('status')).toHaveText('Knowledge access saved.');
      }
      const trailTurn = first.waitForResponse(reply => reply.url().endsWith('/uncharted/turns') && reply.request().method() === 'POST');
      await first.locator('#command-input').fill('go expedition trail');
      await first.locator('#command-submit').click();
      const trailReceipt = await trailTurn;
      expect(trailReceipt.ok()).toBeTruthy();
      const arrival = await trailReceipt.json();
      await expect(first.locator('#room-name')).toHaveText('Department of Downward Mobility');
      await first.reload();
      const restored = first.locator('#story-log .story-entry').filter({ hasText: '> go expedition trail' });
      await expect(restored).toHaveCount(1);
      await expect(restored.locator('.story-narration')).toHaveText(arrival.message);
      await first.goto('/uncharted.html?campaign=' + campaign);
      await expect(first.locator('#place')).toHaveText('Department of Downward Mobility');
      await send(second, 'go expedition trail');
      if (roomLeads) {
        const entrance = await first.locator('#place').textContent();
        const hearing = await send(first, 'Listen at the expedition entrance.');
        expect(hearing.outcome).toBe('observed');
        expect(hearing.roomAction).toBeUndefined();
        await expect(first.locator('#place')).toHaveText(entrance);
      }
      const explored = await send(first, 'Follow the ventilation shaft.');
      if (directedPassages) expect(explored.outcome).toBe('arrived');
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
      if (roomLeads) {
        const hearing = await send(first, 'Listen near the airflow lever.');
        expect(hearing.outcome).toBe('observed');
        expect(hearing.roomAction).toBe('activate Airflow Lever');
        await expect(first.locator('#log')).toContainText('Try “activate Airflow Lever”');
      }
      let feature = first.locator('#entities li').filter({ has: first.getByRole('button', { name: 'Activate', exact: true }) }).first();
      if (await feature.count() === 0) {
        await send(first, 'Search for a ventilation switch.');
        feature = first.locator('#entities li').filter({ has: first.getByRole('button', { name: 'Activate', exact: true }) }).first();
      }
      if (sidePassages) {
        await expect(first.getByRole('button', { name: 'Air Intake Crawlway (shut)', exact: true })).toBeVisible();
        await first.locator('#routes').getByRole('button', { name: 'Activate Airflow Lever', exact: true }).click();
      } else {
        await feature.getByRole('button', { name: 'Activate', exact: true }).click();
      }
      await expect(first.getByRole('button', { name: 'Deactivate', exact: true })).toBeVisible();
      await second.getByRole('button', { name: 'Look', exact: true }).click();
      await expect(second.getByRole('button', { name: 'Deactivate', exact: true })).toBeVisible();
      if (sidePassages) {
        await expect(second.getByRole('button', { name: 'Air Intake Crawlway', exact: true })).toBeVisible();
        if (sideDiscoveries) await expect(second.locator('#entities')).not.toContainText('Intake Flow Meter');
        expect((await send(second, 'go Air Intake Crawlway')).outcome).toBe('arrived');
        await expect(second.locator('#place')).toHaveText('Air Intake Landing');
        if (sideDiscoveries) {
          const meter = second.locator('#entities li').filter({ hasText: 'Intake Flow Meter' });
          await meter.getByRole('button', { name: 'Activate', exact: true }).click();
          await expect(meter.getByRole('button', { name: 'Deactivate', exact: true })).toBeVisible();
          expect((await send(first, 'go Air Intake Crawlway')).outcome).toBe('arrived');
          const shared = first.locator('#entities li').filter({ hasText: 'Intake Flow Meter' });
          await expect(shared.getByRole('button', { name: 'Deactivate', exact: true })).toBeVisible();
          expect((await send(first, 'back')).outcome).toBe('arrived');
        }
        expect((await send(second, 'back')).outcome).toBe('arrived');
      }
      if (clueFollowUps) {
        expect((await send(first, 'go ledger store')).outcome).toBe('arrived');
        expect((await send(first, 'search beneath the shelf')).outcome).toBe('encounter');
        const clueList = first.getByRole('list', { name: 'Clue follow-ups' });
        await expect(clueList).toContainText('Folded Dispatch Docket');
        const nextPassage = clueList.getByRole('button', { name: /^Toward Bureau of Unauthorized Air via / });
        if (routeAwareClues) await expect(nextPassage).toBeVisible();
        else await expect(clueList.getByRole('button')).toHaveCount(0);
        await second.getByRole('button', { name: 'Look', exact: true }).click();
        await expect(second.getByRole('list', { name: 'Clue follow-ups' })).not.toBeVisible();
        if (routeAwareClues) {
          await nextPassage.click();
          await expect(first.locator('#place')).toHaveText('Bureau of Unauthorized Air');
        } else {
          expect((await send(first, 'back')).outcome).toBe('arrived');
        }
        await clueList.getByRole('button', { name: 'Show Folded Dispatch Docket to Clerk Merrow' }).click();
        await expect(first.locator('#log')).toContainText('redirected the late delivery to the old kitchen hoist');
        await expect(clueList).toContainText('Confirmed');
      }
    } finally {
      await Promise.all(contexts.map(context => context.close()));
    }
  });

  test('recovers the uncharted scene after restart', async ({ page }) => {
    await signIn(page, players[1], secret);
    await expect(page.getByRole('button', { name: 'Deactivate', exact: true })).toBeVisible();
    if (scripted) await expect(page.locator('#place')).toHaveText('Bureau of Unauthorized Air');
    if (sidePassages) await expect(page.getByRole('button', { name: 'Air Intake Crawlway', exact: true })).toBeVisible();
    if (sideDiscoveries) {
      expect((await send(page, 'go Air Intake Crawlway')).outcome).toBe('arrived');
      const meter = page.locator('#entities li').filter({ hasText: 'Intake Flow Meter' });
      await expect(meter.getByRole('button', { name: 'Deactivate', exact: true })).toBeVisible();
      expect((await send(page, 'back')).outcome).toBe('arrived');
    }
    if (roomLeads) {
      const hearing = await send(page, 'Listen near the airflow lever.');
      expect(hearing.roomAction).toBe(sidePassages ? 'go Air Intake Crawlway' : 'inspect Airflow Lever');
    }
    if (clueFollowUps) {
      await expect(page.getByRole('list', { name: 'Clue follow-ups' })).not.toBeVisible();
      await signIn(page, players[0], secret);
      await expect(page.getByRole('list', { name: 'Clue follow-ups' })).toContainText('Folded Dispatch Docket · Clerk Merrow in Bureau of Unauthorized Air · Confirmed');
    }
  });
});
