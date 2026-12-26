// A model service for tests: it speaks the chat-completions format on loopback and gives scripted answers. No key, no network, no model.
//
// It keeps nothing between two requests. Which script runs is found in the last message of the person, and how far it is in the number of
// answers that follow that message, so tests can run at the same time. Run it alone with: node tests/support/scriptedModel.ts --port 5301
import { createServer, type IncomingMessage, type Server, type ServerResponse } from 'node:http';
import type { AddressInfo } from 'node:net';
import { pathToFileURL } from 'node:url';

interface WireMessage {
  role: 'system' | 'user' | 'assistant' | 'tool';
  content?: string | { type: string; text?: string }[] | null;
}

interface Call {
  tool: string;
  arguments: unknown;
}

/** One answer of the model: text, calls of tools, or a failure of the service. */
interface Answer {
  text?: string;
  /** Milliseconds between two pieces of the text. */
  pace?: number;
  calls?: Call[];
  status?: number;
}

interface Turn {
  /** The whole message of the person, with the block of data that the host puts before the request. */
  request: string;
  /** The result of the last call, as text. */
  result: string;
  /** The results of all calls, in their order. */
  results: string[];
}

interface Script {
  asks: RegExp;
  answers: ((turn: Turn) => Answer)[];
}

const outline = {
  title: 'Q3 review',
  slides: [
    { kind: 'title', title: 'Q3 review', subtitle: 'Results and next steps' },
    {
      kind: 'bullets',
      title: 'Where we stand',
      bullets: [{ text: 'Revenue grew 12% over last year' }, { text: 'Churn is down to 2.1%' }, { text: 'Two launches moved into October' }],
    },
    {
      kind: 'chart',
      title: 'Revenue by quarter',
      chart: {
        type: 'clusteredColumn',
        categories: ['Q4', 'Q1', 'Q2', 'Q3'],
        series: [{ name: 'Revenue (M)', values: [8.1, 8.6, 9.4, 10.2] }],
      },
    },
    {
      kind: 'twoColumn',
      title: 'What worked, what did not',
      left: { heading: 'Worked', bullets: [{ text: 'Partner channel' }, { text: 'Shorter onboarding' }] },
      right: { heading: 'Did not', bullets: [{ text: 'Paid search' }, { text: 'Hiring pace' }] },
    },
    { kind: 'closing', title: 'Next steps' },
  ],
};

const selected = (turn: Turn): string => /"selection":\["([^"]+)"/.exec(turn.request)?.[1] ?? 'slide:256/shape:2';
// The data names the current slide too, so the last slide is the one with the highest number and not the one that is named last.
const lastSlide = (turn: Turn): string => `slide:${Math.max(256, ...[...turn.request.matchAll(/slide:(\d+)/g)].map((match) => Number(match[1])))}`;

const long = Array.from({ length: 120 }, (_, i) => `Sentence ${i + 1} of a long answer. `).join('');

const markdown = [
  '## What I would change',
  '',
  'The deck is **clear**, and *two* things are left:',
  '',
  '1. Say the number first on slide:257/shape:2.',
  '2. Use `Q3` everywhere.',
  '',
  'See [the guide](https://example.com/guide) and [this](javascript:alert(1)).',
  '',
  '<img src=x onerror="alert(1)"><script>alert(2)</script>',
].join('\n');

/** The texts that a dry run of a feature shows, each with its element or slide. */
function proposed(result: string, field: string): { ref: string; text: string }[] {
  const { diff = [] } = JSON.parse(result.slice(result.indexOf('{'), result.lastIndexOf('}') + 1)) as { diff?: { ref: string; after?: Record<string, unknown> }[] };
  return diff.flatMap(({ ref, after }) => (typeof after?.[field] === 'string' ? [{ ref, text: after[field] }] : []));
}

