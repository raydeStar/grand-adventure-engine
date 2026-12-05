(() => {
  'use strict';

  const $ = id => document.getElementById(id);
  const state = { campaign: '', admin: false, location: null, sources: [] };
  const path = value => encodeURIComponent(value);
  const current = suffix => '/' + path(state.campaign) + suffix;

  async function request(route, method = 'GET', body) {
    const response = await fetch('/api/first-contact' + route, {
      method,
      headers: { 'Content-Type': 'application/json', 'X-GAE-Request': 'first-contact' },
      body: body === undefined ? undefined : JSON.stringify(body)
    });
    if (response.status === 401) {
      window.location.assign('/');
      throw new Error('Sign in to open First Contact.');
    }
    if (!response.ok) {
      const problem = await response.json().catch(() => ({}));
      const error = new Error(problem.error || (response.status === 404 ? 'First Contact or this campaign is unavailable.' : 'The archive could not complete the request.'));
      error.status = response.status;
      throw error;
    }
    return response.status === 204 ? null : response.json();
  }

  function status(text, error = false) {
    $('status').textContent = text;
    $('status').dataset.error = error;
  }

  function element(tag, text) {
    const node = document.createElement(tag);
    node.textContent = text;
    return node;
  }

  function newActionId() {
    if (crypto.randomUUID) return crypto.randomUUID();
    const bytes = crypto.getRandomValues(new Uint8Array(16));
    bytes[6] = (bytes[6] & 15) | 64;
    bytes[8] = (bytes[8] & 63) | 128;
    const hex = Array.from(bytes, byte => byte.toString(16).padStart(2, '0')).join('');
    return [hex.slice(0, 8), hex.slice(8, 12), hex.slice(12, 16), hex.slice(16, 20), hex.slice(20)].join('-');
  }

  function report(error) {
    status(error.message, true);
  }

  function onForm(id, run) {
    $(id).addEventListener('submit', async event => {
      event.preventDefault();
      const button = event.submitter;
      if (button) button.disabled = true;
      try {
        await run(Object.fromEntries(new FormData(event.currentTarget)));
      } catch (error) {
        report(error);
      } finally {
        if (button) button.disabled = false;
      }
    });
  }

  function renderEntries(id, entries) {
    $(id).replaceChildren(...entries.map(entry => {
      const li = element('li', [entry.subject, entry.predicate, entry.value].join(' · '));
      const citation = entry.citation;
      const review = entry.contradiction ? ' · Contradiction' : '';
      const kind = entry.inference ? 'Inference' : entry.published ? 'Reviewed evidence' : 'Draft evidence';
      li.append(element('small', kind + review + ' · ' + entry.visibility));
      const evidence = document.createElement('details');
      evidence.append(element('summary', citation.sourceId + ' · revision ' + citation.revision + ' · offset ' + citation.offset),
        element('p', citation.quote), element('small', 'SHA-256 ' + citation.hash));
      li.append(evidence);
      return li;
    }));
  }

  async function loadEntries(query = '') {
    const campaign = state.campaign;
    const entries = await request(current('/encyclopedia?query=' + path(query)));
    if (campaign !== state.campaign) return;
    renderEntries('entries', entries);
    const places = entries.filter(entry => entry.kind === 'entity' && entry.value.toLowerCase() === 'location'
      && entry.published && entry.visibility === 'public' && !entry.inference && !entry.contradiction);
    $('places').replaceChildren(...[...new Set(places.map(entry => entry.subject))].map(name => {
      const option = document.createElement('option');
      option.value = name;
      return option;
    }));
  }

  function renderLocation(location) {
    state.location = location;
    $('dialogue').replaceChildren();
    const panel = $('location');
    panel.replaceChildren();
    if (!location) {
      panel.append(element('p', 'Name a destination to begin.'));
      return;
    }
    const scene = location.scene;
    const objectStatus = location.active ? 'active' : 'inactive';
    panel.append(element('h3', scene.name), element('p', 'The scene is ' + scene.atmosphere + '. ' + scene.detail),
      ...scene.constraints.filter(constraint => constraint !== scene.detail).map(constraint => element('p', constraint)),
      element('p', scene.npc + ' is here. ' + scene.object + ' is ' + objectStatus + '.'));
    const change = element('button', (location.active ? 'Deactivate ' : 'Activate ') + scene.object);
    change.addEventListener('click', async () => {
      change.disabled = true;
      try {
        await request(current('/change'), 'POST', {
          actionId: newActionId(), locationId: scene.id, objectId: scene.objectId,
          expectedVersion: location.version, active: !location.active
        });
        await look();
        status('The change is now part of the shared scene.');
      } catch (error) {
        if (error.status === 409) await look().catch(() => {});
        report(error);
      } finally {
        change.disabled = false;
      }
    });
    const talk = element('button', 'Talk to ' + scene.npc);
    talk.addEventListener('click', async () => {
      const campaign = state.campaign;
      try {
        const rows = await request(current('/talk?npc=' + path(scene.npcId)));
        if (campaign === state.campaign && state.location?.scene.id === scene.id) {
          renderEntries('dialogue', rows);
          status(rows.length ? scene.npc + ' shares what they know.' : 'No shared knowledge is available here.');
        }
      } catch (error) { report(error); }
    });
    panel.append(change, talk);
  }

  async function look() {
    const campaign = state.campaign;
    const result = await request(current('/look'));
    if (campaign === state.campaign) renderLocation(result.location);
  }

  async function loadSources() {
    const campaign = state.campaign;
    const sources = await request(current('/sources'));
    if (campaign !== state.campaign) return;
    state.sources = sources;
    $('sources').replaceChildren(...sources.map(source => {
      const label = source.published === source.number ? 'Published' : 'Awaiting review';
      const item = element('li', [source.sourceId, 'revision ' + source.number, source.visibility, label].join(' · '));
      if (source.published !== source.number) {
        const publish = element('button', 'Publish reviewed revision');
        publish.addEventListener('click', async () => {
          try {
            await request(current('/sources/' + path(source.sourceId) + '/publish/' + source.number), 'PUT');
            await Promise.all([loadSources(), loadEntries()]);
            status('Revision published.');
          } catch (error) { report(error); }
        });
        item.append(document.createTextNode(' '), publish);
      }
      return item;
    }));
  }

  async function activateCampaign(id) {
    state.campaign = id;
    $('uncharted-link').href = id ? 'uncharted.html?campaign=' + path(id) : 'uncharted.html';
    state.sources = [];
    $('play').hidden = $('knowledge').hidden = $('manage').hidden = !id;
    renderLocation(null);
    $('entries').replaceChildren();
    $('sources').replaceChildren();
    if (!id) return;
    const loads = [loadEntries(), look().catch(error => {
      if (!state.admin || error.status !== 404) throw error;
      if (state.campaign === id) $('play').hidden = true;
    })];
    if (state.admin) loads.push(loadSources());
    await Promise.all(loads);
  }

  async function loadCampaigns(selected) {
    const { admin, actor, campaigns } = await request('/campaigns');
    state.admin = admin;
    $('gm').hidden = !admin;
    $('board').hidden = false;
    $('campaign').replaceChildren(...campaigns.map(campaign => {
      const option = element('option', campaign.name);
      option.value = campaign.id;
      return option;
    }));
    if (selected && campaigns.some(campaign => campaign.id === selected)) $('campaign').value = selected;
    status(campaigns.length ? 'Signed in as ' + actor + '.' : 'No campaigns assigned to ' + actor + '.');
    await activateCampaign($('campaign').value);
  }

  onForm('explore', async data => {
    const campaign = state.campaign;
    const location = await request(current('/explore'), 'POST', data);
    if (campaign !== state.campaign) return;
    renderLocation(location);
    status('You arrive at ' + location.scene.name + '.');
  });
  onForm('search', data => loadEntries(data.query));
  onForm('create', async data => {
    await request('/campaigns', 'POST', data);
    await loadCampaigns(data.id);
  });
  onForm('member', async data => {
    await request(current('/members/' + path(data.actor)), 'PUT');
    await activateCampaign(state.campaign);
    status('Player enrolled.');
  });
  onForm('import', async data => {
    const sourceId = data.sourceId.trim();
    const expectedRevision = state.sources.find(source => source.sourceId === sourceId)?.number ?? 0;
    status('Compiling source…');
    await request(current('/sources'), 'POST', { ...data, sourceId, expectedRevision });
    await Promise.all([loadSources(), loadEntries()]);
    status('Draft compiled. Review its encyclopedia entries before publishing.');
  });
  onForm('grant', async data => {
    await request(current('/sources/' + path(data.source) + '/grant'), 'PUT',
      { kind: data.kind, subject: data.subject, granted: data.granted === 'true' });
    status('Knowledge access saved.');
  });
  $('look').addEventListener('click', () => look().catch(report));
  $('campaign').addEventListener('change', event => activateCampaign(event.target.value).catch(report));
  void request('/uncharted/status').then(() => { $('uncharted-link').hidden = false; }).catch(() => {});
  void loadCampaigns().catch(report);
})();
