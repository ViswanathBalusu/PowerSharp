import type { ExportFormat } from '../api/types';
import { t, type MessageKey } from '../i18n/t';
import { fileName } from '../shell/words';

const NAMES: Record<string, MessageKey> = {
  pdf: 'format.pdf',
  xps: 'format.xps',
  svg: 'format.svg',
  emf: 'format.emf',
  png: 'format.png',
  jpeg: 'format.jpeg',
  tiff: 'format.tiff',
  gif: 'format.gif',
  html: 'format.html',
  html5: 'format.html5',
  markdown: 'format.markdown',
  xaml: 'format.xaml',
  frames: 'format.frames',
};

/** A format in words. One that this app does not know has the name that the server gives it. */
export const formatName = (format: ExportFormat): string => {
  const name = NAMES[format.format];
  return t('format.name', { name: name === undefined ? format.format : t(name), extension: extensionOf(format) });
};

/** Several files come as one archive. */
const extensionOf = (format: ExportFormat): string => (format.multiFile ? '.zip' : '.' + format.extension.replace(/^\./, ''));

export const targetOf = (title: string, format: ExportFormat): string => fileName(format.multiFile ? `${title} ${format.format}` : title, extensionOf(format));
