// Streams that the agent host really sends: the golden files of the conformance tests of PowerSharp.Agents.AgUi (T41.06.08). Each file has the segments of one scenario, one
// event on a line and an empty line between two segments. For tests only.
import type { AgentUiState } from '../api/types';

const files = import.meta.glob<string>('../../../../../tests/PowerSharp.Agents.AgUi.Tests/Snapshots/ConformanceTests.*.txt', {
  query: '?raw',
  import: 'default',
  eager: true,
});

export type WireEvent = Record<string, unknown> & { type: string };

export const recordings: ReadonlyMap<string, WireEvent[][]> = new Map(
  Object.entries(files).map(([path, text]) => [
    /IsTheSameAndConforms\.(.+)\.txt$/.exec(path)?.[1] ?? path,
    text
      .replaceAll('\r\n', '\n')
      .split(/\n\n+/)
      .map((segment) => segment.split('\n').filter((line) => line.startsWith('{')).map((line) => JSON.parse(line) as WireEvent))
      .filter((segment) => segment.length > 0),
  ]),
);

export function segmentsOf(name: string): WireEvent[][] {
  const segments = recordings.get(name);
  if (segments === undefined) throw new Error(`There is no recording ${name}.`);
  return segments;
}

export const toSse = (events: readonly object[]): string => events.map((event) => `data: ${JSON.stringify(event)}\n\n`).join('');

/** A body that comes in pieces of a few bytes, which end within lines and characters. */
export function bodyOf(text: string, pieceSize = 7): ReadableStream<Uint8Array<ArrayBuffer>> {
  const bytes = new TextEncoder().encode(text);
  let at = 0;
  return new ReadableStream({
    pull(controller) {
      if (at >= bytes.length) controller.close();
      else controller.enqueue(bytes.slice(at, (at += pieceSize)));
    },
  });
}

export function stateOf(seq: number, changes: Partial<AgentUiState> = {}): AgentUiState {
  return {
    schemaVersion: 1,
    seq,
    workspace: {
      id: 'w_1',
      title: 'Plan',
      version: 3,
      etag: 'abc-3',
      slideSize: { widthEmu: 12192000, heightEmu: 6858000 },
      canUndo: false,
      canRedo: false,
      saved: true,
      error: null,
    },
    slides: [1, 2, 3].map((n) => ({ ref: `slide:${255 + n}`, index: n, title: `Slide ${n}`, hidden: false, rev: 1, lint: { error: 0, warning: 0, info: 0 } })),
    run: null,
    interactions: [],
    lint: { counts: { error: 0, warning: 0, info: 0 }, truncated: false, top: [] },
    artifacts: [],
    plan: null,
    focus: null,
    ...changes,
  };
}
