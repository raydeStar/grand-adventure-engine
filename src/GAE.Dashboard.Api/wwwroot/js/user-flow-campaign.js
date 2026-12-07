// Plays a First Contact campaign through User Flow's existing terminal controls.
class UserFlowCampaign {
  constructor(campaign) {
    this.campaign = campaign;
    this.scene = null;
    this.sheet = null;
    this.origin = null;
    this.busy = false;
    this.closed = false;
    this.refreshId = 0;
    this.pendingTurn = null;
    this.suggestion = null;
  }

  static async request(path, method = 'GET', body) {
    const response = await fetch('/api/first-contact' + path, {
      method,
      cache: 'no-store',
      headers: { 'X-GAE-Request': 'first-contact', 'Content-Type': 'application/json' },
      body: body === undefined ? undefined : JSON.stringify(body)
    });
    if (!response.ok) throw API.createHttpError(response, await API.readError(response));
    return response.status === 204 ? null : response.json();
  }

  static async available() {
    try {
      const archive = await this.request('/campaigns');
      if (!archive.campaigns.length) return { archive: true, campaigns: [] };
      const enabled = await fetch('/api/first-contact/uncharted/status', { cache: 'no-store' });
      return { archive: true, campaigns: enabled.ok ? archive.campaigns : [] };
    } catch (error) {
      if (error.status === 404) return { archive: false, campaigns: [] };
      throw error;
    }
  }

  static url(id) {
    return '/?' + new URLSearchParams({ campaign: id });
  }

  static actionId() {
    if (crypto.randomUUID) return crypto.randomUUID();
    const bytes = crypto.getRandomValues(new Uint8Array(16));
    bytes[6] = (bytes[6] & 15) | 64;
    bytes[8] = (bytes[8] & 63) | 128;
    const hex = Array.from(bytes, byte => byte.toString(16).padStart(2, '0')).join('');
    return hex.replace(/^(.{8})(.{4})(.{4})(.{4})(.{12})$/, '$1-$2-$3-$4-$5');
  }

  request(path, method, body) {
    return UserFlowCampaign.request('/' + encodeURIComponent(this.campaign.id) + '/uncharted/' + path, method, body);
  }

  get canAct() {
    return !this.closed && !this.busy && !!this.scene && this.origin?.canPreview === false;
  }

  get canChooseOrigin() {
    return this.origin?.canPreview === true;
  }

  setOriginMode() {
    const described = UI.$('campaign-origin-mode').value === 'described';
    UI.$('campaign-origin-description').classList.toggle('hidden', !described);
    UI.$('campaign-origin-text').required = described;
  }

  syncControls() {
    const disabled = this.busy || !this.canChooseOrigin;
    UI.$('campaign-origin-preview').disabled = disabled;
    UI.$('campaign-origin-accept').disabled = disabled;
    UI.setUserCommandState(this.canAct);
    if (this.canChooseOrigin) UI.$('command-input').placeholder = 'Choose an origin to start playing';
  }

  // Rehydrate from the campaign APIs so an existing expedition resumes in the same scene.
  async refresh(includeHistory = false) {
    const refreshId = ++this.refreshId;
    const [scene, sheet, origin, history] = await Promise.all([
      this.request('scene'), this.request('sheet'), this.request('origin'),
      includeHistory ? this.request('journal') : Promise.resolve(null)
    ]);
    if (this.closed || refreshId !== this.refreshId) return;
    this.scene = scene;
    this.sheet = sheet;
    this.origin = origin;
    this.render();
    if (history) {
      const entries = history.map(entry => entry.turn
        ? this.storyTurn(entry.command, entry.actionId, entry.turn)
        : { narration: entry.event, timestamp: entry.at });
      const accepted = origin.origin;
      if (accepted?.accepted && history.length < 40) {
        entries.push({ id: 'origin-' + accepted.revision, sceneNarration: true,
          narration: accepted.draft.circumstances + '\n' + accepted.draft.hook });
      }
      this.suggestion = history.find(entry => entry.turn)?.turn?.roomAction || null;
      this.renderChips();
      UI.renderStoryLog(entries);
    }
  }

