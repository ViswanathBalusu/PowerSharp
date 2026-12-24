import type { ExportFormat } from '../api/types';
import { fileName } from '../shell/words';

const NAMES: Record<string, string> = {
  pdf: 'PDF document',
  xps: 'XPS document',
  svg: 'SVG drawings',
  emf: 'EMF drawings',
  png: 'PNG pictures',
  jpeg: 'JPEG pictures',
  tiff: 'TIFF picture with all slides',
  gif: 'GIF animation',
  html: 'Web page',
  html5: 'Web page with animations',
  markdown: 'Markdown text',
  xaml: 'XAML drawings',
  frames: 'Frames of the animations',
};

/** A format in words. One that this app does not know has the name that the server gives it. */
export const formatName = (format: ExportFormat): string => `${NAMES[format.format] ?? format.format} (${extensionOf(format)})`;

/** Several files come as one archive. */
const extensionOf = (format: ExportFormat): string => (format.multiFile ? '.zip' : '.' + format.extension.replace(/^\./, ''));

export const targetOf = (title: string, format: ExportFormat): string => fileName(format.multiFile ? `${title} ${format.format}` : title, extensionOf(format));
