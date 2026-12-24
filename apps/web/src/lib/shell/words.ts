import type { SlideSummary } from '../api/types';
import { formats, t } from '../i18n/t';

/** "Slide 3: Results", or "Slide 3" when it has no title. */
export const slideName = ({ index, title = '' }: Pick<SlideSummary, 'index' | 'title'>): string => (title === '' ? t('slide.Number', { number: index }) : t('slide.titled', { number: index, title }));

export const percent = (share: number): string => new Intl.NumberFormat(formats, { style: 'percent' }).format(share);

const UNITS: [Intl.RelativeTimeFormatUnit, number][] = [
  ['day', 86_400_000],
  ['hour', 3_600_000],
  ['minute', 60_000],
];

/** "5 minutes ago", and the date after a week. */
export function since(time: string, now = Date.now()): string {
  const passed = now - Date.parse(time);
  if (passed > 7 * 86_400_000) return new Date(time).toLocaleDateString(formats, { dateStyle: 'medium' });
  const [unit, length] = UNITS.find(([, size]) => passed >= size) ?? ['second', 0];
  return length === 0 ? t('time.now') : new Intl.RelativeTimeFormat(formats, { numeric: 'auto' }).format(-Math.floor(passed / length), unit);
}

/** The whole time, such as "Dec 24, 2026, 12:05:09 PM". */
export const moment = (time: string): string => new Date(time).toLocaleString(formats, { dateStyle: 'medium', timeStyle: 'medium' });

export function bytes(size: number): string {
  if (size < 1000) return t('size.bytes', { count: size });
  if (size < 1_000_000) return t('size.kilobytes', { size: Math.round(size / 1000) });
  return t('size.megabytes', { size: new Intl.NumberFormat(formats, { minimumFractionDigits: 1, maximumFractionDigits: 1 }).format(size / 1_000_000) });
}

/** "5 s", "2 min 5 s". */
export function duration(milliseconds: number): string {
  const all = Math.max(0, Math.round(milliseconds / 1000));
  const [minutes, seconds] = [Math.floor(all / 60), all % 60];
  if (minutes === 0) return t('time.seconds', { seconds });
  return seconds === 0 ? t('time.minutes', { minutes }) : t('time.minutesSeconds', { minutes, seconds });
}

/** A title as the name of a file, without what a file system does not take. */
export function fileName(title: string, extension: string): string {
  const name = title
    .replace(/[\\/:*?"<>|\p{Cc}\p{Cf}]/gu, ' ')
    .replace(/\s+/g, ' ')
    .replace(/^[. ]+|[. ]+$/g, '')
    .slice(0, 80)
    .trimEnd();
  return `${name === '' ? t('deck.fileName') : name}.${extension.replace(/^\./, '')}`;
}