  render() {
    const { place, entities, nearbyPlayers } = this.scene;
    UI.showPlayerSelect(false);
    UI.$('campaign-exit').classList.remove('hidden');
    UI.$('btn-adventure-spark').classList.add('hidden');
    UI.$('header-player').textContent = this.sheet ? this.sheet.name + ' | Lv.' + this.sheet.level : this.campaign.name;
    UI.renderStatBar(this.sheet);
    UI.$('stat-bar').classList.toggle('hidden', !this.sheet);
    UI.updateInteractionMode('explore');
    UI.renderRoom({
      ...place,
      npcs: [...entities.filter(item => ['npc', 'creature'].includes(item.kind)), ...(nearbyPlayers || [])],
      items: entities.filter(item => !['npc', 'creature'].includes(item.kind))
    });
    this.renderChips();
    this.renderOrigin();
    this.syncControls();
  }

  renderOrigin() {
    const needsOrigin = this.canChooseOrigin;
    UI.$('campaign-origin').classList.toggle('hidden', !needsOrigin);
    UI.$('workspace-user').classList.toggle('choosing-campaign-origin', needsOrigin);
    if (!needsOrigin) return;
    this.setOriginMode();
    const origin = this.origin.origin;
    UI.$('campaign-origin-preview').textContent = origin ? 'Revise or reroll' : 'Preview origin';
    UI.$('campaign-origin-accept').classList.toggle('hidden', !origin);
    const panel = UI.$('campaign-origin-draft');
    panel.replaceChildren();
    if (!origin) return;
    const draft = origin.draft;
    const node = (tag, text) => Object.assign(document.createElement(tag), { textContent: text });
    panel.append(node('h4', draft.name), node('p', draft.background),
      node('p', draft.startingPlace + ' · ' + draft.circumstances), node('p', draft.hook));
    if (draft.possessions.length) panel.append(node('p', 'Possessions · ' + draft.possessions.join(', ')));
    if (draft.proficiencies.length) panel.append(node('p', 'Proficiencies · ' + draft.proficiencies.join(', ')));
    if (origin.declinedBenefits.length)
      panel.append(node('p', 'Outside the starting allowances · ' + origin.declinedBenefits.join(', ')));
  }

  renderChips() {
    const chips = UI.$('exit-chips');
    chips.replaceChildren();
    if (this.canChooseOrigin) return;
    const actions = new Map();
    const add = (text, command = text) => actions.set(command, text);
    for (const passage of this.scene.passages) {
      add('go ' + passage.name + (passage.blocked ? ' (shut)' : ''), 'go ' + passage.name);
      if (passage.blocked && passage.gateKind === 'npc')
        add('Ask ' + passage.gatekeeper + ' to open ' + passage.name,
          'negotiate with ' + passage.gatekeeper + ' about opening ' + passage.name);
    }
    for (const entity of this.scene.entities) {
      if (entity.kind === 'feature') add((entity.active ? 'deactivate ' : 'activate ') + entity.name);
      else if (entity.kind === 'npc') add('talk to ' + entity.name);
      else if (entity.kind === 'creature' && entity.hp !== 0) add('attack ' + entity.name);
      else add('inspect ' + entity.name);
    }
    if (this.suggestion) add(this.suggestion);
    for (const clue of this.scene.followUps ?? []) {
      if (clue.confirmed) continue;
      if (clue.here) add('Show ' + clue.artifact + ' to ' + clue.resident, clue.command);
      else if (clue.nextPassage) add('Toward ' + clue.place, 'go ' + clue.nextPassage);
    }
    for (const [command, text] of actions) {
      const button = document.createElement('button');
      button.type = 'button';
      button.className = 'btn btn-secondary btn-sm exit-chip interaction-chip';
      button.dataset.interactionCmd = command;
      button.textContent = text;
      chips.append(button);
    }
  }