/** A feature that shows what it would write, and writes exactly that when the person agrees. */
const proposal = (asks: RegExp, tool: string, args: object, field: string, op: (ref: string, text: string) => object): Script => ({
  asks,
  answers: [
    () => ({ calls: [{ tool, arguments: { ...args, dryRun: true } }] }),
    (turn) => ({
      text: proposed(turn.result, field).map(({ ref, text }) => `- ${ref}: ${text}`).join('\n'),
      calls: [{ tool: 'ask_user', arguments: { title: 'Shall I write these texts?', options: [{ id: 'yes', label: 'Write them' }, { id: 'no', label: 'Leave the deck' }] } }],
    }),
    (turn) =>
      /"yes"/.test(turn.result)
        ? { calls: [{ tool: 'apply_operations', arguments: { ops: proposed(turn.results[0]!, field).map(({ ref, text }) => op(ref, text)) } }] }
        : { text: 'I wrote nothing.' },
    (turn) => ({ text: /PSA\d/.test(turn.result) ? 'I could not write them.' : 'The texts are in the deck.' }),
  ],
});

const altText = (ref: string, text: string) => ({ op: 'setAltText', target: ref, altText: text });
const notes = (ref: string, text: string) => ({ op: 'setNotes', slide: ref, text });

const scripts: Script[] = [
  // The commands of the app. Their words are those of the app, and each of them names its tool.
  {
    asks: /with generate_presentation/,
    answers: [
      (turn) => ({
        calls: [
          {
            tool: 'generate_presentation',
            arguments: {
              prompt: turn.request.split('What I want:\n')[1],
              ...(turn.request.includes('from the attached files') ? { sources: [{ name: 'notes', text: 'Revenue grew 12% over last year' }] } : {}),
            },
          },
        ],
      }),
      (turn) => ({ text: /PSA3901|declined/i.test(turn.result) ? 'I made nothing.' : 'The deck is made.' }),
    ],
  },
  proposal(/generate_alt_text/, 'generate_alt_text', {}, 'altText', altText),
  proposal(/generate_notes with dryRun and overwrite/, 'generate_notes', { overwrite: true }, 'notes', notes),
  proposal(/generate_notes/, 'generate_notes', {}, 'notes', notes),
  {
    asks: /with translate_presentation/,
    answers: [
      (turn) => ({ calls: [{ tool: 'translate_presentation', arguments: { language: /deck into (\S+)/.exec(turn.request)?.[1] } }] }),
      (turn) => ({ text: /PSA3901|declined/i.test(turn.result) ? 'I translated nothing.' : 'The copy is translated.' }),
    ],
  },
  {
    asks: /with review_presentation/,
    answers: [() => ({ calls: [{ tool: 'review_presentation', arguments: {} }] }), (turn) => ({ text: turn.result.includes('Say the number first') ? 'Say the number first on slide:257.' : 'I found nothing.' })],
  },
  {
    asks: /with ask_presentation/,
    answers: [
      (turn) => ({ calls: [{ tool: 'ask_presentation', arguments: { question: turn.request.split('The question:\n')[1] } }] }),
      (turn) => ({ text: turn.result.includes('Revenue grew') ? 'Revenue grew by 12 percent, says slide:257.' : 'The deck does not say.' }),
    ],
  },
  // First, because the words of the request are those of the app.
  { asks: /Fix the finding/, answers: [() => ({ text: 'I looked at the finding.' })] },
  {
    asks: /make (me )?a deck/i,
    answers: [
      () => ({ text: 'I will plan a short review with five slides.', calls: [{ tool: 'build_from_outline', arguments: { outline } }] }),
      (turn) => ({ text: /PSA3901|declined/i.test(turn.result) ? 'I built nothing. What should be different?' : 'The deck is built. It opens with the result and ends with the next steps.' }),
    ],
  },
  {
    asks: /shorter|rewrite/i,
    answers: [
      (turn) => ({
        calls: [{ tool: 'apply_operations', arguments: { ops: [{ op: 'setText', target: selected(turn), text: 'Q3 in one line' }] } }],
      }),
      () => ({ text: 'I made the text shorter.' }),
    ],
  },
  {
    asks: /delete/i,
    answers: [
      (turn) => ({
        text: 'The last slide repeats the title, so I would remove it.',
        calls: [{ tool: 'apply_operations', arguments: { ops: [{ op: 'deleteSlide', slides: [lastSlide(turn)] }] } }],
      }),
      (turn) => ({ text: /PSA3901|declined/i.test(turn.result) ? 'I left the slide where it is.' : 'The slide is gone.' }),
    ],
  },
  {
    asks: /who is it for/i,
    answers: [
      () => ({
        calls: [
          {
            tool: 'ask_user',
            arguments: { title: 'Who is the audience?', options: [{ id: 'board', label: 'The board' }, { id: 'team', label: 'The team' }] },
          },
        ],
      }),
      (turn) => ({ text: turn.result.includes('board') ? 'Then I keep it to the numbers.' : 'Then I add the details.' }),
    ],
  },
  {
    asks: /ask me/i,
    answers: [
      () => ({
        calls: [
          {
            tool: 'ask_user',
            arguments: {
              title: 'About the talk',
              message: 'I need this for the first slide.',
              fields: [
                { name: 'speaker', label: 'Speaker', type: 'string', required: true },
                { name: 'minutes', label: 'Length in minutes', type: 'integer', required: true },
                { name: 'tone', label: 'Tone', type: 'enum', values: ['Formal', 'Relaxed'] },
                { name: 'handout', label: 'Print a handout', type: 'boolean' },
              ],
            },
          },
        ],
      }),
      (turn) => ({ text: /cancelled/.test(turn.result) ? 'Then I leave it open.' : 'Thank you, I have what I need.' }),
    ],
  },
  {
    asks: /export/i,
    answers: [
      () => ({ calls: [{ tool: 'export_presentation', arguments: { format: 'markdown', output: { target: 'deck.md' } } }] }),
      (turn) => ({ text: /PSA3901|declined/i.test(turn.result) ? 'I exported nothing.' : 'The file is ready.' }),
    ],
  },
  { asks: /long answer/i, answers: [() => ({ text: long, pace: 40 })] },
  { asks: /what would you change/i, answers: [() => ({ text: markdown })] },
  { asks: /fail/i, answers: [() => ({ status: 400 })] },
];

