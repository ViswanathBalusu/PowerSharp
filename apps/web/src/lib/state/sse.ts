// Server-sent events from a streaming fetch. EventSource cannot send the Authorization header (FR-AGT-363).

export interface ServerSentEvent {
  event: string;
  data: string;
  id: string | null;
}

const MAX_EVENT = 64 * 1024 * 1024;

/**
 * Reads the events of a body. Pieces may end anywhere, also within a character. Comment lines give no event; `activity` hears of every piece, so that a silent connection can
 * be told from a quiet one.
 */
export async function* readEvents(body: ReadableStream<Uint8Array>, activity?: () => void): AsyncGenerator<ServerSentEvent> {
  const reader = body.getReader();
  const decoder = new TextDecoder();
  let rest = '';
  let data: string[] = [];
  let event = '';
  let id: string | null = null;
  let size = 0;
  try {
    while (true) {
      const { done, value } = await reader.read();
      activity?.();
      rest += done ? decoder.decode() : decoder.decode(value, { stream: true });
      // A carriage return at the end may be the first half of a line end.
      const lines = rest.split(done ? /\r\n|\n|\r/ : /\r\n|\n|\r(?!$)/);
      rest = lines.pop() ?? '';
      if (size + rest.length > MAX_EVENT) throw new Error('An event of the server is too long.');
      for (const line of lines) {
        if (line === '') {
          if (data.length > 0) yield { event: event === '' ? 'message' : event, data: data.join('\n'), id };
          data = [];
          event = '';
          size = 0;
          continue;
        }
        const colon = line.indexOf(':');
        if (colon === 0) continue;
        const field = colon < 0 ? line : line.slice(0, colon);
        const text = colon < 0 ? '' : line.slice(line[colon + 1] === ' ' ? colon + 2 : colon + 1);
        if (field === 'data') {
          data.push(text);
          size += text.length;
        } else if (field === 'event') event = text;
        else if (field === 'id' && !text.includes('\0')) id = text;
      }
      if (done) return; // What has no empty line after it is not complete.
    }
  } finally {
    reader.cancel().catch(() => {});
  }
}
