import { render } from 'svelte/server';
import { describe, expect, it } from 'vitest';
import Menu from './CommandMenu.svelte?raw';
import GoesWith from '../chat/GoesWith.svelte';
import { requestOf, type Command } from './commandRequests.v1';

// The words are part of the contract with the evaluations: another text is another version in a new file.
const PROPOSAL =
  'so that nothing changes yet. Then write every WHAT into your answer, each with the ref of its WHERE, and ask me with ask_user whether the deck gets them. ' +
  'When I agree, write exactly what you showed me with one call of apply_operations, so that I can undo it in one step. When I do not agree, change nothing.';
const proposal = (what: string, where: string) => PROPOSAL.replace('WHAT', what).replace('WHERE', where);

const REQUESTS: [name: string, command: Command, request: string][] = [
  [
    'a deck from words',
    { id: 'generate', topic: 'The second shop, for the board', hasFiles: false },
    'Make this deck with generate_presentation. I look at the outline before anything is built.\n\nWhat I want:\nThe second shop, for the board',
  ],
  [
    'a deck from sources',
    { id: 'generate', topic: 'The second shop', hasFiles: true },
    'Make this deck with generate_presentation from the attached files. Give it every attached file as a source. I look at the outline before anything is built.\n\nWhat I want:\nThe second shop',
  ],
  [
    'alternative texts',
    { id: 'altText' },
    `Write alternative texts for the pictures, charts and drawings of this deck that have none. First call generate_alt_text with dryRun set to true, ${proposal('text', 'element')}`,
  ],
  ['notes', { id: 'notes', overwrite: false }, `Write speaker notes for the slides of this deck that have none. First call generate_notes with dryRun set to true, ${proposal('note', 'slide')}`],
  [
    'notes over the ones that are there',
    { id: 'notes', overwrite: true },
    `Write new speaker notes for every slide of this deck, also for the slides that have notes. First call generate_notes with dryRun and overwrite set to true, ${proposal('note', 'slide')}`,
  ],
  [
    'a translation',
    { id: 'translate', language: 'de-DE' },
    'Translate this deck into de-DE with translate_presentation, its speaker notes and alternative texts too. The deck is a copy that was made for the translation, so its texts are replaced. ' +
      'Tell me what was not translated.',
  ],
  [
    'a review',
    { id: 'review' },
    'Review this deck with review_presentation and change nothing. List what it finds, the most severe first, each with the ref of its slide, and say what of it you can fix.',
  ],
  [
    'a question',
    { id: 'ask', question: 'When does it open?' },
    'Answer a question from this deck with ask_presentation and change nothing. Name the refs of the slides that the answer is from, and say so when the deck does not have it.\n\nThe question:\nWhen does it open?',
  ],
];

describe('the commands', () => {
  it.each(REQUESTS)('ask for %s with the words of version 1', (_, command, request) => {
    expect(requestOf(command)).toBe(request);
  });

  it('are native controls in a form, so that keys work without code of the app', () => {
    // The end-to-end tests press the keys, in three browsers.
    expect(Menu).toMatch(/<form[\s\S]*onsubmit=/);
    expect(Menu).toContain('<button type="submit"');
    expect(Menu).not.toMatch(/tabindex|role="button"|onkeydown/);
  });
});

describe('what goes with a command', () => {
  const view = { slide: { ref: 'slide:257', index: 2 }, tellsSlide: true, selection: ['slide:257/shape:2'] };
  const chat = { attachments: [{ id: 'f1', name: '<b>report</b>.docx' }] };
  const shown = (props: object) => render(GoesWith, { props: { chat, view, ...props } as never }).body;

  it('is named, with the files only when they go too', () => {
    expect(shown({})).toContain('Slide 2');
    expect(shown({})).toContain('1 selected element');
    expect(shown({})).toContain('&lt;b>report&lt;/b>.docx');
    expect(shown({ files: false })).toContain('Slide 2');
    expect(shown({ files: false })).not.toContain('report');
  });

  it('is not there when nothing goes along', () => {
    expect(shown({ view: { slide: null, tellsSlide: true, selection: [] }, files: false })).not.toContain('<ul');
  });
});
