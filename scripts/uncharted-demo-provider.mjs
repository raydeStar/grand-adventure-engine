import { createServer } from 'node:http';

// Keep the original harbor fixture deterministic across browsers and dashboard restarts.
const harborClaims = [
  ['The Last Intermission tests its rehearsal lamps with a paper thunder crank.', 'fact', 'The Last Intermission', 'rehearsal tool', 'a paper thunder crank'],
  ['Pump Gallery is a location.', 'entity', 'Pump Gallery', 'type', 'location'],
  ['The alias of Pump Gallery is Lantern Landing.', 'alias', 'Pump Gallery', 'alias', 'Lantern Landing'],
  ['Keeper Sedge is an NPC.', 'entity', 'Keeper Sedge', 'type', 'npc'],
  ['Keeper Sedge is at Pump Gallery.', 'relationship', 'Keeper Sedge', 'at', 'Pump Gallery'],
  ['Bronze Valve is an object.', 'entity', 'Bronze Valve', 'type', 'object'],
  ['Bronze Valve is at Pump Gallery.', 'relationship', 'Bronze Valve', 'at', 'Pump Gallery'],
  ['The sound of Pump Gallery is a slow bell.', 'fact', 'Pump Gallery', 'sound', 'a slow bell'],
  ['The rule of Pump Gallery is speak softly after the bell.', 'constraint', 'Pump Gallery', 'rule', 'speak softly after the bell']
].map(([quote, kind, subject, predicate, value]) => ({ quote, kind, subject, predicate, value, inference: false }));

