// The official A2A JavaScript client against the agent server with the scripted model (TR-AGT-006), in both bindings that the Agent Card offers. It knows nothing of PowerSharp
// but the address, the token and the two media types of docs/guides/agent-protocols.md. Run it with: npm run test:interop
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { Message, Task } from '@a2a-js/sdk';
import { ClientFactory, ClientFactoryOptions, JsonRpcTransportFactory, RestTransportFactory, type Client } from '@a2a-js/sdk/client';
import { TaskNotFoundError } from '@a2a-js/sdk/errors';
import { startAgentServer, type RunningServer } from '../support/agentServer.ts';
import { createWorkspace, makeDeck } from '../support/deck.ts';

const questionType = 'application/vnd.powersharp.interaction+json';
const responseType = 'application/vnd.powersharp.interaction-response+json';

let server: RunningServer;
let sample: Uint8Array<ArrayBuffer>;

before(async () => {
  server = await startAgentServer({ settings: { Doors__A2A: 'true' } });
  sample = await makeDeck(server);
});

after(() => server?.stop());

/** A client that has found the agent by its card, and signs in as the card says. */
async function connect(binding: string, token = server.token): Promise<Client> {
  const fetchImpl: typeof fetch = (input, init) => {
    const headers = new Headers(init?.headers);
    headers.set('Authorization', `Bearer ${token}`);
    return fetch(input, { ...init, headers });
  };
  const options = ClientFactoryOptions.createFrom(ClientFactoryOptions.default, {
    transports: [new JsonRpcTransportFactory({ fetchImpl }), new RestTransportFactory({ fetchImpl })],
    preferredTransports: [binding],
  });
  const client = await new ClientFactory(options).createFromUrl(server.origin);
  assert.equal(client.transport.protocolName, binding);
  return client;
}

type Request = Parameters<Client['sendMessage']>[0];

function request(message: Record<string, unknown>): Request {
  return {
    tenant: '',
    message: Message.fromJSON({ messageId: crypto.randomUUID(), role: 'ROLE_USER', ...message }),
    configuration: undefined,
    metadata: undefined,
  };
}

const say = (text: string, workspaceId?: string): Request =>
  request({ parts: [{ text }], ...(workspaceId === undefined ? {} : { metadata: { powersharp: { workspaceId } } }) });

async function send(client: Client, message: Request): Promise<Task> {
  const result = await client.sendMessage(message);
  assert.ok('status' in result, 'The agent answers with a task.');
  return result;
}

type Json = { status: { state: string; message?: { parts: { text?: string; data?: { id: string }; mediaType?: string }[] } } };
const inWords = (task: Pick<Task, 'status'>): Json['status'] => (Task.toJSON({ ...Task.fromJSON({}), status: task.status }) as Json).status;
const stateOf = (task: Pick<Task, 'status'>) => inWords(task).state;
const textOf = (task: Pick<Task, 'status'>) => inWords(task).message?.parts.map((part) => part.text ?? '').join('');

/** The answer to every question of a task that waits. */
function approve(task: Pick<Task, 'status'>, taskId: string): Request {
  const questions = (inWords(task).message?.parts ?? []).filter((part) => part.mediaType === questionType);
  assert.ok(questions.length > 0, 'The task asks something.');
  const parts = questions.map(({ data }) => ({ mediaType: responseType, data: { interactionId: data!.id, status: 'resolved', payload: { approved: true } } }));
  return request({ taskId, parts });
}

