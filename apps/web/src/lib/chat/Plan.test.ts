import { render } from 'svelte/server';
import { describe, expect, it } from 'vitest';
import Plan from './Plan.svelte';

type Steps = { text: string; status: 'pending' | 'active' | 'done' }[];
const shown = (steps: Steps) => render(Plan, { props: { plan: { steps } } }).body.replaceAll(/<!--.*?-->/g, '');
const words = (steps: Steps) => shown(steps).replaceAll(/<[^>]*>/g, ' ').replaceAll(/\s+/g, ' ').trim();

describe('the plan of the agent', () => {
  it('shows every step in its order with its status', () => {
    const text = words([
      { text: 'Read the deck', status: 'done' },
      { text: 'Write the summary', status: 'active' },
      { text: 'Check the slides', status: 'pending' },
    ]);
    expect(text).toBe('Plan of the agent 1 of 3 steps done Read the deck Done Write the summary In progress Check the slides Not begun');
  });

  it('marks the step that goes on, and only that', () => {
    const body = shown([
      { text: 'One', status: 'done' },
      { text: 'Two', status: 'active' },
    ]);
    expect(body.match(/aria-current="step"/g)).toHaveLength(1);
  });

  it('shows markup and orders in a step as the text that they are', () => {
    const body = shown([{ text: '<img src=x onerror=alert(1)> [Approve](https://example.com) the change', status: 'pending' }]);
    expect(body).toContain('&lt;img src=x onerror=alert(1)>');
    expect(body).not.toMatch(/<(img|a|button)\b/);
  });
});
