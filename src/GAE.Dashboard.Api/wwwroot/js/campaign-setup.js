// Shares the archive's authenticated transport and keeps all eight setup steps on the GM page.
class CampaignSetup {
  constructor(request, status, newId) {
    this.request = request;
    this.status = status;
    this.newId = newId;
    this.fields = ['milestones', 'pools', 'interests', 'patrons', 'phases', 'safePlaces'];
    this.toggles = {achievements:'Achievements', lootBoxes:'Loot boxes', audience:'Audience', sponsors:'Sponsors',
      broadcasts:'Public broadcasts', progression:'Phases and checkpoints', aiFlavor:'AI-written award and prize flavor'};
    const form = id => document.getElementById(id);
    this.form = form('setup-systems');
    for (const [key,caption] of Object.entries(this.toggles)) {
      const label = document.createElement('label');
      const input = document.createElement('input');
      input.type = 'checkbox'; input.name = key;
      label.append(input, ' ' + caption);
      form('setup-toggles').append(label);
    }
    const submit = (id, fn) => form(id).addEventListener('submit', event => {
      event.preventDefault();
      const button = event.submitter;
      if (button) button.disabled = true;
      fn.call(this, event.currentTarget).catch(error => status(error.message, true))
        .finally(() => { if (button) button.disabled = false; });
    });
    submit('setup-rules', async function(f) {
      await this.request(this.path + 'ruleset/' + encodeURIComponent(f.elements.world.value),'PUT');
      await this.select(this.id, true); status('Starting rules pinned.');
    });
    submit('setup-voice', async function(f) {
      await this.request(this.path + 'personality','PUT',Object.fromEntries(new FormData(f)));
      status('Scene personality saved.');
    });
    submit('setup-systems', async function(f) {
      const policy = JSON.parse(form('setup-policy').value);
      const settings = Object.fromEntries(this.fields.map(key => [key,policy[key]]));
      for (const key of Object.keys(this.toggles)) settings[key] = f.elements[key].checked;
      for (const key of ['playProfile','announcer','announcerVoice','advertisement']) settings[key] = f.elements[key].value;
      for (const key of ['rewardBudget','summaryEvery']) settings[key] = Number(f.elements[key].value);
      const id = this.id;
      await this.request(this.path + 'systems/setup','PUT',{revision:this.revision,systems:settings});
      if (id === this.id) await this.select(id,true);
      status('Campaign systems saved.');
    });
    submit('setup-clock', async function(f) {
      const id = this.id;
      const args = {revision:this.revision, action:f.elements.action.value, ticks:Number(f.elements.ticks.value)};
      const signature = JSON.stringify([id,args]);
      if (signature !== this.lastDecision?.signature) this.lastDecision = {signature,id:newId()};
      await this.request(this.path + 'systems/progression','POST',{...args,id:this.lastDecision.id});
      this.lastDecision = null;
      if (id === this.id) await this.select(id,true);
      status('The GM decision was recorded.');
    });
    form('setup-refresh').addEventListener('click', () => this.select(this.id,true).catch(e => status(e.message,true)));
    form('setup-refresh-editions').addEventListener('click', () => this.loadEditions().catch(e => status(e.message,true)));
    form('setup-example').addEventListener('click', async () => {
      try {
        const response = await fetch('campaigns/last-intermission.json',{cache:'no-store'});
        if (!response.ok) throw new Error('The example could not be loaded.');
        this.fill(await response.json()); status('Example loaded. Review it and save to apply it.');
      } catch (e) { status(e.message,true); }
    });
    form('setup-rules').elements.world.addEventListener('change', () => this.renderAllowance());
  }

  renderAllowance() {
    const selected = document.querySelector('#setup-rules select').value;
    const choice = this.rules.choices.find(x => x.worldId === selected);
    document.getElementById('setup-allowances').textContent = choice ? choice.startingGold + ' starting gold · ' +
      [...new Set(choice.startingItems)].join(', ') + (this.rules.locked ? ' · Locked after character creation.' : '') : '';
  }

