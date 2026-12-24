import { describe, expect, it } from 'vitest';
import { Announcer, PAUSE } from './announcer.svelte';

function setUp() {
  const due: (() => void)[] = [];
  const said: string[] = [];
  const announcer = new Announcer({ set: (callback, delay) => (expect(delay).toBe(PAUSE), due.push(callback)), clear: () => {} });
  const note = () => {
    if (announcer.text !== (said.at(-1) ?? '')) said.push(announcer.text);
  };
  return {
    announcer,
    said,
    say: (text: string) => (announcer.say(text), note()),
    pause: () => (due.shift()?.(), note()),
    isWaiting: () => due.length > 0,
  };
}

describe('Announcer', () => {
  it('gives a long answer in a few updates of whole sentences and loses nothing', () => {
    const test = setUp();
    const words = Array.from({ length: 120 }, (_, i) => `Sentence ${i} has some words. `).join('').match(/\S+\s*/g)!;
    words.forEach((word, i) => {
      test.announcer.stream(word);
      if (i % 100 === 99) test.pause();
    });
    while (test.isWaiting()) test.pause();
    expect(test.said.length).toBeLessThanOrEqual(8);
    for (const text of test.said) expect(text).toMatch(/^Sentence.*\.$/s);
    expect(test.said.join(' ')).toBe(words.join('').trim());
  });

  it('says a status at once, and one that follows closely after a pause', () => {
    const test = setUp();
    test.say('The agent is working.');
    test.say('One.');
    test.say('Two.');
    expect(test.said).toEqual(['The agent is working.']);
    test.pause();
    expect(test.said.at(-1)).toBe('One. Two.');
  });

  it('says a text without an end after one more pause', () => {
    const test = setUp();
    test.announcer.stream('no end');
    test.pause();
    expect(test.said).toEqual([]);
    test.pause();
    expect(test.said).toEqual(['no end']);
  });
});
