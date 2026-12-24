import { describe, expect, it } from 'vitest';
import { validate } from '../interactions/schema';
import type { ChangeList, LintPage, SlideDiff, Snapshot } from './types';
import { recordings, stateOf } from '../testing/recordings';
import { toRunInput } from '../transport/AgentTransport';

const schemas = import.meta.glob<{ default: unknown }>('../schemas/*.schema.json', { eager: true });
const schema = (name: string): unknown => schemas[`../schemas/${name}.schema.json`]!.default;

// The types in types.ts are written by hand, and these samples have those types: when the server changes a contract, its exported schema refuses them.
describe('the contracts of the server', () => {
  it('has every schema that the app relies on', () => expect(Object.keys(schemas).length).toBe(30));

  it('takes the state that the app works with, and the recorded ones', () => {
    expect(validate(stateOf(1), schema('agent-ui-state'))).toEqual([]);
    const states = [...recordings.values()].flat(2).filter((event) => event.type === 'STATE_SNAPSHOT');
    expect(states.length).toBeGreaterThan(0);
    for (const event of states) {
      const { client: _, ...state } = event['snapshot'] as Record<string, unknown>;
      expect(validate(state, schema('agent-ui-state'))).toEqual([]);
    }
  });

  it('takes what the app sends', () => {
    const { state } = toRunInput({ workspaceId: 'w', threadId: 't', runId: 'r', messages: [], client: { currentSlide: 'slide:256', selection: ['slide:256/shape:2'], view: { zoom: 1.5 } } });
    expect(validate(state.client, schema('agent-client-state'))).toEqual([]);
    expect(validate({ title: 'A' }, schema('create-workspace-request'))).toEqual([]);
    expect(validate({ title: 'A' }, schema('rename-workspace-request'))).toEqual([]);
    expect(validate({ ifMatchVersion: 3 }, schema('history-request'))).toEqual([]);
    expect(validate({ choice: 'a' }, schema('choice-response'))).toEqual([]);
  });

  it('takes the findings, changes, snapshots and comparisons that the app works with', () => {
    const lint: LintPage = {
      deckVersion: 3,
      total: 1,
      counts: { error: 1, warning: 0, info: 0 },
      isIncomplete: false,
      findings: [{ ruleId: 'PSL0101', severity: 'error', ref: 'slide:256/shape:2', title: 'A', message: 'B', suggestedOps: [{ op: 'deleteElement', targets: ['slide:256/shape:2'] }] }],
    };
    expect(validate(lint, schema('lint'))).toEqual([]);
    const changes: ChangeList = {
      deckVersion: 3,
      total: 1,
      changes: [
        {
          sequence: 1,
          time: '2026-12-24T10:00:00Z',
          origin: { kind: 'agent', channel: 'agUi', runId: 'r' },
          versionBefore: 2,
          versionAfter: 3,
          kinds: ['text', 'slidesAdded'],
          summary: 'C',
          slides: ['slide:256'],
          status: 'present',
          undoSteps: 1,
          snapshot: null,
        },
      ],
    };
    expect(validate(changes, schema('change-list'))).toEqual([]);
    const image = { mediaType: 'image/png', width: 4, height: 3, data: 'AAAA' };
    const diff: SlideDiff = { slide: 'slide:256', deckVersion: 3, isSame: false, changed: ['slide:256/shape:2'], before: image, after: null };
    expect(validate(diff, schema('slide-diff'))).toEqual([]);
    const snapshots: Snapshot[] = [
      { number: 1, createdAt: '2026-12-24T10:00:00Z', reason: 'run', slideCount: 2, name: null, runId: 'r' },
      { number: 2, createdAt: '2026-12-24T10:00:00Z', reason: 'checkpoint', slideCount: 2, name: 'Here', runId: null },
    ];
    expect(validate({ snapshots }, schema('snapshot-list'))).toEqual([]);
    expect(validate({ ifMatchVersion: 3 }, schema('restore-request'))).toEqual([]);
    expect(validate({ name: 'Here', ifMatchVersion: 3 }, schema('checkpoint-request'))).toEqual([]);
  });

  it('finds a member that has another type', () => {
    expect(validate({ ...stateOf(1), slides: 'none' }, schema('agent-ui-state'))).not.toEqual([]);
  });
});
