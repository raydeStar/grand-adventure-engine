(() => {
  'use strict';

  const $ = id => document.getElementById(id);
  const state = { campaign: '', admin: false, scene: null, origin: null, pending: null, busy: false, ruleset: null };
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
    const company = new Map();
    for (const name of scene.nearbyPlayers ?? []) company.set(name, (company.get(name) ?? 0) + 1);
    $('company').hidden = !company.size;
    $('company').textContent = 'Fellow explorers · ' + [...company].map(([name, count]) => count === 1 ? name : `${name} ×${count}`).join(', ');
    $('checkpoint').hidden = !scene.rendezvous;
    $('checkpoint').textContent = scene.rendezvous ? 'GM rendezvous · ' + scene.rendezvous.name : '';
    $('routes').replaceChildren(...scene.passages.flatMap(passage => {
      const routeButton = button(passage.name + (passage.blocked ? ' (shut)' : ''), 'go ' + passage.name);
      if (passage.blocked && passage.gateKind === 'feature')
        return [routeButton, button(`Activate ${passage.gatekeeper}`, 'activate ' + passage.gatekeeper)];
      if (passage.blocked && passage.gateKind === 'npc')
        return [routeButton, button(`Ask ${passage.gatekeeper} to open ${passage.name}`,
          `negotiate with ${passage.gatekeeper} about opening ${passage.name}`)];
      return [routeButton];
    }));
    $('entities').replaceChildren(...scene.entities.map(entity => {
      const line = label('li', entity.name + ' — ' + entity.description);
      if (entity.kind === 'feature')
        line.append(' ', button(entity.active ? 'Deactivate' : 'Activate',
          (entity.active ? 'deactivate ' : 'activate ') + entity.name));
      if (entity.kind === 'npc' || entity.kind === 'creature')
        line.append(' ', button('Talk', 'talk to ' + entity.name));
      if (entity.kind === 'creature' && entity.hp !== 0)
        line.append(' ', button('Attack', 'attack ' + entity.name));
      if (entity.hp === 0) line.append(' (defeated)');
      return line;
    }));
    const agendas = scene.agendas ?? [];
    $('agendas').hidden = !agendas.length;
    $('agendas').replaceChildren(...agendas.map(agenda => {
      const condition = { open: 'Open', urgent: 'Urgent', resolved: 'Completed' }[agenda.stage];
      const line = label('li', agenda.stage === 'resolved'
        ? `${condition} · ${agenda.npc} requested activation of ${agenda.fixture}.`
        : `${condition} · ${agenda.npc}: ${agenda.goal}`);
      if (agenda.stage !== 'resolved')
        line.append(' ', button(`Activate ${agenda.fixture}`, 'activate ' + agenda.fixture));
      return line;
    }));
    const followUps = scene.followUps ?? [];
    $('follow-ups').hidden = !followUps.length;
    $('follow-ups').replaceChildren(...followUps.map(clue => {
      const line = label('li', `${clue.artifact} · ${clue.resident} in ${clue.place}${clue.confirmed ? ' · Confirmed' : ''}`);
      if (clue.here)
        line.append(' ', button(`Show ${clue.artifact} to ${clue.resident}`, clue.command));
      else if (clue.nextPassage)
        line.append(' ', button(`Toward ${clue.place} via ${clue.nextPassage}`, 'go ' + clue.nextPassage));
      return line;
    }));
    $('history').replaceChildren(...scene.recentEvents.map(event => label('li', event)));
  }

  async function look() {
    const campaign = state.campaign;
    const [scene, sheet] = await Promise.all([request(route('scene')), request(route('sheet'))]);
    if (campaign !== state.campaign) return;
    $('play').hidden = $('archive').hidden = false;
    render(scene);
    $('sheet').replaceChildren(...sheetNodes(sheet, true));
  }

  function sheetNodes(sheet, play) {
    if (!sheet) return [label('p', 'Accept an origin to establish your character.')];
    const group = (items, equipped) => {
      const counts = new Map();
      for (const item of items) {
        const entry = counts.get(item.name);
        counts.set(item.name, { ...item, quantity: item.quantity + (entry?.quantity ?? 0) });
      }
      const list = label('ul', '');
      for (const item of counts.values()) {
        const row = label('li', item.name + (item.quantity > 1 ? ` ×${item.quantity}` : ''));
        if (play && item.isConsumable && !equipped) row.append(' ', button('Use', 'use ' + item.name));
        if (play && item.isEquippable) row.append(' ', button(equipped ? 'Unequip' : 'Equip', (equipped ? 'unequip ' : 'equip ') + item.name));
        list.append(row);
      }
      if (!items.length) list.append(label('li', 'Empty'));
      return list;
    };
    const values = [label('p', `${sheet.name} · level ${sheet.level} · ${sheet.xp} XP · ${sheet.gold} gold`),
      label('p', `Health ${sheet.hp}/${sheet.maxHp} · Magic ${sheet.mp}/${sheet.maxMp}`),
      label('p', Object.entries(sheet.attributes).map(([stat, value]) => `${stat.toUpperCase()} ${value}`).join(' · ')),
      label('p', 'Carried'), group(sheet.inventory, false), label('p', 'Equipped'), group(sheet.equipped, true)];
    if (sheet.proficiencies.length) values.push(label('p', sheet.proficiencies.join(' · ')));
    if (sheet.achievements?.length) values.push(label('p', sheet.achievements.join(' · ')));
    return values;
  }

  function gmButton(text, action) {
    const node = label('button', text);
    node.type = 'button';
    node.addEventListener('click', async () => {
      node.disabled = true;
      try {
        await action();
        await loadDossier();
      } catch (error) {
        report(error);
      } finally {
        node.disabled = false;
      }
    });
    return node;
  }

  async function loadDossier() {
    const campaign = state.campaign;
    const dossier = await request(route('gm/dossier'));
    if (campaign !== state.campaign) return;
    const { control, players, sharedLocations, reviews, history } = dossier;
    const form = $('gm-control').elements;
    form.paused.checked = control.paused;
    form.reviewVictories.checked = control.reviewVictories;
    form.directive.value = control.directive;
    const checkpoint = label('option', 'Choose a shared location');
    checkpoint.value = '';
    $('rendezvous').replaceChildren(checkpoint, ...sharedLocations.map(place => {
      const option = label('option', place.name);
      option.value = place.id;
      return option;
    }));
    $('rendezvous').value = control.rendezvous ?? '';

    const populate = player => {
      const detail = label('details', '');
      const { scene, actor, sheet } = player;
      const stage = (kind, target = '', active = false) => request(route('gm/reviews'), 'POST',
        { id: turnId(), actor, kind, place: scene.place.id, version: scene.version, target, active });
      detail.append(label('summary', `${actor} · ${scene.place.name}${player.paused ? ' · paused' : ''}`),
        label('p', scene.place.description), ...sheetNodes(sheet, false),
        gmButton(player.paused ? 'Resume player' : 'Pause player',
          () => request(route('gm/players/' + encodeURIComponent(actor) + '/' + !player.paused), 'PUT')));
      if (player.origin) detail.append(label('p', player.origin.draft.hook));
      if (sheet) detail.append(gmButton('Stage health recovery', () => stage('restore')));
      for (const agenda of scene.agendas ?? [])
        detail.append(label('p', agenda.stage === 'resolved'
          ? `${agenda.npc} · completed request to activate ${agenda.fixture}`
          : `${agenda.npc} · ${agenda.stage} · ${agenda.goal}`));
      for (const entity of scene.entities) {
        detail.append(label('p', entity.name + ' · ' + entity.description));
        if (entity.kind === 'feature') detail.append(gmButton(`Stage ${entity.active ? 'deactivation' : 'activation'} of ${entity.name}`,
          () => stage('feature', entity.id, !entity.active)));
      }
      return detail;
    };
    const decisions = reviews.map(review => {
      const { id, kind, actor } = review.intervention;
      const row = label('li', `${kind} · ${actor} · ${review.status}`);
      if (review.status === 'pending') {
        const decide = approve => request(route('gm/reviews/' + id + '/' + approve), 'PUT');
        row.append(' ', gmButton('Approve', () => decide(true)), ' ', gmButton('Decline', () => decide(false)));
      }
      return row;
    });
    const reviewList = label('ul', '');
    reviewList.append(...decisions);
    const log = label('ol', '');
    log.append(...history.map(entry => label('li', `${entry.place} · ${entry.event}`)));
    $('dossier').replaceChildren(label('h3', 'Players'), ...players.map(populate), label('h3', 'Interventions'), reviewList,
      label('h3', 'Campaign history'), log);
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

  function previewRuleset() {
    const current = state.ruleset;
    const choice = current?.choices.find(option => option.worldId === $('ruleset').elements.world.value);
    const pin = current?.revision ? `Pinned revision ${current.revision.slice(0, 12)}${current.locked ? ' · Characters started' : ''}` : 'Awaiting GM approval';
    const summary = choice ? `Starting gold ${choice.startingGold}. Starting items ${[...new Set(choice.startingItems)].join(', ') || 'none'}.` : '';
    $('ruleset-preview').textContent = current ? [summary, pin].filter(Boolean).join(' ') : '';
  }

  async function loadRuleset() {
    const campaign = state.campaign;
    const current = await request(route('ruleset'));
    if (campaign !== state.campaign) return;
    state.ruleset = current;
    const select = $('ruleset').elements.world;
    select.replaceChildren(...current.choices.map(choice => new Option(choice.name, choice.worldId)));
    if (!current.choices.some(choice => choice.worldId === current.worldId))
      select.add(new Option(current.worldId, current.worldId));
    select.value = current.worldId;
    select.disabled = current.locked || !current.choices.length;
    $('ruleset').querySelector('button').disabled = select.disabled;
    previewRuleset();
  }

  async function changeCampaign(campaign) {
    state.campaign = campaign;
    state.scene = state.pending = null;
    state.ruleset = null;
    renderOrigin(null, false);
    $('log').replaceChildren();
    $('knowledge').replaceChildren();
    $('play').hidden = $('archive').hidden = true;
    $('gm').hidden = !state.admin || !campaign;
    if (!campaign) return;
    if (state.admin) {
      $('ruleset').elements.world.disabled = $('ruleset').querySelector('button').disabled = true;
      previewRuleset();
      const [profile] = await Promise.all([request(route('personality')), loadDossier(), loadRuleset()]);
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
      for (const roll of result.rolls ?? [])
        line.append(label('small', `${roll.purpose} · ${roll.dice.join(', ')} · total ${roll.total}${roll.target == null ? '' : ` vs ${roll.target}`}`));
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
  $('ruleset').elements.world.addEventListener('change', previewRuleset);
  onForm('ruleset', async data => {
    const campaign = state.campaign;
    const submit = $('ruleset').querySelector('button');
    submit.disabled = true;
    try {
      await request(route('ruleset/' + encodeURIComponent(data.world)), 'PUT');
      if (campaign !== state.campaign) return;
      await loadRuleset();
      status('Starting rules pinned.');
    } catch (error) {
      if (campaign === state.campaign) await loadRuleset();
      throw error;
    }
  });
  onForm('fact', async data => {
    await request(route('facts'), 'PUT', data);
    status('GM fact recorded.');
  });
  onForm('gm-control', async data => {
    await request(route('gm/control'), 'PUT', { paused: !!data.paused, reviewVictories: !!data.reviewVictories,
      directive: data.directive, rendezvous: data.rendezvous || null });
    status('GM handoff saved.');
  });
  onForm('discord-link', async data => {
    await request(route('discord/members/' + encodeURIComponent(data.actor.trim()) + '/' + data.id), 'PUT');
    status('Discord membership linked.');
  });
  onForm('discord-channel', async data => {
    await request(route('discord/channel/' + data.id), 'PUT');
    status('Discord announcement channel saved.');
  });
  $('refresh-dossier').addEventListener('click', () => loadDossier().catch(report));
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
