import { render } from 'svelte/server';
import { describe, expect, it } from 'vitest';
import A2uiFallback from './A2uiFallback.svelte';
import card from './InteractionCard.svelte?raw';

const shown = (responseSchema: unknown, text = '') => render(A2uiFallback, { props: { text, responseSchema, disabled: false, onrespond: () => undefined } }).body;

describe('a question of an unknown kind', () => {
  it('has a form when its answer is a few plain values', () => {
    const body = shown({ type: 'object', properties: { place: { type: 'string', title: 'Where?' } }, required: ['place'], additionalProperties: false });
    expect(body).toContain('does not know this kind of question');
    expect(body).toContain('Where?');
    expect(body).toMatch(/<input\b/);
  });

  it('shows the plain text of its surface as text, and nothing in its place when there is none', () => {
    const schema = { type: 'object', properties: {} };
    expect(shown(schema, 'Two people\n<b>sign</b>')).toMatch(/data-testid="surface-text"[^>]*>Two people\n&lt;b>sign&lt;\/b>/);
    expect(shown(schema)).not.toContain('surface-text');
  });

  it('says that there is no form when its answer is more than that', () => {
    const body = shown({ type: 'object', properties: { picks: { type: 'array', items: { type: 'object' } } } });
    expect(body).toContain('This app has no form for the question.');
    expect(body).not.toMatch(/<(input|form)\b/);
  });

  it('is the last choice: each known kind has its own branch before it', () => {
    const fallback = card.indexOf('<A2uiFallback');
    expect(fallback).toBeGreaterThan(0);
    for (const kind of ['approval', 'outlineReview', 'choice']) {
      const at = card.indexOf(`payload.type === '${kind}'`);
      expect(at).toBeGreaterThan(0);
      expect(at).toBeLessThan(fallback);
    }
    expect(card).toContain("{:else if payload.type !== 'input'}");
  });
});
