import { describe, expect, it, vi } from 'vitest';
import { ApiError } from '../api/problem';
import { bodyOf, recordings, segmentsOf, toSse, type WireEvent } from '../testing/recordings';
import type { AgentEvent, AgentRequest, AgentTransport, Send } from './AgentTransport';
import { AgUiClientTransport } from './AgUiClientTransport';
import { FetchSseTransport } from './FetchSseTransport';

const request: AgentRequest = {
  workspaceId: 'w_1',
  threadId: 't_00000000000000000000000000000002',
  runId: 'client-run-1',
  messages: [{ id: 'm1', role: 'user', text: 'Hello', uploads: [] }],
  client: { currentSlide: 'slide:256', selection: ['slide:256/shape:2'], view: { zoom: 1 } },
};

const answer = (text: string, pieceSize?: number) => new Response(bodyOf(text, pieceSize), { headers: { 'Content-Type': 'text/event-stream' } });

async function collect(transport: AgentTransport, signal = new AbortController().signal, of = request) {
  const events: AgentEvent[] = [];
  await transport.run(of, (event) => events.push(event), signal);
  return events;
}

/** What a stream must give, worked out from the wire without either implementation. */
const texts = (events: WireEvent[]) => events.filter((event) => event.type === 'TEXT_MESSAGE_CONTENT').map((event) => event['delta']);