  async chooseOrigin(accept) {
    if (this.busy || !this.canChooseOrigin) return;
    const revision = this.origin.origin?.revision ?? 0;
    if (accept && !revision) return;
    const message = UI.$('campaign-origin-status');
    this.busy = true;
    this.syncControls();
    message.dataset.error = 'false';
    message.textContent = accept ? 'Beginning your expedition…' : 'Preparing your private origin…';
    try {
      if (accept) {
        await this.request('origin/' + revision + '/accept', 'PUT');
        await this.refresh(true);
      } else {
        const mode = UI.$('campaign-origin-mode').value;
        const description = mode === 'described' ? UI.$('campaign-origin-text').value.trim() : '';
        const origin = await this.request('origin/preview', 'POST', {
          mode, description, expectedRevision: revision, requestId: UserFlowCampaign.actionId()
        });
        if (this.closed) return;
        this.refreshId++;
        this.origin = { origin, canPreview: true };
        this.renderOrigin();
        message.textContent = 'Review your origin before beginning.';
      }
    } catch (error) {
      if (error.status === 401) throw error;
      if (error.status === 409) await this.refresh().catch(() => {});
      if (!this.closed) {
        message.dataset.error = 'true';
        message.textContent = error.message;
      }
    } finally {
      this.busy = false;
      if (!this.closed) this.syncControls();
    }
  }

  async play(command) {
    const simple = command.toLowerCase();
    const reply = narration => ({ rawInput: command, narration, success: true });
    if (simple === 'stats') {
      if (!this.sheet) return reply('Your character sheet is unavailable.');
      const { attributes, hp, maxHp, mp, maxMp } = this.sheet;
      return reply(['Health ' + hp + '/' + maxHp, 'Magic ' + mp + '/' + maxMp,
        ...Object.entries(attributes).map(([name, value]) => name.toUpperCase() + ' ' + value)].join(' · '));
    }
    if (simple === 'inventory') {
      if (!this.sheet) return reply('Your character sheet is unavailable.');
      const { inventory, equipped } = this.sheet;
      return reply('Carried: ' + (UI._summarizeCounts(inventory, false) || 'empty')
        + '. Equipped: ' + (UI._summarizeCounts(equipped, false) || 'empty') + '.');
    }
    if (simple === 'journal') {
      const journal = await this.request('journal');
      const entries = journal.slice(0, 6).reverse().map(entry => entry.turn
        ? '> ' + entry.command + '\n' + entry.turn.message : entry.place + ' · ' + entry.event);
      return { ...reply(entries.join('\n\n') || 'Your journal is empty.'), sceneNarration: true, instant: true };
    }
    if (/^(lore|lorebook)(\s|$)/i.test(command)) {
      const query = command.replace(/^\S+\s*/, '') || this.campaign.name;
      const claims = await this.request('knowledge?' + new URLSearchParams({ query }));
      return reply(claims.slice(0, 8).map(claim => [claim.subject, claim.predicate, claim.value].join(' · ')).join('\n')
        || 'The archive returned no matching entries you can access.');
    }
    if (simple === 'help') return reply('Describe an action in your own words, or try look, inspect, talk to, go, back, inventory, or lore followed by a topic.');
    if (simple === 'hint') return reply(this.suggestion ? 'Try ' + this.suggestion + '.'
      : 'Try a visible action or describe a nearby passage you want to investigate.');

    const turn = this.pendingTurn?.text === command ? this.pendingTurn : {
      actionId: UserFlowCampaign.actionId(), sceneId: this.scene.place.id, expectedVersion: this.scene.version, text: command
    };
    this.pendingTurn = turn;
    try {
      const result = await this.request('turns', 'POST', turn);
      this.pendingTurn = null;
      this.suggestion = result.roomAction || null;
      return this.storyTurn(command, turn.actionId, result);
    } catch (error) {
      if (error.status && error.status < 500) this.pendingTurn = null;
      if (error.status === 409) await this.refresh().catch(() => {});
      throw error;
    }
  }

  // Render a committed receipt the same way on arrival and when the player reopens their journal.
  storyTurn(rawInput, actionId, result) {
    return {
      rawInput, actionId, narration: result.message, sceneNarration: true,
      success: !['blocked', 'defeated'].includes(result.outcome),
      diceRolls: result.rolls?.map(roll => ({
        ...roll, individualRolls: roll.dice, targetNumber: roll.target, outcome: roll.success ? 'hit' : 'miss'
      }))
    };
  }

  close() {
    this.closed = true;
    UI.$('campaign-origin').classList.add('hidden');
    UI.$('campaign-exit').classList.add('hidden');
    UI.$('workspace-user').classList.remove('choosing-campaign-origin');
    UI.$('btn-adventure-spark').classList.remove('hidden');
    UI.$('stat-bar').classList.remove('hidden');
    UI.$('campaign-origin-form').reset();
    UI.$('campaign-origin-status').textContent = '';
  }
}
