(() => {
  'use strict';

  const $ = id => document.getElementById(id);
  const state = { campaign: '', admin: false, scene: null, origin: null, pending: null, busy: false };
  const route = path => '/' + encodeURIComponent(state.campaign) + '/uncharted/' + path;

  async function request(path, method = 'GET', data) {
    const response = await fetch('/api/first-contact' + path, {
      method,
      headers: { 'Content-Type': 'application/json', 'X-GAE-Request': 'first-contact' },
      body: data === undefined ? undefined : JSON.stringify(data)
    });
    if (response.status === 401) window.location.assign('/');
    if (!response.ok) {
      const problem = await response.json().catch(() => ({}));
      const error = new Error(problem.error || 'This expedition is unavailable.');
      error.status = response.status;
      throw error;
    }
    return response.status === 204 ? null : response.json();
  }

  function label(tag, text) {
    const node = document.createElement(tag);
    node.textContent = text;
    return node;
  }

  function status(text, error = false) {
    $('status').textContent = text;
    $('status').dataset.error = error;
  }

  function report(error) {
    status(error.message, true);
  }

  function turnId() {
    if (crypto.randomUUID) return crypto.randomUUID();
    const bytes = crypto.getRandomValues(new Uint8Array(16));
    bytes[6] = (bytes[6] & 15) | 64;
    bytes[8] = (bytes[8] & 63) | 128;
    const hex = Array.from(bytes, byte => byte.toString(16).padStart(2, '0')).join('');
    return hex.replace(/^(.{8})(.{4})(.{4})(.{4})(.{12})$/, '$1-$2-$3-$4-$5');
  }

  function button(text, action) {
    const node = label('button', text);
    node.type = 'button';
    node.addEventListener('click', () => {
      $('action').value = action;
      $('turn').requestSubmit();
    });
    return node;
  }

  function render(scene) {
    state.scene = scene;
    $('place').textContent = scene.place.name;
    $('description').textContent = scene.place.description;
    $('routes').replaceChildren(...scene.passages.map(passage => button(
      passage.name + (passage.blocked ? ' (shut)' : ''), 'go ' + passage.name)));
    $('entities').replaceChildren(...scene.entities.map(entity => {
      const line = label('li', entity.name + ' — ' + entity.description);
      if (entity.kind === 'feature')
        line.append(' ', button(entity.active ? 'Deactivate' : 'Activate',
          (entity.active ? 'deactivate ' : 'activate ') + entity.name));
      if (entity.kind === 'npc' || entity.kind === 'creature')
        line.append(' ', button('Talk', 'talk to ' + entity.name));
      return line;
    }));
    $('history').replaceChildren(...scene.recentEvents.map(event => label('li', event)));
  }

  async function look() {
    const campaign = state.campaign;
    const scene = await request(route('scene'));
    if (campaign !== state.campaign) return;
    $('play').hidden = $('archive').hidden = false;
    render(scene);
  }

  function renderOrigin(origin, canPreview) {
    state.origin = origin;
    $('origin').hidden = !canPreview && !origin?.accepted;
    $('origin-form').hidden = !canPreview;
    $('origin-accept').hidden = !canPreview || !origin;
    $('origin-preview').textContent = origin ? 'Revise or reroll' : 'Preview origin';
    const panel = $('origin-draft');
    panel.replaceChildren();
    if (!origin) return;
    const draft = origin.draft;
    panel.append(label('h2', draft.name), label('p', draft.background),
      label('p', draft.startingPlace + ' · ' + draft.circumstances), label('p', draft.hook));
    if (draft.possessions.length) panel.append(label('p', 'Starting possessions · ' + draft.possessions.join(', ')));
    if (draft.proficiencies.length) panel.append(label('p', 'Proficiencies · ' + draft.proficiencies.join(', ')));
    if (origin.declinedBenefits.length)
      panel.append(label('p', 'Outside the starting allowances · ' + origin.declinedBenefits.join(', ')));
  }

  async function loadOrigin() {
    const campaign = state.campaign;
    const result = await request(route('origin'));
    if (campaign === state.campaign) renderOrigin(result.origin, result.canPreview);
  }

  async function changeCampaign(campaign) {
    state.campaign = campaign;
    state.scene = state.pending = null;
    renderOrigin(null, false);
    $('log').replaceChildren();
    $('knowledge').replaceChildren();
    $('play').hidden = $('archive').hidden = true;
    $('gm').hidden = !state.admin || !campaign;
    if (!campaign) return;
    if (state.admin) {
      const profile = await request(route('personality'));
      if (campaign !== state.campaign) return;
      for (const [name, value] of Object.entries(profile)) $('profile').elements.namedItem(name).value = value;
    }
    try {
      await Promise.all([look(), loadOrigin()]);
      if (campaign === state.campaign) status('Ready to explore.');
    } catch (error) {
      if (campaign !== state.campaign) return;
      if (!state.admin || error.status !== 404) throw error;
      status('Enrol this account in First Contact to play this campaign.');
    }
  }

  async function play(text) {
    if (!state.scene || state.busy || !text) return;
    state.busy = true;
    $('campaign').disabled = true;
    $('turn').querySelector('button').disabled = true;
    const scene = state.scene;
    const picked = state.pending?.text === text ? state.pending : {
      actionId: turnId(), sceneId: scene.place.id, expectedVersion: scene.version, text
    };
    state.pending = picked;
    status('Resolving your action…');
    try {
      const result = await request(route('turns'), 'POST', picked);
      state.pending = null;
      $('action').value = '';
      const line = label('li', text);
      line.append(label('p', result.message));
      $('log').append(line);
      while ($('log').childElementCount > 30) $('log').firstElementChild.remove();
      await look();
      if (!$('origin-form').hidden) await loadOrigin();
      const check = result.check;
      status(check ? check.skill + (check.success ? ' check succeeded.' : ' check fell short.') : 'Ready to explore.');
    } catch (error) {
      if (error.status) state.pending = null;
      if (error.status === 409) await look().catch(() => {});
      report(error);
    } finally {
      state.busy = false;
      $('campaign').disabled = false;
      $('turn').querySelector('button').disabled = false;
      $('action').focus();
    }
  }

  function onForm(id, handle) {
    $(id).addEventListener('submit', event => {
      event.preventDefault();
      const data = Object.fromEntries(new FormData(event.currentTarget));
      void handle(data).catch(report);
    });
  }

  onForm('turn', data => play(data.action.trim()));
  onForm('origin-form', async data => {
    const campaign = state.campaign;
    $('origin-preview').disabled = true;
    status('Preparing a private preview…');
    try {
      const origin = await request(route('origin/preview'), 'POST',
        { ...data, requestId: turnId(), expectedRevision: state.origin?.revision ?? 0 });
      if (campaign !== state.campaign) return;
      renderOrigin(origin, true);
      status('Review the origin before accepting.');
    } finally {
      $('origin-preview').disabled = false;
    }
  });
  onForm('recall', async data => {
    const campaign = state.campaign;
    const rows = await request(route('knowledge?query=' + encodeURIComponent(data.query)));
    if (campaign !== state.campaign) return;
    $('knowledge').replaceChildren(...rows.map(row => {
      const line = label('li', [row.subject, row.predicate, row.value].join(' · '));
      line.append(label('small', row.citation.sourceId + ' revision ' + row.citation.revision + ' · ' + row.citation.quote));
      return line;
    }));
  });
  onForm('profile', async data => {
    await request(route('personality'), 'PUT', data);
    status('Personality saved for future discoveries.');
  });
  onForm('fact', async data => {
    await request(route('facts'), 'PUT', data);
    status('GM fact recorded.');
  });
  $('look').addEventListener('click', () => look().catch(report));
  $('origin-accept').addEventListener('click', async () => {
    if (!state.origin) return;
    const campaign = state.campaign;
    $('origin-accept').disabled = true;
    try {
      const accepted = await request(route('origin/' + state.origin.revision + '/accept'), 'PUT');
      if (campaign !== state.campaign) return;
      renderOrigin(accepted, false);
      await look();
      status('Your private introduction begins.');
    } catch (error) {
      report(error);
    } finally {
      $('origin-accept').disabled = false;
    }
  });
  $('campaign').addEventListener('change', event => changeCampaign(event.target.value).catch(report));

  async function start() {
    await request('/uncharted/status');
    const { admin, campaigns } = await request('/campaigns');
    state.admin = admin;
    $('campaign').replaceChildren(...campaigns.map(campaign => {
      const option = label('option', campaign.name);
      option.value = campaign.id;
      return option;
    }));
    $('expedition').hidden = false;
    const selected = new URLSearchParams(window.location.search).get('campaign');
    if (campaigns.some(campaign => campaign.id === selected)) $('campaign').value = selected;
    if (campaigns.length === 0) status('Ask the GM to enrol you in a campaign.');
    await changeCampaign($('campaign').value);
  }

  void start().catch(report);
})();