/** What the features of PowerSharp ask the model for themselves. The first line of their instructions names the task; the answer is JSON. */
const features: { task: string; answer: (request: string) => object }[] = [
  { task: 'Task: write the alternative text', answer: () => ({ altText: 'Revenue grows in every quarter, from 8.1 to 10.2 million.', decorative: false, confidence: 0.9 }) },
  { task: 'Task: write the speaker notes', answer: () => ({ notes: 'Say what changed, and why.' }) },
  { task: 'Task: plan a new presentation', answer: () => outline },
  {
    task: 'Task: translate the text',
    answer: (request) => ({
      segments: [...request.matchAll(/^(?:<document_content>)?(\d+): (.*?)(?:<\/document_content>)?$/gm)].map(([, id, text]) => ({
        id: Number(id),
        text: text!.replace(/(<r id="\d+">)(.*?)<\/r>/g, '$1DE $2</r>'),
      })),
    }),
  },
  {
    task: 'Task: review a presentation',
    answer: () => ({ findings: [{ ref: 'slide:257', refs: [], severity: 'warning', message: 'Say the number first.', operations: [] }] }),
  },
  { task: 'Task: answer a question', answer: () => ({ found: true, statements: [{ text: 'Revenue grew by 12 percent.', refs: ['slide:257'] }] }) },
];

const textOf = (message: WireMessage): string =>
  typeof message.content === 'string' ? message.content : (message.content ?? []).map((part) => part.text ?? '').join('\n');

