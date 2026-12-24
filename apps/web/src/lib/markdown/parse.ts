// Reads the subset of CommonMark that models write: headings, paragraphs, lists, quotes, code, rules, simple tables, emphasis and links. Raw HTML is no HTML here: it is
// text like any other. The result is a tree of plain objects; render.ts makes the elements.

export type Inline =
  | { type: 'text'; text: string }
  | { type: 'code'; text: string }
  | { type: 'strong' | 'em' | 'del'; children: Inline[] }
  | { type: 'link'; href: string; children: Inline[] }
  | { type: 'ref'; ref: string }
  | { type: 'break' };

export type Block =
  | { type: 'heading'; level: number; children: Inline[] }
  | { type: 'paragraph'; children: Inline[] }
  | { type: 'list'; start: number | null; items: Block[][] }
  | { type: 'quote'; children: Block[] }
  | { type: 'code'; text: string }
  | { type: 'table'; head: Inline[][]; rows: Inline[][][] }
  | { type: 'rule' };

/** Deeper lists, quotes and emphasis are shown flat, so that no text can exhaust the stack. */
const MAX_DEPTH = 8;
/** Longer texts are cut. The server has a limit of its own. */
const MAX_LENGTH = 200_000;

/** The address of a link that may be opened, or null (FR-AGT-412). */
export function safeHref(address: string): string | null {
  // Browsers drop control characters and spaces before they read the scheme.
  // eslint-disable-next-line no-control-regex -- That is the point.
  if (/[\u0000-\u0020\u007f-\u009f\\]/.test(address)) return null;
  if (!/^(https:\/\/|mailto:)/i.test(address) || !URL.canParse(address)) return null;
  const url = new URL(address);
  if (url.protocol === 'mailto:') return url.href;
  // A name before the host makes an address look like that of somebody else.
  return url.protocol === 'https:' && url.username === '' && url.password === '' ? url.href : null;
}

