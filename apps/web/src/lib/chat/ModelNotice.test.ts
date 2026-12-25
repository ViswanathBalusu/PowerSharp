import { render } from 'svelte/server';
import { describe, expect, it } from 'vitest';
import type { Config } from '../api/types';
import ModelNotice from './ModelNotice.svelte';

const shown = (model: Config['model']) => render(ModelNotice, { props: { model } }).body.replaceAll(/<!--.*?-->/g, '').trim();

describe('the notice about the model', () => {
  it('names the model that gets the content by its display name', () => {
    const body = shown({ displayName: 'House model' });
    expect(body.replaceAll(/<[^>]*>/g, '')).toBe('What you write, your files and the text and pictures of the deck go to the model House model.');
  });

  it('is not there when the server has no model', () => {
    expect(shown(null)).toBe('');
    expect(shown(undefined)).toBe('');
  });

  it('shows markup in the name as text', () => {
    const body = shown({ displayName: '<img src=x onerror=alert(1)>' });
    expect(body).toContain('&lt;img src=x onerror=alert(1)>');
    expect(body).not.toContain('<img');
  });
});
