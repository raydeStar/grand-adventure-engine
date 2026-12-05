import { createServer } from 'node:http';

// A local test stand-in for the model transport. It has no connection to the database.
const responses = {
  extract: ({ source }) => ({
    entries: source.includes('The rule of the Department is doors require local permission.')
      ? [{ kind: 'constraint', subject: 'the Department', predicate: 'rule', value: 'doors require local permission',
        quote: 'The rule of the Department is doors require local permission.', inference: false }]
      : []
  }),
  origin: ({ mode, variation }) => ({
    name: mode === 'high-chaos' ? 'Voucher Quill' : 'Bett Invoice',
    background: 'You used to bind the annual lift audit. The audit now wants a transfer.',
    startingPlace: 'Audit Desk ' + variation.slice(0, 6),
    circumstances: 'You wake beside a requisition slip that has started snoring.',
    hook: 'The expedition trail leads to the department.',
    possessions: [],
    proficiencies: [],
    entities: [{ kind: 'npc', name: 'Temporary Stamp', description: 'Even their hat has an expiration date.' }]
  }),
  explore: ({ action, target }) => {
    if (action === 'search')
      return { outcome: 'encounter', name: '', description: 'You find a vent regulator under the tea trolley.',
        access: 'open', existingPlaceId: '', entities: [{ kind: 'feature', name: 'Airflow Lever', description: 'A brass control.' }] };
    return {
      outcome: 'location', name: 'Bureau of Unauthorized Air', access: 'control', existingPlaceId: '',
      description: 'A tea trolley waits on the wrong side of the air ducts. It is accruing interest.',
      entities: [{ kind: 'creature', name: 'Unfiled Complaint', description: 'An accordion of overdue paperwork.' },
        { kind: 'feature', name: 'Airflow Lever', description: 'The brass handle smells of office tea.' }]
    };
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
    const data = handled(JSON.parse(completion.messages.at(-1).content));
    response.writeHead(200, { 'content-type': 'application/json' }).end(JSON.stringify({
      choices: [{ message: { content: JSON.stringify(data) } }]
    }));
  } catch {
    response.writeHead(400).end();
  }
}).listen(Number(process.argv[2]), '127.0.0.1');
