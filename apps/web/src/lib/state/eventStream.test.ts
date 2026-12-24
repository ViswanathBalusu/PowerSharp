import { describe, expect, it, vi } from 'vitest';
import { ApiError } from '../api/problem';
import { stateOf } from '../testing/recordings';
import { EventStream, type ConnectionState } from './eventStream';

/** A clock that moves only when a test says so. */
class FakeTimers {
  time = 0;
  private next = 1;
  private readonly all = new Map<number, { at: number; callback: () => void }>();
  now = () => this.time;
  random = () => 1;
  set = (callback: () => void, delay: number) => {
    this.all.set(this.next, { at: this.time + delay, callback });
    return this.next++;
  };
  clear = (timer: unknown) => void this.all.delete(timer as number);
  async pass(milliseconds: number) {
    const end = this.time + milliseconds;
    while (true) {
      const due = [...this.all].filter(([, timer]) => timer.at <= end).sort((a, b) => a[1].at - b[1].at)[0];
      if (due === undefined) break;
      this.all.delete(due[0]);
      this.time = due[1].at;
      due[1].callback();
      await settle();
    }
    this.time = end;
  }
}

const settle = () => new Promise((resolve) => setTimeout(resolve, 0));

/** A connection that a test writes to. */
function connection() {
  let controller!: ReadableStreamDefaultController<Uint8Array>;
  const body = new ReadableStream<Uint8Array>({ start: (c) => void (controller = c) });
  return {
    response: new Response(body as ReadableStream<Uint8Array<ArrayBuffer>>),
    write: (text: string) => controller.enqueue(new TextEncoder().encode(text)),
    end: () => controller.close(),
    abort: () => controller.error(new DOMException('gone', 'AbortError')),
  };
}

function start(answers: (() => Response | Promise<Response>)[]) {
  const timers = new FakeTimers();
  const states: ConnectionState[] = [];
  const snapshots: number[] = [];
  const patches: unknown[] = [];
  const open = vi.fn(async (_after: number | null, _signal: AbortSignal) => {
    const answer = answers.shift();
    if (answer === undefined) return new Promise<Response>(() => {});
    return answer();
  });
  const stream = new EventStream(
    open,
    { snapshot: (state) => snapshots.push(state.seq), patch: (patch) => patches.push(patch), connection: (state) => states.push(state) },
    timers,
  );
  const done = stream.run();
  return { stream, timers, states, snapshots, patches, open, done };
}

const refuse = (error: unknown) => () => Promise.reject(error);

describe('EventStream', () => {
  it('comes back with the number of the last event and gets what it missed', async () => {
    const first = connection();
    const second = connection();
    const { stream, timers, states, snapshots, patches, open } = start([() => first.response, () => second.response]);
    first.write(`: connected\n\nid: 5\nevent: reset\ndata: ${JSON.stringify({ state: stateOf(5) })}\n\n`);
    first.write('id: 6\nevent: update\ndata: {"patch":[{"op":"replace","path":"/seq","value":6}]}\n\n');
    await settle();
    expect(states.map((state) => state.name)).toEqual(['connecting', 'live']);
    expect(open.mock.calls[0]?.[0]).toBeNull();

    first.end();
    await settle();
    expect(states.at(-1)).toMatchObject({ name: 'lost', retryAt: 500 });
    await timers.pass(500);
    second.write('id: 7\nevent: update\ndata: {"patch":[{"op":"replace","path":"/seq","value":7}]}\n\n');
    await settle();
    expect(open.mock.calls[1]?.[0]).toBe(6);
    expect(states.at(-1)?.name).toBe('live');
    expect(snapshots).toEqual([5]);
    expect(patches).toHaveLength(2);
    stream.stop();
  });

  it('takes a reset after it was away for too long', async () => {
    const first = connection();
    const { stream, snapshots } = start([() => first.response]);
    first.write(`id: 90\nevent: reset\ndata: ${JSON.stringify({ state: stateOf(90) })}\n\n`);
    await settle();
    expect(snapshots).toEqual([90]);
    stream.stop();
  });

  it('waits longer after each failure, at most half a minute, and begins anew after a success', async () => {
    const down = refuse(new TypeError('fetch failed'));
    const back = connection();
    const { stream, timers, states } = start([down, down, down, down, down, down, down, down, () => back.response, down]);
    const waits: number[] = [];
    for (let i = 0; i < 8; i++) {
      await settle();
      const state = states.at(-1);
      if (state?.name !== 'lost') throw new Error('not lost');
      waits.push(state.retryAt - timers.now());
      await timers.pass(state.retryAt - timers.now());
    }
    expect(waits).toEqual([500, 1000, 2000, 4000, 8000, 16000, 30000, 30000]);
    back.write(': connected\n\n');
    await settle();
    back.end();
    await settle();
    expect(states.at(-1)).toMatchObject({ name: 'lost', retryAt: timers.now() + 500, error: { code: 'NETWORK' } });
    stream.stop();
  });

  it('waits as long as the server asks', async () => {
    const { stream, states } = start([refuse(new ApiError('Too many streams.', { status: 429, retryAfter: 12 }))]);
    await settle();
    expect(states.at(-1)).toMatchObject({ name: 'lost', retryAt: 12_000, error: { code: 'HTTP 429' } });
    stream.stop();
  });

  it('gives up a connection that says nothing for three heartbeats', async () => {
    const silent = connection();
    const { stream, timers, states, open } = start([() => silent.response]);
    open.mock.calls[0]?.[1].addEventListener('abort', silent.abort);
    silent.write(': connected\n\n');
    await settle();
    await timers.pass(40_000);
    silent.write(': keep-alive\n\n');
    await settle();
    await timers.pass(44_000);
    expect(states.at(-1)?.name).toBe('live');
    await timers.pass(1_100);
    expect(states.at(-1)?.name).toBe('lost');
    stream.stop();
  });

  it.each([401, 404])('ends after status %i', async (status) => {
    const { states, done, open } = start([refuse(new ApiError('No.', { status }))]);
    await done;
    expect(states.at(-1)?.name).toBe('ended');
    expect(open).toHaveBeenCalledTimes(1);
  });

  it('tries again at once when asked to, and stops', async () => {
    const { stream, open, done } = start([refuse(new TypeError()), refuse(new TypeError())]);
    await settle();
    stream.retry();
    await settle();
    expect(open).toHaveBeenCalledTimes(2);
    stream.stop();
    await done;
  });
});
