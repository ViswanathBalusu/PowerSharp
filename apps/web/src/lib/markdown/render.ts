// Makes the elements for a text of the agent (FR-AGT-412). Every element comes from createElement with a name that is written in this file, and every piece of text goes into
// a text node, so nothing in a text can become an element, an attribute or a script.
import { parseMarkdown, type Block, type Inline } from './parse';

export interface RenderOptions {
  document: Document;
  /** What the control for an element of the deck is called, or null when the deck has no such slide. */
  refLabel(ref: string): string | null;
  onRef(ref: string): void;
}

export function renderMarkdown(source: string, options: RenderOptions): DocumentFragment {
  const { document } = options;

  function element(name: string, children: Node[] = []): HTMLElement {
    const node = document.createElement(name);
    node.append(...children);
    return node;
  }

  const inlines = (nodes: Inline[]): Node[] => nodes.map(inline);

  function inline(node: Inline): Node {
    switch (node.type) {
      case 'text':
        return document.createTextNode(node.text);
      case 'code':
        return element('code', [document.createTextNode(node.text)]);
      case 'break':
        return element('br');
      case 'strong':
      case 'em':
      case 'del':
        return element(node.type, inlines(node.children));
      case 'link': {
        const link = element('a', inlines(node.children)) as HTMLAnchorElement;
        link.href = node.href;
        link.target = '_blank';
        link.rel = 'noopener noreferrer';
        return link;
      }
      case 'ref': {
        const label = options.refLabel(node.ref);
        if (label === null) return document.createTextNode(node.ref);
        const button = element('button', [document.createTextNode(label)]) as HTMLButtonElement;
        button.type = 'button';
        button.className = 'ref';
        button.value = node.ref;
        button.addEventListener('click', () => options.onRef(node.ref));
        return button;
      }
    }
  }

  function block(node: Block): Node {
    switch (node.type) {
      case 'heading':
        // The chat stands below a heading of the page, so the highest of a text is one of the third level.
        return element('h' + Math.min(6, node.level - top + 3), inlines(node.children));
      case 'paragraph':
        return element('p', inlines(node.children));
      case 'quote':
        return element('blockquote', node.children.map(block));
      case 'code': {
        const code = element('pre', [element('code', [document.createTextNode(node.text)])]);
        code.tabIndex = 0; // It scrolls, so the keyboard has to reach it.
        return code;
      }
      case 'rule':
        return element('hr');
      case 'list': {
        const list = element(node.start === null ? 'ul' : 'ol', node.items.map((item) => element('li', item.length === 1 && item[0]?.type === 'paragraph' ? inlines(item[0].children) : item.map(block))));
        if (node.start !== null && node.start !== 1) (list as HTMLOListElement).start = node.start;
        return list;
      }
      case 'table': {
        const row = (cells: Inline[][], name: string) => element('tr', cells.map((cell) => element(name, inlines(cell))));
        const table = element('table', [element('thead', [row(node.head, 'th')]), element('tbody', node.rows.map((cells) => row(cells, 'td')))]);
        const scroller = element('div', [table]);
        scroller.className = 'table';
        scroller.tabIndex = 0;
        return scroller;
      }
    }
  }

  const blocks = parseMarkdown(source);
  const top = Math.min(6, ...blocks.map((node) => (node.type === 'heading' ? node.level : 6)));
  const fragment = document.createDocumentFragment();
  fragment.append(...blocks.map(block));
  return fragment;
}
