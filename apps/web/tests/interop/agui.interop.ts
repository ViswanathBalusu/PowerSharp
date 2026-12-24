// The official AG-UI JavaScript client against the agent server with the scripted model (TR-AGT-004). It uses the package as any other program would, without the app.
// Run it with: npm run test:interop
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { HttpAgent, type BaseEvent, type Message } from '@ag-ui/client';
import { startAgentServer, type RunningServer } from '../support/agentServer.ts';
import { call, createWorkspace, makeDeck } from '../support/deck.ts';

let server: RunningServer;
let sample: Uint8Array<ArrayBuffer>;

before(async () => {
  server = await startAgentServer();
  sample = await makeDeck(server);
});

after(() => server?.stop());

interface State {
  slides: { ref: string }[];
  run: { id: string; state: string } | null;
  interactions: { id: string; kind: string }[];
}

async function setUp(isEmpty = false) {
  const workspaceId = await createWorkspace(server, 'Interop', isEmpty ? undefined : sample);
  const { id: threadId } = (await (await call(server, `/api/v1/workspaces/${workspaceId}/threads`, { method: 'POST' })).json()) as { id: string };
  const agent = new HttpAgent({ url: `${server.origin}/agui`, headers: { Authorization: `Bearer ${server.token}` }, threadId });
  const forwardedProps = { powersharp: { workspaceId } };
  const run = async (options: { say?: string; resume?: unknown[]; onEvent?: (event: BaseEvent) => void } = {}) => {
    const events: BaseEvent[] = [];
    if (options.say !== undefined) agent.addMessage({ id: crypto.randomUUID(), role: 'user', content: options.say } as Message);
    const parameters = { forwardedProps, ...(options.resume === undefined ? {} : { resume: options.resume }) } as Parameters<HttpAgent['runAgent']>[0];
    await agent
      .runAgent(parameters, {
        onEvent: ({ event }) => {
          events.push(event);
          options.onEvent?.(event);
        },
      })
      .catch((error: unknown) => {
        // The client throws for a run that failed; the events say why.
        if (!events.some((event) => event.type === 'RUN_ERROR')) throw error;
      });
    return events;
  };
  return { agent, run, workspaceId, state: () => agent.state as State };
}

const types = (events: BaseEvent[]) => new Set(events.map((event) => String(event.type)));
const lastText = (messages: Message[]) => messages.findLast((message) => message.role === 'assistant')?.content;

test('text and the state', async () => {
  const { agent, run, state } = await setUp();
  const events = await run({ say: 'Hello' });
  assert.ok(types(events).has('STATE_SNAPSHOT'));
  assert.equal(events.at(-1)?.type, 'RUN_FINISHED');
  assert.equal(lastText(agent.messages), 'I have nothing to change.');
  assert.equal(state().slides.length, 5);
});

test('calls of tools and patches of the state', async () => {
  const { agent, run, workspaceId, state } = await setUp();
  const events = await run({ say: 'Make this shorter' });
  for (const type of ['TOOL_CALL_START', 'TOOL_CALL_ARGS', 'TOOL_CALL_END', 'TOOL_CALL_RESULT', 'STATE_DELTA']) assert.ok(types(events).has(type), type);
  assert.equal(lastText(agent.messages), 'I made the text shorter.');
  // The state that the client worked out from the patches is the one of the server.
  const { slides } = (await (await call(server, `/api/v1/workspaces/${workspaceId}/state`)).json()) as State;
  assert.deepEqual(state().slides, slides);
});

test('an interrupt and its resume', async () => {
  const { agent, run, state } = await setUp(true);
  const first = await run({ say: 'Make me a deck' });
  const outcome = (first.at(-1) as BaseEvent & { outcome?: { type: string; interrupts: { id: string }[] } }).outcome;
  assert.equal(outcome?.type, 'interrupt');
  assert.equal(state().slides.length, 0);
  const resume = outcome.interrupts.map(({ id }) => ({ interruptId: id, status: 'resolved', payload: { approved: true } }));
  const second = await run({ resume });
  assert.equal(second.at(-1)?.type, 'RUN_FINISHED');
  assert.equal(state().slides.length, 5);
  assert.match(String(lastText(agent.messages)), /^The deck is built/);
});

test('a run that is cancelled', async () => {
  const { run, state } = await setUp();
  let isSent = false;
  const events = await run({
    say: 'Give me a long answer',
    onEvent: (event) => {
      if (event.type !== 'TEXT_MESSAGE_CONTENT' || isSent) return;
      isSent = true;
      void call(server, `/api/v1/runs/${state().run!.id}/cancel`, { method: 'POST' });
    },
  });
  assert.ok(isSent);
  assert.equal(events.at(-1)?.type, 'RUN_FINISHED');
  assert.ok(events.length < 200);
  assert.equal(state().run?.state, 'cancelled');
});

test('a run that fails', async () => {
  const { run } = await setUp();
  const events = await run({ say: 'Please fail' });
  const error = events.find((event) => event.type === 'RUN_ERROR') as (BaseEvent & { code?: string }) | undefined;
  assert.equal(error?.code, 'PSA4109');
});