for (const binding of ['JSONRPC', 'HTTP+JSON']) {
  test(`${binding}: a message and its task`, async () => {
    const client = await connect(binding);
    const task = await send(client, say('Hello'));
    assert.equal(stateOf(task), 'TASK_STATE_COMPLETED');
    assert.equal(textOf(task), 'I have nothing to change.');
    const again = await client.getTask({ tenant: '', id: task.id });
    assert.equal(stateOf(again), 'TASK_STATE_COMPLETED');
    const { tasks, totalSize } = await client.listTasks({ tenant: '', contextId: task.contextId, status: 0, pageToken: '', statusTimestampAfter: undefined });
    assert.equal(totalSize, 1);
    assert.equal(tasks[0]?.id, task.id);
    await assert.rejects(client.getTask({ tenant: '', id: 'r_no' }), TaskNotFoundError);
  });

  test(`${binding}: a stream`, async () => {
    const client = await connect(binding);
    const states: string[] = [];
    let text: string | undefined;
    for await (const { payload } of client.sendMessageStream(say('What would you change?', await createWorkspace(server, 'Interop', sample)))) {
      if (payload?.$case !== 'task' && payload?.$case !== 'statusUpdate') continue;
      states.push(stateOf(payload.value));
      text = textOf(payload.value) ?? text;
    }
    assert.equal(states[0], 'TASK_STATE_SUBMITTED');
    assert.ok(states.slice(1, -1).every((state) => state === 'TASK_STATE_WORKING'));
    assert.equal(states.at(-1), 'TASK_STATE_COMPLETED');
    assert.match(text ?? '', /^## What I would change[^]*onerror/);
  });

  test(`${binding}: a question and its answer`, async () => {
    const client = await connect(binding);
    const asked = await send(client, say('Make me a deck'));
    assert.equal(stateOf(asked), 'TASK_STATE_INPUT_REQUIRED');
    // A text approves nothing.
    const still = await send(client, request({ taskId: asked.id, parts: [{ text: 'Yes, I approve.' }] }));
    assert.equal(stateOf(still), 'TASK_STATE_INPUT_REQUIRED');
    const done = await send(client, approve(asked, asked.id));
    assert.equal(done.id, asked.id);
    assert.equal(stateOf(done), 'TASK_STATE_COMPLETED');
    assert.match(textOf(done) ?? '', /^The deck is built/);
  });

  test(`${binding}: a task that is cancelled`, async () => {
    const client = await connect(binding);
    let id = '';
    let isCancelled = false;
    let last: string | undefined;
    for await (const { payload } of client.sendMessageStream(say('Give me a long answer'))) {
      if (payload?.$case === 'task') id = payload.value.id;
      if (payload?.$case !== 'statusUpdate') continue;
      last = stateOf(payload.value);
      if (isCancelled || textOf(payload.value) === undefined) continue;
      isCancelled = true;
      assert.equal(stateOf(await client.cancelTask({ tenant: '', id, metadata: undefined })), 'TASK_STATE_CANCELED');
    }
    assert.ok(isCancelled);
    assert.equal(last, 'TASK_STATE_CANCELED');
  });

  test(`${binding}: a file and its address`, async () => {
    const client = await connect(binding);
    const asked = await send(client, say('Export it', await createWorkspace(server, 'Interop', sample)));
    const done = await send(client, approve(asked, asked.id));
    assert.equal(stateOf(done), 'TASK_STATE_COMPLETED');
    const inline = done.artifacts[0]?.parts[0]?.content;
    assert.ok(inline?.$case === 'raw');
    const link = (await client.getTask({ tenant: '', id: done.id })).artifacts[0]?.parts[0]?.content;
    assert.ok(link?.$case === 'url');
    assert.ok(link.value.startsWith(`${server.origin}/`));
    const file = await fetch(link.value, { headers: { Authorization: `Bearer ${server.token}` } });
    assert.equal(file.status, 200);
    const bytes = Buffer.from(await file.arrayBuffer());
    assert.ok(bytes.equals(inline.value));
    assert.match(bytes.toString('utf8'), /Q3 review/);
    assert.equal((await fetch(link.value)).status, 401);
  });

  test(`${binding}: nobody without a token`, async () => {
    const client = await connect(binding, 'wrong');
    await assert.rejects(client.sendMessage(say('Hello')));
  });
}