describe.each<[string, (send: Send) => AgentTransport]>([
  ['the official client', (send) => new AgUiClientTransport(send)],
  ['the transport of this repository', (send) => new FetchSseTransport(send)],
])('%s', (_, create) => {
  it.each([...recordings.keys()])('gives every event of the recording %s', async (name) => {
    for (const segment of segmentsOf(name)) {
      const events = await collect(create(() => Promise.resolve(answer(toSse(segment), 997))));
      expect(events.filter((event) => event.type === 'text').map((event) => event.delta)).toEqual(texts(segment));
      expect(events.filter((event) => event.type === 'state').map((event) => event.state)).toEqual(
        segment.filter((event) => event.type === 'STATE_SNAPSHOT').map((event) => event['snapshot']),
      );
      expect(events.filter((event) => event.type === 'patch').map((event) => event.patch)).toEqual(
        segment.filter((event) => event.type === 'STATE_DELTA').map((event) => event['delta']),
      );
      expect(events.filter((event) => event.type === 'toolResult')).toHaveLength(segment.filter((event) => event.type === 'TOOL_CALL_RESULT').length);
      const last = segment.at(-1)!;
      expect(events.at(-1)?.type).toBe(last.type === 'RUN_ERROR' ? 'failed' : 'finished');
    }
  });

  it('reads pieces that end anywhere, and comment lines', async () => {
    const segment = segmentsOf('edit-with-a-selection')[0]!;
    const text = ': connected\n\n' + toSse(segment).replaceAll('\n\n', '\n\n: keep-alive\n\n');
    const whole = await collect(create(() => Promise.resolve(answer(text, 1 << 20))));
    for (const size of [1, 3, 11]) expect(await collect(create(() => Promise.resolve(answer(text, size))))).toEqual(whole);
  });

  it('gives a failure with its code and hint', async () => {
    const events = await collect(
      create(() =>
        Promise.resolve(
          answer(
            toSse([
              { type: 'RUN_STARTED', threadId: request.threadId, runId: request.runId, protocolVersion: '1.0' },
              { type: 'RUN_ERROR', message: 'The model did not answer.', code: 'PSA4109', metadata: { powersharp: { hint: 'Try again.' } } },
            ]),
          ),
        ),
      ),
    );
    expect(events).toEqual([{ type: 'started' }, { type: 'failed', code: 'PSA4109', message: 'The model did not answer.', hint: 'Try again.' }]);
  });

  it('takes the plain text of a question, and nothing of a report or of another activity', async () => {
    const activity = (interactionId: string | null, activityType = 'powersharp:a2ui') => ({
      type: 'ACTIVITY_SNAPSHOT',
      messageId: `${interactionId ?? 'report'}_a2ui`,
      activityType,
      replace: true,
      content: { surfaceId: interactionId ?? 'report', interactionId, text: 'Sign it off?', messages: [] },
    });
    const events = await collect(
      create(() =>
        Promise.resolve(
          answer(
            toSse([
              { type: 'RUN_STARTED', threadId: request.threadId, runId: request.runId, protocolVersion: '1.0' },
              activity(null),
              activity('other', 'example:chart'),
              activity('q1'),
              { type: 'RUN_FINISHED', threadId: request.threadId, runId: request.runId, outcome: { type: 'success' } },
            ]),
          ),
        ),
      ),
    );
    expect(events).toEqual([{ type: 'started' }, { type: 'questionText', interactionId: 'q1', text: 'Sign it off?' }, { type: 'finished', outcome: 'success' }]);
  });

  it('sends the request in the form of the protocol, with what the person looks at', async () => {
    const send = vi.fn<Send>(() => Promise.resolve(answer(toSse(segmentsOf('approval-accepted')[1]!))));
    await collect(create(send), undefined, {
      ...request,
      messages: [
        { id: 'm1', role: 'user', text: 'Hello', uploads: ['u_1'] },
        { id: 'm2', role: 'assistant' },
        { id: 'm3', role: 'tool', toolCallId: 'a' },
      ],
      resume: [{ interruptId: 'i_1', status: 'resolved', payload: { approved: true } }],
    });
    const [path, init] = send.mock.calls[0]!;
    expect(path).toBe('/agui');
    expect(init.method).toBe('POST');
    expect(new Headers(init.headers).get('Accept')).toContain('text/event-stream');
    const body = JSON.parse(init.body as string) as Record<string, unknown>;
    expect(body).toMatchObject({
      threadId: request.threadId,
      runId: request.runId,
      state: { client: request.client },
      forwardedProps: { powersharp: { workspaceId: 'w_1', a2ui: ['https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json'] } },
      resume: [{ interruptId: 'i_1', status: 'resolved', payload: { approved: true } }],
    });
    const messages = body['messages'] as { id: string; content: unknown }[];
    expect(messages.map((message) => message.id)).toEqual(['m1', 'm2', 'm3']);
    expect(messages[0]?.content).toEqual([
      { type: 'text', text: 'Hello' },
      { type: 'document', source: { type: 'file', provider: 'powersharp', value: 'u_1' } },
    ]);
  });

  it('passes a refusal on as it is', async () => {
    const refusal = new ApiError('A run is active.', { status: 409, code: 'PSA4102', hint: 'Wait.' });
    await expect(collect(create(() => Promise.reject(refusal)))).rejects.toBe(refusal);
  });

  it('says that a stream broke off', async () => {
    const segment = segmentsOf('approval-accepted')[0]!.slice(0, 4);
    await expect(collect(create(() => Promise.resolve(answer(toSse(segment)))))).rejects.toMatchObject({ code: 'NETWORK' });
  });

  it('ends with an AbortError when the person leaves', async () => {
    const abort = new AbortController();
    const send: Send = (_path, init) => {
      const body = new ReadableStream<Uint8Array<ArrayBuffer>>({
        start(controller) {
          controller.enqueue(new TextEncoder().encode(toSse(segmentsOf('approval-accepted')[0]!.slice(0, 3))));
          init.signal?.addEventListener('abort', () => controller.error(new DOMException('gone', 'AbortError')));
        },
      });
      return Promise.resolve(new Response(body, { headers: { 'Content-Type': 'text/event-stream' } }));
    };
    const run = create(send).run(request, (event) => event.type === 'textStarted' && abort.abort(), abort.signal);
    await expect(run).rejects.toMatchObject({ name: 'AbortError' });
  });
});
