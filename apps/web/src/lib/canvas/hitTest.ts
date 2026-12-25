import type { Size } from '../api/client';
import type { HitMapEntry, Ref } from '../api/types';
import { t, type MessageKey, type Messages } from '../i18n/t';

export interface Point {
  x: number;
  y: number;
}

/** The pixel of the picture under a pointer. */
export function toImagePoint(pointer: Point, displayed: Size, image: Size): Point {
  return { x: (pointer.x * image.width) / displayed.width, y: (pointer.y * image.height) / displayed.height };
}

/** The entries under a point, the topmost first. The server lists them from back to front. */
export function entriesAt(entries: readonly HitMapEntry[], point: Point): HitMapEntry[] {
  return entries
    .filter(({ bounds: b }) => point.x >= b.x && point.x < b.x + b.width && point.y >= b.y && point.y < b.y + b.height)
    .reverse();
}

/** The most pixels on the screen between two clicks at one point. */
const SAME_POINT = 4;

/** Remembers the last click, so that another one at the same point takes the entry below (FR-AGT-405). */
export class HitCycle {
  private last: { at: Point; ref: Ref } | null = null;

  /** @param at The place on the screen, which stays the same for pictures of different sizes. */
  pick(entries: readonly HitMapEntry[], at: Point, displayed: Size, image: Size): HitMapEntry | null {
    const under = entriesAt(entries, toImagePoint(at, displayed, image));
    const last = this.last;
    const isSame = last !== null && Math.hypot(at.x - last.at.x, at.y - last.at.y) <= SAME_POINT;
    const before = isSame ? under.findIndex((entry) => entry.ref === last.ref) : -1;
    const hit = under[(before + 1) % Math.max(1, under.length)] ?? null;
    this.last = hit === null ? null : { at: isSame ? last.at : at, ref: hit.ref };
    return hit;
  }

  reset(): void {
    this.last = null;
  }
}

const KINDS: Record<string, MessageKey> = {
  autoShape: 'element.autoShape',
  textBox: 'element.textBox',
  group: 'element.group',
  connector: 'element.connector',
  picture: 'element.picture',
  audio: 'element.audio',
  video: 'element.video',
  table: 'element.table',
  chart: 'element.chart',
  smartArt: 'element.smartArt',
  oleObject: 'element.oleObject',
};

/** Names for the elements of a slide: the kind, and a number when there are several of it. The deck viewer has the words of its host. */
export function nameEntries(entries: readonly HitMapEntry[], words: Messages['t'] = t): Map<Ref, string> {
  const kindOf = (entry: HitMapEntry) => words(KINDS[entry.kind] ?? 'element.other');
  const names = new Map<Ref, string>();
  for (const kind of new Set(entries.map(kindOf))) {
    const group = entries.filter((entry) => kindOf(entry) === kind);
    group.forEach((entry, i) => names.set(entry.ref, group.length === 1 ? kind : words('element.numbered', { kind, number: i + 1 })));
  }
  return names;
}
