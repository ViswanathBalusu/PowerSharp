import type { Change, Snapshot } from '../api/types';
import { capital, list, t, type MessageKey } from '../i18n/t';

const KINDS: Record<string, MessageKey> = {
  slidesAdded: 'change.slidesAdded',
  slidesDeleted: 'change.slidesDeleted',
  slidesMoved: 'change.slidesMoved',
  slidesHidden: 'change.slidesHidden',
  text: 'change.text',
  notes: 'change.notes',
  altText: 'change.altText',
  arrangement: 'change.arrangement',
  elementsAdded: 'change.elementsAdded',
  elementsDeleted: 'change.elementsDeleted',
  tables: 'change.tables',
  charts: 'change.charts',
  formatting: 'change.formatting',
  design: 'change.design',
  animation: 'change.animation',
  comments: 'change.comments',
  settings: 'change.settings',
};

/** What a change did, in the language of the app: "Changed text, moved slides". A kind that this app does not know is a change of the deck. */
export function changeName(change: Pick<Change, 'kinds' | 'snapshot'>): string {
  if (typeof change.snapshot === 'number') return t('change.restored', { number: change.snapshot });
  const words = change.kinds.map((kind) => t(KINDS[kind] ?? 'change.other'));
  return capital(list([...new Set(words.length === 0 ? [t('change.other')] : words)]));
}

export const originName = ({ origin }: Pick<Change, 'origin'>): string => t(({ user: 'origin.user', agent: 'origin.agent', system: 'origin.system' } as const)[origin.kind]);

/** What a snapshot is called: its name, or why it was made. */
export const snapshotName = ({ name, number }: Pick<Snapshot, 'name' | 'number'>): string => (typeof name === 'string' && name !== '' ? name : t('snapshot.run', { number }));