// Only slides and what is on them: the app shows nothing else.
const REF = /^slide:\d+(?:\/(?:shape:\d+|text|para:\d+|run:\d+|cell:r\d+c\d+))*/;
const SPECIAL = /[\\`*_~[<\nsh]/g;
const isWord = (c: string | undefined): boolean => c !== undefined && /[\p{L}\p{N}]/u.test(c);
const isSpace = (c: string | undefined): boolean => c === undefined || /\s/.test(c);

export function parseInline(source: string, depth = 0): Inline[] {
  const nodes: Inline[] = [];
  let text = '';
  const flush = () => {
    if (text !== '') nodes.push({ type: 'text', text });
    text = '';
  };
  const push = (node: Inline) => {
    flush();
    nodes.push(node);
  };
  // Where no closing mark was found, none is further on either: this keeps long broken texts linear.
  const without = new Set<string>();
  const unclosed = new Set<string>();
  const find = (mark: string, from: number): number => {
    if (without.has(mark)) return -1;
    const at = source.indexOf(mark, from);
    if (at < 0) without.add(mark);
    return at;
  };

  let i = 0;
  while (i < source.length) {
    SPECIAL.lastIndex = i;
    const next = SPECIAL.exec(source)?.index ?? source.length;
    text += source.slice(i, next);
    i = next;
    if (i >= source.length) break;
    const c = source[i]!;
    const before = source[i - 1];

    if (c === '\\' && /[!-/:-@[-`{-~]/.test(source[i + 1] ?? '')) {
      text += source[i + 1]!;
      i += 2;
      continue;
    }
    if (c === '\n') {
      // By hand: a regular expression that looks for spaces at the end takes quadratic time on a text of many spaces.
      let end = text.length;
      while (text[end - 1] === ' ') end--;
      const isHard = end <= text.length - 2 || (end === text.length && text[end - 1] === '\\');
      text = text.slice(0, end === text.length && isHard ? end - 1 : end);
      if (isHard) push({ type: 'break' });
      else text += ' ';
      i++;
      continue;
    }
    if (c === '`') {
      const fence = /^`+/.exec(source.slice(i, i + 32))![0];
      const end = find(fence, i + fence.length);
      if (end >= 0) {
        const code = source.slice(i + fence.length, end).replaceAll('\n', ' ');
        const isRef = REF.exec(code)?.[0] === code;
        push(isRef ? { type: 'ref', ref: code } : { type: 'code', text: /^ .*\S.* $/.test(code) ? code.slice(1, -1) : code });
        i = end + fence.length;
      } else {
        text += fence;
        i += fence.length;
      }
      continue;
    }
    if ((c === '*' || c === '_' || c === '~') && depth < MAX_DEPTH) {
      const mark = source.startsWith(c + c, i) ? c + c : c;
      const inner = i + mark.length;
      const opens = mark !== '~' && !isSpace(source[inner]) && !(c === '_' && isWord(before));
      let end = opens && !unclosed.has(mark) ? find(mark, inner + 1) : -1;
      const isSearched = end >= 0;
      while (end >= 0 && (isSpace(source[end - 1]) || (mark.length === 1 && source[end + 1] === c && source[end - 1] !== c) || (c === '_' && isWord(source[end + mark.length])))) {
        end = source.indexOf(mark, end + (source[end + 1] === c ? 2 : 1));
      }
      // Whether a mark can close does not depend on the one that opens, so nothing further on closes either.
      if (isSearched && end < 0) unclosed.add(mark);
      if (end > inner) {
        push({ type: mark === '~~' ? 'del' : mark.length === 2 ? 'strong' : 'em', children: parseInline(source.slice(inner, end), depth + 1) });
        i = end + mark.length;
      } else {
        text += mark;
        i += mark.length;
      }
      continue;
    }
    if (c === '[' && depth < MAX_DEPTH) {
      const link = /^\[((?:[^\][\\]|\\.){1,1000})\]\(\s*<?([^\s<>()]*(?:\([^\s<>()]*\)[^\s<>()]*)*)>?(?:\s+"[^"]*")?\s*\)/.exec(source.slice(i, i + 4000));
      if (link !== null) {
        const children = parseInline(link[1]!, depth + 1);
        const href = safeHref(link[2]!);
        // A link that may not be opened stays as its text.
        if (href === null) children.forEach(push);
        else push({ type: 'link', href, children: children.filter((child) => child.type !== 'link') });
        i += link[0].length;
        continue;
      }
    }
    if (c === '<' || (c === 'h' && (before === undefined || /[\s(*_"']/.test(before)))) {
      const address = (c === '<' ? /^<([^\s<>]{1,2000})>/ : /^(https:\/\/[^\s<>"'`]{1,2000}[^\s<>"'`.,;:!?)\]*_~])/).exec(source.slice(i, i + 2010));
      const href = address === null ? null : safeHref(address[1]!);
      if (href !== null) {
        push({ type: 'link', href, children: [{ type: 'text', text: address![1]!.replace(/^mailto:/i, '') }] });
        i += address![0].length;
        continue;
      }
    }
    if (!isWord(before) && before !== '/' && before !== ':') {
      const ref = REF.exec(source.slice(i, i + 200))?.[0];
      if (ref !== undefined && !isWord(source[i + ref.length])) {
        push({ type: 'ref', ref });
        i += ref.length;
        continue;
      }
    }
    text += c;
    i++;
  }
  flush();
  return nodes;
}

