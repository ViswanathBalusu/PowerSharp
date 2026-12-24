// Talks to the agent server without the app, to prepare what a test starts with.
import { randomUUID } from 'node:crypto';
import type { RunningServer } from './agentServer.ts';

type Server = Pick<RunningServer, 'origin' | 'token'>;

export async function call(server: Server, path: string, init: RequestInit = {}): Promise<Response> {
  const response = await fetch(server.origin + path, { ...init, headers: { ...init.headers, Authorization: `Bearer ${server.token}` } });
  if (!response.ok) throw new Error(`${path} answered ${response.status}: ${await response.text()}`);
  return response;
}

const json = (value: unknown): RequestInit => ({ method: 'POST', body: JSON.stringify(value), headers: { 'Content-Type': 'application/json' } });

export async function createWorkspace(server: Server, title: string, deck?: Uint8Array<ArrayBuffer>): Promise<string> {
  const init: RequestInit =
    deck === undefined
      ? json({ title })
      : { method: 'POST', body: deck, headers: { 'Content-Type': 'application/octet-stream', 'Content-Disposition': `attachment; filename="${title}.pptx"` } };
  const { id } = (await (await call(server, '/api/v1/workspaces', init)).json()) as { id: string };
  return id;
}

export interface Interrupt {
  id: string;
}

/** Changes a deck as another tab of the same person does. */
export async function edit(server: Server, workspace: string, ...ops: Record<string, unknown>[]): Promise<void> {
  const path = `/api/v1/workspaces/${workspace}`;
  const { version } = ((await (await call(server, `${path}/state`)).json()) as { workspace: { version: number } }).workspace;
  await call(server, `${path}/operations`, json({ ifMatchVersion: version, ops }));
}

/** Runs one segment of the agent and gives its events. */
export async function run(server: Server, workspaceId: string, threadId: string, changes: Record<string, unknown>): Promise<Record<string, unknown>[]> {
  const input = { threadId, runId: randomUUID(), messages: [], state: {}, tools: [], context: [], forwardedProps: { powersharp: { workspaceId } }, ...changes };
  const text = await (await call(server, '/agui', json(input))).text();
  return [...text.matchAll(/^data: ?(.*)$/gm)].map((match) => JSON.parse(match[1]!) as Record<string, unknown>);
}

/** The deck that the scripted model makes: five slides, with a chart on the third. */
export async function makeDeck(server: Server): Promise<Uint8Array<ArrayBuffer>> {
  const workspace = await createWorkspace(server, 'Sample');
  const thread = ((await (await call(server, `/api/v1/workspaces/${workspace}/threads`, { method: 'POST' })).json()) as { id: string }).id;
  const messages = [{ id: 'm1', role: 'user', content: 'Make me a deck' }];
  await run(server, workspace, thread, { messages });
  const state = (await (await call(server, `/api/v1/workspaces/${workspace}/state`)).json()) as { interactions: { id: string }[] };
  const { messages: stored } = (await (await call(server, `/api/v1/workspaces/${workspace}/threads/${thread}`)).json()) as {
    messages: { id: string; role: string; toolCallId?: string }[];
  };
  await run(server, workspace, thread, {
    messages: stored.filter((message) => message.role !== 'interaction').map(({ id, role, toolCallId }) => ({ id, role, content: '', ...(toolCallId === undefined ? {} : { toolCallId }) })),
    resume: state.interactions.map(({ id }) => ({ interruptId: id, status: 'resolved', payload: { approved: true } })),
  });
  const deck = await (await call(server, `/api/v1/workspaces/${workspace}/deck`)).arrayBuffer();
  await call(server, `/api/v1/workspaces/${workspace}`, { method: 'DELETE' });
  return new Uint8Array(deck);
}