/** The answer that the script has for a conversation. */
export function answerTo(messages: WireMessage[]): Answer {
  const instructions = messages.filter((message) => message.role === 'system').map(textOf).join('\n');
  const feature = features.find(({ task }) => instructions.includes(task));
  if (feature !== undefined) return { text: JSON.stringify(feature.answer(messages.filter((message) => message.role === 'user').map(textOf).join('\n'))) };

  // Pictures of a tool's result come as a message of the user that begins with this sentence.
  const isPerson = (message: WireMessage) => message.role === 'user' && !textOf(message).startsWith('Pictures of the result');
  const at = messages.findLastIndex(isPerson);
  const request = at < 0 ? '' : textOf(messages[at]!);
  const asked = request.slice(request.lastIndexOf('</document_content>') + 1);
  const later = messages.slice(at + 1);
  const step = later.filter((message) => message.role === 'assistant').length;
  const results = later.filter((message) => message.role === 'tool').map(textOf);
  const result = results.at(-1) ?? '';
  const script = scripts.find((candidate) => candidate.asks.test(asked));
  return script?.answers[step]?.({ request, result, results }) ?? { text: 'I have nothing to change.' };
}

async function readBody(request: IncomingMessage): Promise<string> {
  const parts: Buffer[] = [];
  for await (const part of request) parts.push(part as Buffer);
  return Buffer.concat(parts).toString('utf8');
}

async function handle(request: IncomingMessage, response: ServerResponse): Promise<void> {
  if (request.method !== 'POST' || !request.url?.endsWith('/chat/completions')) {
    response.writeHead(404).end();
    return;
  }
  const body = JSON.parse(await readBody(request)) as { model: string; messages: WireMessage[] };
  const answer = answerTo(body.messages);
  if (answer.status !== undefined) {
    response.writeHead(answer.status, { 'content-type': 'application/json' }).end('{"error":{"message":"scripted failure"}}');
    return;
  }

  response.writeHead(200, { 'content-type': 'text/event-stream', 'cache-control': 'no-store' });
  const send = (delta: object, finish: string | null = null, usage?: object) =>
    response.write(`data: ${JSON.stringify({ id: 'scripted', model: body.model, choices: [{ index: 0, delta, finish_reason: finish }], usage })}\n\n`);
  for (const piece of answer.text?.match(/\S+\s*/g) ?? []) {
    if (response.destroyed) return;
    send({ content: piece });
    await new Promise((resolve) => setTimeout(resolve, answer.pace ?? 5));
  }
  answer.calls?.forEach((call, index) =>
    send({ tool_calls: [{ index, id: `call_${body.messages.length}_${index}`, function: { name: call.tool, arguments: JSON.stringify(call.arguments) } }] }),
  );
  send({}, answer.calls === undefined ? 'stop' : 'tool_calls', { prompt_tokens: 1200, completion_tokens: 80, total_tokens: 1280 });
  response.end('data: [DONE]\n\n');
}

/** Starts the service on loopback; port 0 takes a free one. */
export async function startScriptedModel(port = 0): Promise<{ url: string; server: Server; close(): Promise<void> }> {
  const server = createServer((request, response) => {
    handle(request, response).catch(() => response.destroy());
  });
  await new Promise<void>((resolve, reject) => server.once('error', reject).listen(port, '127.0.0.1', resolve));
  return {
    url: `http://127.0.0.1:${(server.address() as AddressInfo).port}/v1`,
    server,
    close: () =>
      new Promise((resolve) => {
        server.close(() => resolve());
        server.closeAllConnections();
      }),
  };
}

if (process.argv[1] !== undefined && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const at = process.argv.indexOf('--port');
  const model = await startScriptedModel(at < 0 ? 0 : Number(process.argv[at + 1]));
  console.log(`The scripted model listens on ${model.url}`);
}