const FENCE = /^ {0,3}(`{3,}|~{3,})/;
const HEADING = /^ {0,3}(#{1,6})(?:[ \t]+|$)(.*?)(?:[ \t]+#+)?[ \t]*$/;
const RULE = /^ {0,3}([-*_])(?:[ \t]*\1){2,}[ \t]*$/;
const ITEM = /^( {0,3})([-*+]|\d{1,9}[.)])( +|$)(.*)$/;
const QUOTE = /^ {0,3}> ?/;
const DELIMITERS = /^ {0,3}\|?[ \t]*:?-+:?[ \t]*(?:\|[ \t]*:?-+:?[ \t]*)*\|?[ \t]*$/;

const cellsOf = (line: string): Inline[][] =>
  line
    .trim()
    .replace(/^\||(?<!\\)\|$/g, '')
    .split(/(?<!\\)\|/)
    .map((cell) => parseInline(cell.trim().replaceAll('\\|', '|')));

function parseBlocks(lines: string[], depth: number): Block[] {
  const blocks: Block[] = [];
  let paragraph: string[] = [];
  const flush = () => {
    if (paragraph.length > 0) blocks.push({ type: 'paragraph', children: parseInline(paragraph.join('\n').trim()) });
    paragraph = [];
  };

  for (let i = 0; i < lines.length; i++) {
    const line = lines[i]!;
    if (line.trim() === '') {
      flush();
      continue;
    }
    const fence = FENCE.exec(line)?.[1];
    if (fence !== undefined) {
      flush();
      const isEnd = (item: string) => {
        const text = item.trim();
        return text.length >= fence.length && text === fence[0]!.repeat(text.length);
      };
      // While a text still streams in, the end is missing: then the rest is code.
      let end = i + 1;
      while (end < lines.length && !isEnd(lines[end]!)) end++;
      blocks.push({ type: 'code', text: lines.slice(i + 1, end).join('\n') });
      i = end;
      continue;
    }
    const heading = HEADING.exec(line);
    if (heading !== null) {
      flush();
      blocks.push({ type: 'heading', level: heading[1]!.length, children: parseInline(heading[2]!) });
      continue;
    }
    if (RULE.test(line)) {
      flush();
      blocks.push({ type: 'rule' });
      continue;
    }
    if (depth < MAX_DEPTH && QUOTE.test(line)) {
      flush();
      const inner: string[] = [];
      for (; i < lines.length && lines[i]!.trim() !== '' && (QUOTE.test(lines[i]!) || inner.length > 0); i++) inner.push(lines[i]!.replace(QUOTE, ''));
      i--;
      blocks.push({ type: 'quote', children: parseBlocks(inner, depth + 1) });
      continue;
    }
    const item = depth < MAX_DEPTH ? ITEM.exec(line) : null;
    if (item !== null && (paragraph.length === 0 || (item[4] !== '' && (!/\d/.test(item[2]!) || /^1[.)]$/.test(item[2]!))))) {
      flush();
      const isOrdered = /\d/.test(item[2]!);
      const mark = item[2]!.at(-1);
      const items: Block[][] = [];
      let current: string[] | null = null;
      let indent = 0;
      for (; i < lines.length; i++) {
        const at = lines[i]!;
        const start = ITEM.exec(at);
        const spaces = /^ */.exec(at)![0].length;
        if (current !== null && spaces >= indent && at.trim() !== '') current.push(at.slice(indent));
        else if (start !== null && start[2]!.at(-1) === mark && !RULE.test(at)) {
          if (current !== null) items.push(parseBlocks(current, depth + 1));
          current = [start[4]!];
          indent = start[1]!.length + start[2]!.length + Math.min(4, Math.max(1, start[3]!.length));
        } else if (at.trim() === '') {
          const following = lines[i + 1];
          if (following === undefined || (/^ */.exec(following)![0].length < indent && ITEM.exec(following)?.[2]?.at(-1) !== mark)) break;
          current?.push('');
        } else if (current?.at(-1) !== '' && !FENCE.test(at) && !HEADING.test(at) && !QUOTE.test(at) && start === null && !RULE.test(at)) current?.push(at.trimStart());
        else break;
      }
      i--;
      if (current !== null) items.push(parseBlocks(current, depth + 1));
      blocks.push({ type: 'list', start: isOrdered ? Number.parseInt(item[2]!, 10) : null, items });
      continue;
    }
    if (paragraph.length === 0 && line.includes('|') && DELIMITERS.test(lines[i + 1] ?? '')) {
      const head = cellsOf(line);
      if (cellsOf(lines[i + 1]!).length === head.length) {
        const rows: Inline[][][] = [];
        for (i += 2; i < lines.length && lines[i]!.trim() !== '' && lines[i]!.includes('|'); i++) {
          const cells = cellsOf(lines[i]!);
          rows.push(head.map((_, column) => cells[column] ?? []));
        }
        i--;
        blocks.push({ type: 'table', head, rows });
        continue;
      }
    }
    paragraph.push(line);
  }
  flush();
  return blocks;
}

export function parseMarkdown(source: string): Block[] {
  const text = source.length > MAX_LENGTH ? source.slice(0, MAX_LENGTH) + '…' : source;
  return parseBlocks(text.replaceAll('\0', '\ufffd').replace(/\r\n?/g, '\n').replaceAll('\t', '    ').split('\n'), 0);
}

const inlineText = (nodes: Inline[]): string =>
  nodes
    .map((node) => {
      switch (node.type) {
        case 'text':
        case 'code':
          return node.text;
        case 'break':
          return ' ';
        case 'ref':
          return node.ref;
        default:
          return inlineText(node.children);
      }
    })
    .join('');

/** The text without its marks, for screen readers. */
export function toPlainText(source: string): string {
  const of = (block: Block): string => {
    switch (block.type) {
      case 'heading':
      case 'paragraph':
        return inlineText(block.children);
      case 'code':
        return block.text;
      case 'quote':
        return block.children.map(of).join('\n');
      case 'list':
        return block.items.map((item) => item.map(of).join('\n')).join('\n');
      case 'table':
        return [block.head, ...block.rows].map((row) => row.map(inlineText).join(', ')).join('\n');
      case 'rule':
        return '';
    }
  };
  return parseMarkdown(source).map(of).filter((text) => text !== '').join('\n');
}
