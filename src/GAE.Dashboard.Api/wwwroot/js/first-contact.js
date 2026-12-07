(() => {
  'use strict';

  const $ = id => document.getElementById(id);
  const pageSize = 50;
  const emptySearch = () => ({ query: '', source: '', mode: 'lexical', skip: 0 });
  const state = {
    campaign: '', admin: false, library: false, location: null, sources: [],
    search: emptySearch(), searchRequest: 0, campaignView: 0, npcRequest: 0, jobs: [], jobsRequest: 0, jobsTimer: null
  };
  const path = value => encodeURIComponent(value);
  const current = suffix => '/' + path(state.campaign) + suffix;
  const setup = new CampaignSetup(request, status, newActionId);

  async function request(route, method = 'GET', body) {
    const headers = { 'X-GAE-Request': 'first-contact' };
    const multipart = body instanceof FormData;
    if (body !== undefined && !multipart) headers['Content-Type'] = 'application/json';
    const response = await fetch('/api/first-contact' + route, {
      method, headers, body: multipart ? body : JSON.stringify(body)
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
        const form = new FormData(event.currentTarget);
        await run(Object.fromEntries(form), form);
      } catch (error) {
        report(error);
      } finally {
        if (button) button.disabled = false;
      }
    });
  }

  // Keep the source quote and its location visible alongside the approved interpretation.
  function renderCitation(citation) {
    const locator = citation.locator ?? {};
    const reference = [
      citation.sourceId, 'revision ' + citation.revision,
      locator.page ? 'page ' + locator.page : '', locator.chapter,
      locator.section && locator.section !== locator.chapter ? locator.section : '',
      'offset ' + citation.offset + ' (length ' + citation.length + ')'
    ].filter(Boolean).join(' · ');
    const evidence = document.createElement('details');
    evidence.append(element('summary', reference), element('blockquote', citation.quote));
    if (locator.archiveEntry) evidence.append(element('small', 'EPUB entry ' + locator.archiveEntry));
    if (locator.url) {
      try {
        const url = new URL(locator.url);
        if (url.protocol === 'https:' && !url.username && !url.password) {
          const link = element('a', 'Open cited page');
          link.href = url.href;
          link.referrerPolicy = 'no-referrer';
          evidence.append(link);
        }
      } catch {
        evidence.append(element('small', locator.url));
      }
    }
    evidence.append(element('small', 'Extracted text SHA-256 ' + citation.hash));
    if (citation.originalHash) evidence.append(element('small', 'Original SHA-256 ' + citation.originalHash));
    return evidence;
  }

  // Build inline forms with accessible labels. All imported strings are rendered as text.
  function field(form, label, name, type, value, options = {}) {
    const wrapper = element('label', label);
    const input = Object.assign(document.createElement('input'), { name, type, value }, options);
    wrapper.append(input);
    form.append(wrapper);
    return input;
  }

  // Save an editor form against the campaign that rendered it, then refresh that view.
  function saveEditor(form, save) {
    const view = state.campaignView;
    form.addEventListener('submit', async event => {
      event.preventDefault();
      if (state.campaignView !== view) return;
      const button = event.submitter;
      if (button) button.disabled = true;
      try {
        await save(Object.fromEntries(new FormData(form)), view);
      } catch (error) {
        if (state.campaignView === view) report(error);
      } finally {
        if (button) button.disabled = false;
      }
    });
  }

  // Review one claim without altering its source text or automatically activating imported rules.
  function claimEditor(entry) {
    const panel = document.createElement('details');
    panel.append(element('summary', 'Review claim'));
    const form = document.createElement('form');
    form.className = 'library-editor';
    const label = element('label', 'Decision');
    const decision = document.createElement('select');
    decision.name = 'decision';
    for (const [value, text] of [['pending', 'Pending'], ['approved', 'Approve'], ['rejected', 'Reject'], ['corrected', 'Correct']]) {
      decision.append(new Option(text, value, false, value === entry.decision));
    }
    label.append(decision);
    form.append(label);
    const corrected = field(form, 'Corrected value', 'value', 'text', entry.value, { maxLength: 180 });
    field(form, 'Review note (GM only)', 'note', 'text', entry.reviewNote ?? '', { maxLength: 400 });
    form.append(element('button', 'Save claim'));
    panel.append(form);
    function updateCorrection() {
      const correcting = decision.value === 'corrected';
      corrected.parentElement.hidden = !correcting;
      corrected.disabled = !correcting;
      corrected.required = correcting;
    }
    decision.addEventListener('change', updateCorrection);
    updateCorrection();
    saveEditor(form, async (data, view) => {
      await request(current('/library/claims/' + path(entry.id)), 'PUT', data);
      if (state.campaignView !== view) return;
      await loadEntries();
      if (state.campaignView === view) status('Claim review saved.');
    });
    return panel;
  }

  function renderEntries(id, entries, allowReview = false) {
    const editorialSources = new Set(state.sources.filter(source => source.perClaim).map(source => source.sourceId));
    $(id).replaceChildren(...entries.map(entry => {
      const li = element('li', [entry.subject, entry.predicate, entry.value].join(' · '));
      const editable = allowReview && editorialSources.has(entry.citation.sourceId);
      const basis = entry.origin === 'gm' ? 'GM decision' : entry.inference ? 'Inference' : 'Source evidence';
      const review = editable ? entry.decision : entry.published ? 'reviewed' : 'draft';
      const kind = entry.kind === 'rule' ? 'candidate rule' : entry.kind;
      li.append(element('small', [kind, basis, review, entry.visibility, entry.contradiction ? 'Contradiction' : '']
        .filter(Boolean).join(' · ')), renderCitation(entry.citation));
      if (editable) {
        if (entry.proposedValue != null && entry.proposedValue !== entry.value) {
          li.append(element('small', 'Extracted value: ' + entry.proposedValue));
        }
        li.append(claimEditor(entry));
      }
      return li;
    }));
  }

  async function loadEntries(search = state.search) {
    state.search = search;
    const view = ++state.searchRequest;
    const params = new URLSearchParams(state.library ? search : { query: search.query });
    const route = state.library ? '/library/claims' : '/encyclopedia';
    const entries = await request(current(route + '?' + params));
    if (view !== state.searchRequest) return;
    renderEntries('entries', entries, state.admin && state.library);
    $('no-entries').hidden = entries.length > 0;
    $('entry-pages').hidden = !state.library || (!search.skip && entries.length < pageSize);
    $('previous-entries').disabled = !search.skip;
    $('next-entries').disabled = entries.length < pageSize || search.skip >= 100000;
    $('entry-range').textContent = entries.length ? (search.skip + 1) + '–' + (search.skip + entries.length) : 'No more entries';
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

  // Setting canon and candidate rules have independent editorial priorities.
  function sourceAuthority(source) {
    const panel = document.createElement('details');
    panel.append(element('summary', 'Authority and release'));
    const form = document.createElement('form');
    form.className = 'library-editor';
    const rank = { min: 0, max: 100, required: true };
    field(form, 'Setting priority', 'setting', 'number', source.authority.setting, rank);
    field(form, 'Rules priority', 'mechanics', 'number', source.authority.mechanics, rank);
    field(form, 'Release at point', 'unlockAt', 'number', source.authority.unlockAt, { ...rank, max: 100000 });
    form.append(element('button', 'Save authority'));
    panel.append(form);
    saveEditor(form, async (data, view) => {
      await request(current('/library/sources/' + path(source.sourceId) + '/authority'), 'PUT',
        { setting: Number(data.setting), mechanics: Number(data.mechanics), unlockAt: Number(data.unlockAt) });
      if (state.campaignView !== view) return;
      await Promise.all([loadSources(), loadEntries()]);
      if (state.campaignView === view) status('Source authority saved.');
    });
    return panel;
  }

  async function loadSources() {
    const view = state.campaignView;
    const sources = await request(current('/sources'));
    if (view !== state.campaignView) return;
    state.sources = sources;
    const select = $('search').elements.source;
    const selected = select.value;
    select.replaceChildren(new Option('All sources', ''), ...sources.map(source => new Option(source.sourceId, source.sourceId)));
    select.value = sources.some(source => source.sourceId === selected) ? selected : '';
    $('sources').replaceChildren(...sources.map(source => {
      const label = source.perClaim ? 'Claim review' : source.published === source.number ? 'Published' : 'Awaiting review';
      const item = element('li', [source.sourceId, 'revision ' + source.number, source.visibility, label].join(' · '));
      if (source.perClaim && state.library) {
        const claims = element('button', 'Review claims');
        claims.type = 'button';
        claims.addEventListener('click', async () => {
          select.value = source.sourceId;
          $('search').elements.query.value = '';
          try {
            await loadEntries({ ...emptySearch(), source: source.sourceId, mode: $('search').elements.mode.value });
            $('knowledge').scrollIntoView({ block: 'start' });
            select.focus({ preventScroll: true });
          } catch (error) { report(error); }
        });
        item.append(document.createTextNode(' '), claims);
      } else if (!source.perClaim && source.published !== source.number) {
        const publish = element('button', 'Publish reviewed revision');
        publish.addEventListener('click', async () => {
          try {
            await request(current('/sources/' + path(source.sourceId) + '/publish/' + source.number), 'PUT');
            if (view !== state.campaignView) return;
            await Promise.all([loadSources(), loadEntries()]);
            if (view === state.campaignView) status('Revision published.');
          } catch (error) { report(error); }
        });
        item.append(document.createTextNode(' '), publish);
      }
      if (state.library && source.authority) item.append(sourceAuthority(source));
      return item;
    }));
  }

  const activeJob = job => ['queued', 'reading', 'compiling'].includes(job.status);

  // Report persisted progress and use the job's durable ID for cancellation and retry.
  function renderJobs(jobs) {
    $('no-jobs').hidden = jobs.length > 0;
    $('library-jobs').replaceChildren(...jobs.map(job => {
      const item = element('li', [job.source, job.format.toUpperCase(), job.status,
        job.revision ? 'revision ' + job.revision : ''].filter(Boolean).join(' · '));
      if (job.total || activeJob(job)) {
        const progress = document.createElement('progress');
        progress.setAttribute('aria-label', 'Import progress for ' + job.source);
        if (job.total) {
          progress.max = job.total;
          progress.value = job.completed;
        }
        item.append(progress);
      }
      if (job.total) item.append(element('small', job.completed + ' of ' + job.total + ' segments · ' + job.reused + ' reused'));
      if (job.message) item.append(element('small', job.message));
      const action = activeJob(job) ? 'cancel' : ['failed', 'cancelled'].includes(job.status) ? 'retry' : '';
      if (action) {
        const button = element('button', action === 'cancel' ? 'Cancel import' : 'Retry import');
        button.type = 'button';
        button.addEventListener('click', async () => {
          const view = state.campaignView;
          button.disabled = true;
          try {
            await request(current('/library/imports/' + path(job.id) + '/' + action), 'PUT');
            if (view !== state.campaignView) return;
            await loadJobs(view);
            if (view === state.campaignView) status(action === 'cancel' ? 'Import cancelled.' : 'Import queued for retry.');
          } catch (error) {
            if (view === state.campaignView) report(error);
          } finally {
            button.disabled = false;
          }
        });
        item.append(button);
      }
      return item;
    }));
  }

  // Poll while imports are in flight and ignore stale responses after a campaign switch or another refresh.
  async function loadJobs(campaignView = state.campaignView, refresh = true) {
    clearTimeout(state.jobsTimer);
    const sequence = ++state.jobsRequest;
    try {
      const jobs = await request(current('/library/imports'));
      if (campaignView !== state.campaignView || sequence !== state.jobsRequest) return;
      const completed = jobs.some(job => job.status === 'complete'
        && !state.jobs.some(previous => previous.id === job.id && previous.status === 'complete'));
      if (JSON.stringify(state.jobs) !== JSON.stringify(jobs) || !$('library-jobs').children.length) renderJobs(jobs);
      state.jobs = jobs;
      if (refresh && completed) {
        await loadSources();
        if (campaignView === state.campaignView) await loadEntries();
      }
    } finally {
      if (campaignView === state.campaignView && sequence === state.jobsRequest && state.jobs.some(activeJob)) {
        state.jobsTimer = setTimeout(() => loadJobs(campaignView).catch(report), 1500);
      }
    }
  }

  async function loadTimeline() {
    const view = state.campaignView;
    const { point } = await request(current('/library/timeline'));
    if (view !== state.campaignView) return;
    const input = $('library-clock').elements.point;
    input.min = point;
    input.value = point;
  }

  // Display names may repeat, so grant to the ID selected from this campaign's residents.
  function showGrantRecipient() {
    const form = $('grant');
    const npc = form.elements.kind.value === 'npc';
    $('grant-player').hidden = form.elements.subject.disabled = npc;
    $('grant-npc').hidden = $('grant-npc').disabled = !npc;
    ++state.npcRequest;
    form.elements.npc.replaceChildren(new Option('Choose an NPC', ''));
  }

  async function findKnowledgeNpcs() {
    const form = $('grant');
    const requestId = ++state.npcRequest;
    form.elements.npc.replaceChildren(new Option('Finding NPCs…', ''));
    try {
      const residents = await request(current('/knowledge-npcs?query=' + path(form.elements.npcQuery.value.trim())));
      if (requestId !== state.npcRequest) return;
      const choices = residents.map(npc => new Option(
        npc.name + ' · ' + npc.place + (npc.owner ? ' · ' + npc.owner + '’s introduction' : ''), npc.id));
      form.elements.npc.replaceChildren(new Option(choices.length ? 'Choose an NPC' : 'No matching NPCs', ''), ...choices);
    } catch (error) {
      if (requestId !== state.npcRequest) return;
      form.elements.npc.replaceChildren(new Option('NPC search unavailable', ''));
      report(error);
    }
  }

  async function activateCampaign(id) {
    const view = ++state.campaignView;
    ++state.searchRequest;
    clearTimeout(state.jobsTimer);
    state.campaign = id;
    $('setup-play').href = '/?' + new URLSearchParams({campaign:id});
    setup.select(id, state.admin).catch(report);
    $('uncharted-link').href = id ? 'uncharted.html?campaign=' + path(id) : 'uncharted.html';
    state.sources = [];
    state.jobs = [];
    state.search = emptySearch();
    $('play').hidden = $('knowledge').hidden = $('manage').hidden = !id;
    renderLocation(null);
    $('search').reset();
    $('grant').reset();
    showGrantRecipient();
    $('no-entries').hidden = $('entry-pages').hidden = $('no-jobs').hidden = true;
    $('entries').replaceChildren();
    $('places').replaceChildren();
    $('sources').replaceChildren();
    $('library-jobs').replaceChildren();
    if (!id) return;
    const loads = [look().catch(error => {
      if (!state.admin || error.status !== 404) throw error;
      if (state.campaignView === view) $('play').hidden = true;
    })];
    if (state.admin) {
      loads.push((async () => {
        if (state.library) await loadJobs(view, false);
        if (state.campaignView !== view) return;
        await loadSources();
        if (state.campaignView === view) await loadEntries();
      })());
      if (state.library) loads.push(loadTimeline());
    } else {
      loads.push(loadEntries());
    }
    await Promise.all(loads);
  }

  async function loadCampaigns(selected) {
    const { admin, actor, campaigns, library = false } = await request('/campaigns');
    state.admin = admin;
    state.library = library;
    $('library').hidden = $('search-source').hidden = !(admin && library);
    $('search-mode').hidden = !library;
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
  onForm('search', data => loadEntries({ ...emptySearch(), ...data }));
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
    await loadSources();
    await loadEntries();
    status('Draft compiled. Review its encyclopedia entries before publishing.');
  });
  onForm('library-import', async (data, form) => {
    const view = state.campaignView;
    const source = data.Source.trim();
    const revision = state.sources.find(item => item.sourceId === source)?.number ?? 0;
    form.set('Id', newActionId());
    form.set('Source', source);
    form.set('ExpectedRevision', revision);
    if (data.Format !== 'wiki') form.set('PageLimit', '1');
    await request(current('/library/imports'), 'POST', form);
    if (view !== state.campaignView) return;
    $('library-import').elements.File.value = '';
    status('Import queued for ' + source + '.');
    await loadJobs(view);
  });
  onForm('library-clock', async data => {
    const view = state.campaignView;
    await request(current('/library/timeline'), 'PUT', { point: Number(data.point) });
    if (view !== state.campaignView) return;
    await Promise.all([loadTimeline(), loadEntries()]);
    if (view === state.campaignView) status('Source release point saved.');
  });
  onForm('grant', async data => {
    const view = state.campaignView;
    await request(current('/sources/' + path(data.source) + '/grant'), 'PUT',
      { kind: data.kind, subject: data.kind === 'npc' ? data.npc : data.subject, granted: data.granted === 'true' });
    if (view === state.campaignView) status('Knowledge access saved.');
  });
  $('grant').elements.kind.addEventListener('change', () => {
    showGrantRecipient();
    if ($('grant').elements.kind.value === 'npc') void findKnowledgeNpcs();
  });
  $('find-knowledge-npc').addEventListener('click', () => void findKnowledgeNpcs());
  $('look').addEventListener('click', () => look().catch(report));
  $('previous-entries').addEventListener('click', () => loadEntries({ ...state.search, skip: state.search.skip - pageSize }).catch(report));
  $('next-entries').addEventListener('click', () => loadEntries({ ...state.search, skip: state.search.skip + pageSize }).catch(report));
  // Keep irrelevant fields out of multipart requests while constraining the file chooser to the selected format.
  $('library-import').elements.Format.addEventListener('change', event => {
    const format = event.target.value;
    const wiki = format === 'wiki';
    const form = event.target.form;
    $('library-file').hidden = form.elements.File.disabled = wiki;
    $('library-url').hidden = $('library-page-limit').hidden = form.elements.Url.disabled = form.elements.PageLimit.disabled = !wiki;
    form.elements.Url.required = wiki;
    form.elements.File.required = !wiki;
    form.elements.File.value = '';
    form.elements.File.accept = {
      markdown: '.md,.markdown', text: '.txt', html: '.html,.htm', pdf: '.pdf', epub: '.epub', wiki: ''
    }[format];
  });
  $('campaign').addEventListener('change', event => activateCampaign(event.target.value).catch(report));
  void request('/uncharted/status').then(() => { $('uncharted-link').hidden = false; }).catch(() => {});
  void loadCampaigns().catch(report);
})();
