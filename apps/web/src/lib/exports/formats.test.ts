import { describe, expect, it } from 'vitest';
import { formatName, targetOf } from './formats';

const format = (name: string, extension: string, multiFile = false) => ({ format: name, mediaType: 'x/y', extension, available: true, multiFile });

describe('formats', () => {
  it('have a name and a file name', () => {
    expect([formatName(format('pdf', '.pdf')), targetOf('Q3: plan', format('pdf', '.pdf'))]).toEqual(['PDF document (.pdf)', 'Q3 plan.pdf']);
    expect([formatName(format('png', 'png', true)), targetOf('Q3', format('png', 'png', true))]).toEqual(['PNG pictures (.zip)', 'Q3 png.zip']);
    expect(formatName(format('new', 'new'))).toBe('new (.new)');
  });
});
