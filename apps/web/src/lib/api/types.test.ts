import { describe, expect, it } from 'vitest';
import { validate } from '../interactions/schema';
import { recordings, stateOf } from '../testing/recordings';
import { toRunInput } from '../transport/AgentTransport';

const schemas = import.meta.glob<{ default: unknown }>('../schemas/*.schema.json', { eager: true });
const schema = (name: string): unknown => schemas[`../schemas/${name}.schema.json`]!.default;

// The types in types.ts are written by hand, and these samples have those types: when the server changes a contract, its exported schema refuses them.
describe('the contracts of the server', () => {
  it('has every schema that the app relies on', () => expect(Object.keys(schemas).length).toBe(25));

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

  it('finds a member that has another type', () => {
    expect(validate({ ...stateOf(1), slides: 'none' }, schema('agent-ui-state'))).not.toEqual([]);
  });
});
