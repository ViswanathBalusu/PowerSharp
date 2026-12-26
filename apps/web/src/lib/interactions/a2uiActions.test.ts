import { describe, expect, it } from 'vitest';
import { questionTextOf, toAnswer, withoutHeading } from './a2uiActions';

const content = { surfaceId: 'q1', interactionId: 'q1', text: 'Sign it off?', messages: [] };

describe('the plain text of a surface', () => {
  it('is found by its question', () => {
    expect(questionTextOf('powersharp:a2ui', content)).toEqual({ interactionId: 'q1', text: 'Sign it off?' });
  });

  it.each([
    ['another activity', 'example:chart', content],
    ['a report', 'powersharp:a2ui', { ...content, interactionId: null }],
    ['no text', 'powersharp:a2ui', { ...content, text: 7 }],
    ['no object', 'powersharp:a2ui', [content]],
    ['nothing', 'powersharp:a2ui', undefined],
  ])('is not there for %s', (_, type, value) => {
    expect(questionTextOf(type, value)).toBeNull();
  });

  it.each([
    ['Sign it?\n\nBefore Friday.\n\n- Ada\n- Grace', 'Before Friday.', '- Ada\n- Grace'],
    ['Sign it?\n\n- Ada', null, '- Ada'],
    ['Sign it?\n\nBefore Friday.', 'Before Friday.', ''],
    ['Sign it?', '', ''],
    ['Sign it? Now.\n\n- Ada', null, 'Sign it? Now.\n\n- Ada'],
    ['', 'Before Friday.', ''],
  ])('does not repeat the title and the message: %j', (text, message, rest) => {
    expect(withoutHeading(text, 'Sign it?', message)).toBe(rest);
  });
});

describe('an action of a surface', () => {
  const action = (changes: object = {}, version = '1.0') => ({
    version,
    action: {
      name: 'powersharp.resolve',
      surfaceId: 'q1',
      sourceComponentId: 'approveButton',
      timestamp: '2026-12-24T10:00:00Z',
      context: { interactionId: 'q1', response: { approved: true } },
      ...changes,
    },
  });

  it('is an answer with the values of its context', () => {
    expect(toAnswer(action(), 'q1')).toEqual({ interruptId: 'q1', status: 'resolved', payload: { approved: true } });
    expect(toAnswer(action({ context: { interactionId: 'q1', response: null } }), 'q1')).toEqual({ interruptId: 'q1', status: 'resolved', payload: null });
  });

  it('can cancel the question', () => {
    expect(toAnswer(action({ name: 'powersharp.cancel', context: { interactionId: 'q1' } }), 'q1')).toEqual({ interruptId: 'q1', status: 'cancelled' });
  });

  it.each<[string, unknown]>([
    ['another name', action({ name: 'open_url' })],
    ['another surface', action({ surfaceId: 'q2' })],
    ['the question of another surface', action({ context: { interactionId: 'q2', response: { approved: true } } })],
    ['no answer', action({ context: { interactionId: 'q1' } })],
    ['no context', action({ context: undefined })],
    ['another version', action({}, '0.9')],
    ['no action', { version: '1.0', error: {} }],
    ['a list', [action()]],
    ['nothing', null],
  ])('says nothing with %s', (_, message) => {
    expect(toAnswer(message, 'q1')).toBeNull();
  });
});