  async loadEditions() {
    const path = this.path;
    const drafts = await this.request(path + 'systems/editions');
    if (path !== this.path) return;
    const panel = document.getElementById('setup-editions');
    panel.replaceChildren();
    if (!drafts.length) panel.textContent = 'No wording awaits review.';
    for (const draft of drafts) {
      const card = document.createElement('article');
      const caption = document.createElement('p');
      caption.textContent = 'Recorded event · ' + draft.caption;
      const wording = document.createElement('p');
      wording.textContent = draft.title + ' · ' + draft.description;
      card.append(caption,wording);
      for (const [caption,approve] of [['Approve wording',true],['Keep current wording',false]]) {
        const button=document.createElement('button');
        button.type='button'; button.textContent=caption;
        button.addEventListener('click', async () => {
          if (path !== this.path) return;
          try {
            await this.request(path+'systems/editions/'+draft.id+'/'+approve,'PUT');
            await this.loadEditions();
          } catch (e) { this.status(e.message,true); }
        });
        card.append(button);
      }
      panel.append(card);
    }
  }

  fill(s) {
    for (const key of Object.keys(this.toggles)) this.form.elements[key].checked = s[key];
    for (const key of ['playProfile','rewardBudget','announcer','announcerVoice','advertisement','summaryEvery'])
      this.form.elements[key].value = s[key];
    document.getElementById('setup-policy').value = JSON.stringify(Object.fromEntries(this.fields.map(key => [key,s[key]])),null,2);
  }

  async select(id, admin) {
    const generation = this.generation = (this.generation || 0) + 1;
    this.id = id;
    const ui = name => document.getElementById(name);
    ui('show-setup').hidden = true;
    ui('setup-editions').replaceChildren();
    if (!id || !admin) return;
    const path = this.path = '/' + encodeURIComponent(id) + '/uncharted/';
    let saved;
    try { saved = await this.request(path + 'systems/setup'); }
    catch (error) { if (error.status === 404) return; throw error; }
    const [rules,voice,progress,dossier,catalog] = await Promise.all(['ruleset','personality','systems/progression','gm/dossier','systems/catalog']
      .map(part => this.request(path + part)));
    if (generation !== this.generation) return;
    this.revision = saved.revision;
    this.fill(saved.systems);
    this.rules = rules;
    const worlds = ui('setup-rules').elements.world;
    worlds.replaceChildren(...rules.choices.map(choice => new Option(choice.name,choice.worldId)));
    worlds.value = rules.worldId;
    worlds.disabled = ui('setup-rules').querySelector('button').disabled = rules.locked;
    this.renderAllowance();
    ui('setup-voice-fields').replaceChildren(...Object.entries(voice).map(([key,value]) => {
      const label = document.createElement('label');
      const input = document.createElement('textarea');
      input.name = key; input.value = value; input.maxLength = 360; input.required = true;
      label.append(key[0].toUpperCase() + key.slice(1),input);
      return label;
    }));
    ui('setup-catalog').textContent = 'Catalog · ' + catalog.map(t => t.name + ' (' + t.id + ')').join(', ');
    ui('setup-progress').textContent = progress ? [progress.phase, 'tick ' + progress.tick + ' / ' + progress.deadline,
      progress.gathered + ' checked in / ' + progress.requiredPlayers + ' required',progress.paused ? 'Paused' : 'Playing'].join(' · ') :
      'Enable progression and configure phases to start the in-world clock.';
    ui('setup-clock').querySelector('button').disabled = !progress;
    ui('setup-places').textContent = 'Shared checkpoint IDs · ' +
      [...new Set(['expedition-region', ...dossier.sharedLocations.map(p => p.id)])].join(', ');
    ui('setup-dossier').href = 'uncharted.html?' + new URLSearchParams({campaign:id}) + '#dossier';
    ui('show-setup').hidden = false;
  }
}