// A local test stand-in for the model transport. It has no connection to the database.
const responses = {
  extract: ({ source }) => ({
    entries: source.includes('The rule of the Department is doors require local permission.')
      ? [{ kind: 'constraint', subject: 'the Department', predicate: 'rule', value: 'doors require local permission',
        quote: 'The rule of the Department is doors require local permission.', inference: false }]
      : harborClaims.filter(claim => source.includes(claim.quote))
  }),
  library_extract: ({ source }) => ({ entries: harborClaims.filter(claim => source.includes(claim.quote)) }),
  generate: ({ npcs, objects, details }) => ({
    npc: npcs[0].id, object: objects[0].id, detail: details[0].id, atmosphere: 'quiet'
  }),
  announcer: () => ({office:'Night Custodian', prop:'Ceremonial Toast', delivery:'matinee',
    proposedTitle:'Matinee Barometer',proposedAside:'The weather bows before the audience can object.'}),
  npc_detail: ({details}) => ({detail:details[0]?.id || '',delivery:'plain'}),
  origin: ({ mode, variation, campaign }) => campaign === 'The Last Intermission' ? ({
    name:'Beryl Rill', background:'A weather understudy looking for a union card.', startingPlace:'Weather Booth ' + variation.slice(0,6),
    circumstances:'A paper thunder crank sticks on the second beat.', hook:'Activate the paper thunder crank or go expedition trail.',
    possessions:['Torch'],proficiencies:['persuasion'],entities:[
      {kind:'feature',name:'Paper Thunder Crank',description:'A wheel reels in the rain.'},
      {kind:'npc',name:'Dewey Lint',description:'A dresser in a patched raincoat.'}]
  }) : ({
    name: mode === 'high-chaos' ? 'Voucher Quill' : 'Bett Invoice',
    background: 'You used to bind the annual lift audit. The audit now wants a transfer.',
    startingPlace: 'Audit Desk ' + variation.slice(0, 6),
    circumstances: 'You wake beside a requisition slip that has started snoring.',
    hook: 'The expedition trail leads to the department.',
    possessions: [],
    proficiencies: [],
    entities: [{ kind: 'npc', name: 'Temporary Stamp', description: 'Even their hat has an expiration date.' }]
  }),
  explore: ({ action, target, knownResidents, encounterFocus, roomLead }, schema) => {
    if (action === 'observe')
      return { outcome: 'observed', name: '', description: roomLead?.context ?? 'The expedition entrance is quiet.',
        access: 'open', existingPlaceId: '', entities: [], ...(roomLead && { leadEntityId: roomLead.entityId }) };
    if (target === 'ledger store')
      return { outcome: 'location', name: 'Ledger Store', description: 'Old dispatch packets are wedged beneath a shelf.',
        access: 'open', existingPlaceId: '', entities: [] };
    if (action === 'search' && schema.properties.clue)
      return { outcome: 'encounter', name: '', description: 'You find the folded dispatch docket beneath the shelf.',
        access: 'open', existingPlaceId: '', entities: [{ kind: 'object', name: 'Folded Dispatch Docket', description: 'Two punched marks show through the fold.' }],
        clue: { artifact: 'Folded Dispatch Docket', residentId: knownResidents[0].id,
          interpretation: 'Those two marks redirected the late delivery to the old kitchen hoist.' } };
    if (action === 'search')
      return { outcome: 'encounter', name: '', description: 'You find a vent regulator under the tea trolley.',
        access: 'open', existingPlaceId: '', entities: [{ kind: 'feature', name: 'Airflow Lever', description: 'A brass control.' }] };
    const room = {
      outcome: 'location', name: 'Bureau of Unauthorized Air', access: 'control', existingPlaceId: '',
      description: 'A tea trolley waits on the wrong side of the air ducts. It is accruing interest.',
      entities: [{ kind: 'creature', name: 'Unfiled Complaint', description: 'An accordion of overdue paperwork.' },
        { kind: 'feature', name: 'Airflow Lever', description: 'The brass handle smells of office tea.' }]
    };
    if (encounterFocus?.preferResolution) {
      room.access = 'open';
      room.entities = room.entities.filter(entity => entity.kind === encounterFocus.entityKind);
    } else if (process.env.FirstContact__Uncharted__RoomLeads?.toLowerCase() === 'true' && encounterFocus?.kind === 'mechanism') {
      room.entities = room.entities.filter(entity => entity.kind === 'feature');
    }
    if (schema.properties.sidePassage) room.sidePassage = {
      name: 'Air Intake Crawlway', gatekeeper: 'Airflow Lever', destination: 'Air Intake Landing',
      description: 'A clean current of air crosses a maintenance landing beneath the intake.'
    };
    if (schema.properties.sidePassage?.properties?.discovery) room.sidePassage.discovery = {
      kind: 'feature', name: 'Intake Flow Meter', description: 'Two glass tubes compare the intake and exhaust currents.'
    };
    if (process.env.FirstContact__Uncharted__ClueFollowUps?.toLowerCase() === 'true')
      room.entities.push({ kind: 'npc', name: 'Clerk Merrow', description: 'Merrow remembers the codes used by the dispatch desk.' });
    return room;
  }
};

createServer(async (request, response) => {
  if (request.method !== 'POST' || request.url !== '/v1/chat/completions') {
    response.writeHead(404).end();
    return;
  }
  try {
    const chunks = [];
    let bytes = 0;
    for await (const chunk of request) {
      bytes += chunk.length;
      if (bytes > 100_000) throw new Error('Oversized fixture request.');
      chunks.push(chunk);
    }
    const completion = JSON.parse(Buffer.concat(chunks).toString());
    const operation = completion.response_format?.json_schema?.name;
    const handled = Object.hasOwn(responses, operation) && responses[operation];
    if (!handled) throw new Error('Unexpected fixture operation.');
    const data = handled(JSON.parse(completion.messages.at(-1).content), completion.response_format.json_schema.schema);
    response.writeHead(200, { 'content-type': 'application/json' }).end(JSON.stringify({
      choices: [{ message: { content: JSON.stringify(data) } }]
    }));
  } catch {
    response.writeHead(400).end();
  }
}).listen(Number(process.argv[2]), '127.0.0.1');
