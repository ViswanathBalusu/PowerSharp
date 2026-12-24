import { describe, expect, it, vi } from 'vitest';
import { bodyOf } from '../testing/recordings';
import { readEvents } from './sse';

async function read(text: string, pieceSize?: number) {
  const events = [];
  for await (const event of readEvents(bodyOf(text, pieceSize))) events.push(event);
  return events;
}

describe('readEvents', () => {
  const text = ': connected\n\nid: 7\nevent: update\ndata: {"a":"Ä 日本 🎉"}\n\ndata: one\ndata:two\n\n: keep-alive\n\n';

  it.each([1, 2, 3, 5, 64, 4096])('reads pieces of %i bytes', async (size) => {
    expect(await read(text, size)).toEqual([
      { id: '7', event: 'update', data: '{"a":"Ä 日本 🎉"}' },
      { id: '7', event: 'message', data: 'one\ntwo' },
    ]);
  });

  it.each(['\r\n', '\r'])('knows the line end %j', async (end) => {
    for (const size of [1, 2, 3, 100]) {
      expect(await read(`data: a${end}${end}data: b${end}${end}`, size)).toMatchObject([{ data: 'a' }, { data: 'b' }]);
    }
  });

  it('leaves out an event that was cut off', async () => {
    expect(await read('data: a\n\ndata: b')).toMatchObject([{ data: 'a' }]);
  });

  it('reports every piece, comments too', async () => {
    const activity = vi.fn();
    for await (const _ of readEvents(bodyOf(': keep-alive\n\n', 4), activity));
    expect(activity.mock.calls.length).toBeGreaterThanOrEqual(4);
  });
});
