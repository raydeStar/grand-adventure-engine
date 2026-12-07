const { test, expect } = require('@playwright/test');
const { join } = require('node:path');

const campaign = 'last-intermission';
const contestant = 'matinee-understudy';
const secret = process.env.GAE_FIRST_CONTACT_BROWSER_PLAYER_PASSWORD;
const playUrl = '/?campaign=' + campaign;

async function login(page,username,password) {
  const result = await page.request.post('/api/dashboard/auth/login',{data:{username,password}});
  expect(result.ok()).toBeTruthy();
}

test.describe('System Malfunction', () => {
  test.skip(process.env.GAE_SHOW_BROWSER !== 'true', 'Use the isolated System Malfunction launcher.');

  test('sets up the studio and opens a prize in the original User Flow', async ({page,browser}) => {
    const errors=[];
    page.on('pageerror',e=>errors.push(e.message));
    const player=await browser.newContext({baseURL:process.env.PLAYWRIGHT_BASE_URL});
    try {
      const stage=await player.newPage();
      stage.on('pageerror',e=>errors.push(e.message));
      expect((await stage.request.post('/api/dashboard/auth/register',{data:{username:contestant,password:secret}})).ok()).toBeTruthy();
      await login(page,process.env.GAE_DASHBOARD_ADMIN_USERNAME,process.env.GAE_DASHBOARD_ADMIN_PASSWORD);
      await page.goto('/first-contact.html');
      await page.getByText('Manage campaign',{exact:true}).click();
      const create=page.locator('#create');
      await create.getByLabel('ID',{exact:true}).fill(campaign);
      await create.getByLabel('Name',{exact:true}).fill('The Last Intermission');
      await create.getByLabel('Narrator voice').fill('A polite weather understudy.');
      await create.getByRole('button').click();
      await expect(page.locator('#setup-systems')).toBeVisible();
      const upload=page.locator('#library-import');
      await upload.getByLabel('Source ID').fill('playbill');
      await upload.getByLabel('Access').selectOption('public');
      await upload.getByLabel('Document').setInputFiles(join(__dirname,'../src/GAE.Dashboard.Api/wwwroot/campaigns/last-intermission.md'));
      await upload.getByRole('button',{name:'Queue import'}).click();
      await expect(page.locator('#library-jobs')).toContainText('complete',{timeout:45000});
      const source=page.locator('#sources li').filter({hasText:'playbill'}).first();
      await source.getByRole('button',{name:'Review claims'}).click();
      const entry=page.locator('#entries > li').filter({hasText:'paper thunder crank'}).first();
      await entry.getByText('Review claim',{exact:true}).click();
      await entry.getByLabel('Decision').selectOption('approved');
      await entry.getByRole('button',{name:'Save claim'}).click();
      await expect(entry).toContainText('approved');
      await page.getByRole('button',{name:'Approve starting rules'}).click();
      await expect(page.locator('#status')).toContainText('Starting rules pinned');
      await page.locator('#setup-voice').getByLabel('Humor').fill('Understated weather reports and impatient raincoats.');
      await page.getByRole('button',{name:'Save personality'}).click();
      await expect(page.locator('#status')).toContainText('Scene personality saved');
      await page.getByRole('button',{name:'Load The Last Intermission example'}).click();
      await expect(page.getByLabel('Exploration profile')).toHaveValue('source-anchors');
      await page.getByText('Reward tables, milestones, audience, sponsors and phases',{exact:true}).click();
      const editor=page.locator('#setup-policy');
      const policy=JSON.parse(await editor.inputValue());
      // The GM chooses a switch activation so the browser route is independent of social dice.
      policy.pools[0].signal='mechanism';
      await editor.fill(JSON.stringify(policy));
      await page.getByRole('button',{name:'Save optional systems'}).click();
      await expect(page.locator('#status')).toContainText('Campaign systems saved');
      await page.getByLabel('Dashboard username').fill(contestant);
      await page.getByRole('button',{name:'Enrol player'}).click();
      await expect(page.locator('#status')).toContainText('Player enrolled');
      await login(stage,contestant,secret);
      await stage.goto(playUrl);
      await stage.getByLabel('Starting mode').selectOption('high-chaos');
      await stage.getByRole('button',{name:'Preview origin'}).click();
      await stage.getByRole('button',{name:'Accept and begin'}).click();
      const act=stage.getByRole('button',{name:'activate Paper Thunder Crank',exact:true});
      await act.click();
      const panel=stage.locator('#campaign-backstage');
      await panel.locator('summary').click();
      await panel.getByRole('button',{name:"Open Understudy's Prop Tin"}).click();
      await expect(panel).toContainText(/Torch and [13] gold/);
      const state=await (await stage.request.get('/api/first-contact/'+campaign+'/uncharted/systems')).json();
      expect(state.boxes).toHaveLength(1);
      expect(state.boxes[0].reveal.item).toBe('Torch');
      expect(errors).toEqual([]);
    } finally { await player.close(); }
  });

  test('recovers the prize and its opening receipt after a dashboard restart', async ({page}) => {
    await login(page,contestant,secret);
    await page.goto(playUrl);
    const panel=page.locator('#campaign-backstage');
    await panel.locator('summary').click();
    await expect(panel).toContainText(/Torch and [13] gold/);
    await expect(panel.getByRole('button',{name:/Open Understudy/})).toHaveCount(0);
    const path='/api/first-contact/'+campaign+'/uncharted/';
    const data=await (await page.request.get(path+'systems')).json();
    const receipt=data.boxes[0].reveal.receipt;
    const journal=await (await page.request.get(path+'journal')).json();
    expect(journal.filter(e=>e.actionId===receipt && e.turn?.outcome==='opened')).toHaveLength(1);
    expect(journal.find(e=>e.actionId===receipt).turn.reveal).toEqual(data.boxes[0].reveal);
  });
});
