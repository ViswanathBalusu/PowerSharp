# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
"""Makes corpus/pdf/tables/manifest.json: PDF pages with ruled tables whose cells are known, and pages without tables that look a little like them (T31.18.05, TR-IMP-009).

  python3 make-pdf-table-corpus.py OUT.json

The tables are written here as rows of cells, which are the annotations. LibreOffice (SOFFICE, or soffice on the path) lays them out in Writer, Calc and Impress and exports the pages without
tags, so that a reader has only the lines to go by. The files are in the manifest in base64.
"""

import base64
import html
import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

SOFFICE = os.environ.get('SOFFICE', 'soffice')
OPTIONS = '{"UseTaggedPDF":{"type":"boolean","value":"false"},"ExportBookmarks":{"type":"boolean","value":"false"}}'


def cell(text, columns=1, rows=1, style=''):
    return {'text': text, 'columnSpan': columns, 'rowSpan': rows, 'style': style}


def rows(*texts, style=None):
    """Rows of plain cells; style gives the style of a cell from its row and column."""
    return [[cell(text, style=style(r, c) if style else '') for c, text in enumerate(row.split('|'))] for r, row in enumerate(texts)]


def annotate(table):
    """Places the cells of a table on its grid."""
    taken, result = set(), []
    for r, row in enumerate(table):
        c = 0
        for item in row:
            while (r, c) in taken:
                c += 1
            taken |= {(r + i, c + k) for i in range(item['rowSpan']) for k in range(item['columnSpan'])}
            result.append({'row': r, 'column': c, 'rowSpan': item['rowSpan'], 'columnSpan': item['columnSpan'], 'text': ' '.join(item['text'].split())})
            c += item['columnSpan']
    return result


def markup(table, attributes='border="1" cellspacing="0" cellpadding="4"', style='border-collapse:collapse'):
    text = '<table %s style="%s">' % (attributes, style)
    for row in table:
        text += '<tr>' + ''.join('<td colspan="%d" rowspan="%d" style="%s">%s</td>' % (item['columnSpan'], item['rowSpan'], item['style'], html.escape(item['text']) or '<br>') for item in row) + '</tr>'
    return text + '</table>'


def page(*blocks):
    return '<!DOCTYPE html><html><head><meta charset="utf-8"><title>Test</title></head><body>' + ''.join(blocks) + '</body></html>'


BORDER = 'border:1px solid #000000;'
SIMPLE = rows('Fruit|Count|Unit', 'Apples|12|kg', 'Pears|5|kg', 'Nuts|120|g')
HEADER = rows('Quarter|North|South|West', 'First|102|97|88', 'Second|110|95|91', 'Third|120|99|90', 'Fourth|131|104|93',
              style=lambda r, c: BORDER + ('background-color:#1F4E79;color:#FFFFFF;font-weight:bold' if r == 0 else 'background-color:#DDEBF7' if r % 2 else ''))
MERGED = [
    [cell('Region', rows=2, style=BORDER), cell('Sales of the year', columns=3, style=BORDER)],
    [cell('Plan', style=BORDER), cell('Real', style=BORDER), cell('Change', style=BORDER)],
    [cell('Coast', style=BORDER), cell('400', style=BORDER), cell('410', style=BORDER), cell('10', style=BORDER)],
    [cell('Hills', style=BORDER), cell('300', style=BORDER), cell('Not measured', columns=2, style=BORDER)],
    [cell('Total', style=BORDER), cell('700', style=BORDER), cell('410', style=BORDER), cell('', style=BORDER)],
]
WRAPPED = [
    [cell('Step', style=BORDER), cell('What is done and why it is done in this way', style=BORDER)],
    [cell('One', style=BORDER), cell('The parts are cleaned with water and are left to dry for a night, because glue does not hold on a wet surface and would have to be taken off again the next morning.', style=BORDER)],
    [cell('Two', style=BORDER), cell('The parts are glued.', style=BORDER)],
    [cell('Three', style=BORDER), cell('The whole is painted twice. The second coat follows after four hours, or after six when it is colder than ten degrees in the room where the parts are.', style=BORDER)],
]
THICK = rows('Key|Value|Note', 'Width|20|given', 'Height|30|measured', 'Depth||unknown', style=lambda r, c: 'border:3px solid #C00000;')
DOUBLE = rows('A|B', 'alpha|beta', 'gamma|delta', style=lambda r, c: 'border:3px double #000000;')
EMPTY = rows('Name|Monday|Tuesday|Wednesday', 'Early|x||x', 'Late||x|', 'Night|||', style=lambda r, c: BORDER)
WIDE = rows(*['|'.join(('Code' if r == 0 else 'R%02d' % r) if c == 0 else ('C%d' % c if r == 0 else str((r * 37 + c * 101) % 997)) for c in range(8)) for r in range(16)], style=lambda r, c: BORDER)
SHEET = rows('Item|Price|Amount|Sum', *['Item %d|%d.50|%d|%d' % (i, 3 * i, i + 1, 3 * i * (i + 1)) for i in range(1, 13)], style=lambda r, c: BORDER)
TEXT = '<p>The table shows what was counted in the second week. The numbers are rounded, and the last column is given in the unit that the shops use.</p>'
OTHER = '<p>Nothing else was counted. The next report follows in a month.</p>'


def slide(shapes):
    """A flat OpenDocument presentation with one page."""
    names = {'office': 'office', 'style': 'style', 'text': 'text', 'table': 'table', 'draw': 'drawing', 'presentation': 'presentation'}
    spaces = ' '.join('xmlns:%s="urn:oasis:names:tc:opendocument:xmlns:%s:1.0"' % item for item in names.items())
    spaces += ' xmlns:svg="urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0" xmlns:fo="urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0"'
    return ('<?xml version="1.0" encoding="UTF-8"?><office:document ' + spaces + ' office:version="1.3" office:mimetype="application/vnd.oasis.opendocument.presentation">'
            '<office:styles/><office:automatic-styles>'
            '<style:page-layout style:name="PM"><style:page-layout-properties fo:page-width="25.4cm" fo:page-height="14.288cm" fo:margin="0cm"/></style:page-layout>'
            '<style:style style:name="box" style:family="graphic"><style:graphic-properties draw:fill="solid" draw:fill-color="#dddddd" draw:stroke="solid" svg:stroke-width="0.03cm" svg:stroke-color="#000000"/></style:style>'
            '<style:style style:name="line" style:family="graphic"><style:graphic-properties draw:stroke="solid" svg:stroke-width="0.03cm" svg:stroke-color="#888888"/></style:style>'
            '<style:style style:name="none" style:family="graphic"><style:graphic-properties draw:fill="none" draw:stroke="none"/></style:style>'
            '<style:style style:name="co" style:family="table-column"><style:table-column-properties style:column-width="5cm"/></style:style>'
            '<style:style style:name="ro" style:family="table-row"><style:table-row-properties style:row-height="1.2cm"/></style:style>'
            '<style:style style:name="ce" style:family="table-cell"><style:graphic-properties draw:fill="none"/><style:paragraph-properties fo:border="0.03cm solid #000000"/></style:style>'
            '</office:automatic-styles><office:master-styles><style:master-page style:name="M" style:page-layout-name="PM"/></office:master-styles>'
            '<office:body><office:presentation><draw:page draw:name="p" draw:master-page-name="M">' + shapes + '</draw:page></office:presentation></office:body></office:document>')


def place(x, y, width, height):
    return 'svg:x="%gcm" svg:y="%gcm" svg:width="%gcm" svg:height="%gcm"' % (x, y, width, height)


def box(x, y, width, height, text=''):
    return '<draw:rect draw:style-name="box" %s><text:p>%s</text:p></draw:rect>' % (place(x, y, width, height), html.escape(text))


def label(x, y, text):
    return '<draw:frame draw:style-name="none" %s><draw:text-box><text:p>%s</text:p></draw:text-box></draw:frame>' % (place(x, y, 4, 1), html.escape(text))


def line(x1, y1, x2, y2):
    return '<draw:line draw:style-name="line" svg:x1="%gcm" svg:y1="%gcm" svg:x2="%gcm" svg:y2="%gcm"/>' % (x1, y1, x2, y2)


def sheet(table):
    """A flat OpenDocument spreadsheet whose cells have borders."""
    names = {'office': 'office', 'style': 'style', 'text': 'text', 'table': 'table'}
    spaces = ' '.join('xmlns:%s="urn:oasis:names:tc:opendocument:xmlns:%s:1.0"' % item for item in names.items()) + ' xmlns:fo="urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0"'
    text = ('<?xml version="1.0" encoding="UTF-8"?><office:document ' + spaces + ' office:version="1.3" office:mimetype="application/vnd.oasis.opendocument.spreadsheet"><office:automatic-styles>'
            '<style:style style:name="co" style:family="table-column"><style:table-column-properties style:column-width="2.1cm"/></style:style>'
            '<style:style style:name="ce" style:family="table-cell"><style:table-cell-properties fo:border="0.5pt solid #000000"/></style:style>'
            '</office:automatic-styles><office:body><office:spreadsheet><table:table table:name="Sheet">')
    placed = {(item['row'], item['column']): item for item in annotate(table)}
    height, width = (max(item[key] + item[key + 'Span'] for item in placed.values()) for key in ('row', 'column'))
    text += '<table:table-column table:style-name="co" table:number-columns-repeated="%d"/>' % width
    for r in range(height):
        text += '<table:table-row>'
        for c in range(width):
            item = placed.get((r, c))
            spans = ' table:number-columns-spanned="%(columnSpan)d" table:number-rows-spanned="%(rowSpan)d"' % item if item and (item['columnSpan'], item['rowSpan']) != (1, 1) else ''
            name = 'table-cell' if item else 'covered-table-cell'
            text += '<table:%s table:style-name="ce"%s><text:p>%s</text:p></table:%s>' % (name, spans, html.escape(item['text']) if item else '', name)
        text += '</table:table-row>'
    return text + '</table:table></office:spreadsheet></office:body></office:document>'


def slide_table(table):
    text = '<draw:frame %s><table:table>' % place(2, 4, 5 * len(table[0]), 1.2 * len(table)) + '<table:table-column table:style-name="co"/>' * len(table[0])
    for row in table:
        text += '<table:table-row table:style-name="ro">' + ''.join('<table:table-cell table:style-name="ce"><text:p>%s</text:p></table:table-cell>' % html.escape(item['text']) for item in row) + '</table:table-row>'
    return text + '</table:table></draw:frame>'


# A diagram of boxes, and a chart of bars over grid lines: both are drawn with rules and rectangles and are no tables.
DIAGRAM = label(2, 1, 'How it goes') + ''.join(box(2 + 7 * c, 3 + 4 * r, 5, 2, name) for r, names in enumerate((('Ask', 'Think', 'Answer'), ('Read', 'Write', 'Send'))) for c, name in enumerate(names)) \
    + ''.join(line(7 + 7 * c, 4 + 4 * r, 9 + 7 * c, 4 + 4 * r) for r in range(2) for c in range(2)) + line(18.5, 5, 18.5, 7)
CHART = label(2, 0.5, 'Visitors') + ''.join(line(4, 11 - 2 * i, 22, 11 - 2 * i) + label(1.5, 10.5 - 2 * i, str(50 * i)) for i in range(5)) + line(4, 3, 4, 11) \
    + ''.join(box(5 + 4 * i, 11 - height, 2, height) + label(5 + 4 * i, 11.2, name) for i, (name, height) in enumerate((('Mon', 3), ('Tue', 5.5), ('Wed', 7), ('Thu', 4.2))))

# The name of a page, the program, the source and the tables of the page from the top to the bottom.
PAGES = [
    ('writer-simple', 'writer', page('<h1>Stock</h1>', TEXT, markup(SIMPLE), OTHER), [SIMPLE]),
    ('writer-header-and-fills', 'writer', page(TEXT, markup(HEADER, 'cellspacing="0" cellpadding="4"'), OTHER), [HEADER]),
    ('writer-merged', 'writer', page('<h2>Sales</h2>', markup(MERGED, 'cellspacing="0" cellpadding="4"'), OTHER), [MERGED]),
    ('writer-wrapped', 'writer', page(markup(WRAPPED, 'width="400" cellspacing="0" cellpadding="4"')), [WRAPPED]),
    ('writer-thick-and-double', 'writer', page('<h2>Sizes</h2>', markup(THICK, 'cellspacing="0" cellpadding="4"'), TEXT, markup(DOUBLE, 'cellspacing="0" cellpadding="6"')), [THICK, DOUBLE]),
    ('writer-empty-cells', 'writer', page(TEXT, markup(EMPTY, 'cellspacing="0" cellpadding="4"')), [EMPTY]),
    ('writer-two-tables', 'writer', page(markup(SIMPLE), TEXT, markup(HEADER, 'cellspacing="0" cellpadding="4"')), [SIMPLE, HEADER]),
    ('writer-no-table', 'writer', page('<h1>Rules and boxes</h1><hr>', TEXT, '<hr>', '<p style="border:1px solid #000000;padding:6px">A note in a frame that is one paragraph.</p>', '<ul><li>one</li><li>two</li></ul><hr>', OTHER), []),
    ('calc-grid', 'calc', sheet(WIDE), [WIDE]),
    ('calc-sums', 'calc', sheet(SHEET), [SHEET]),
    ('calc-merged', 'calc', sheet(MERGED), [MERGED]),
    ('impress-table', 'impress', slide(label(2, 1, 'Stock') + slide_table(SIMPLE)), [SIMPLE]),
    ('impress-diagram', 'impress', slide(DIAGRAM), []),
    ('impress-chart', 'impress', slide(CHART), []),
]
PROGRAMS = {
    'writer': ('html', ['--infilter=HTML (StarWriter)', '--convert-to', 'pdf:writer_pdf_Export:' + OPTIONS]),
    'calc': ('fods', ['--convert-to', 'pdf:calc_pdf_Export:' + OPTIONS]),
    'impress': ('fodp', ['--convert-to', 'pdf:impress_pdf_Export:' + OPTIONS]),
}


def main(target):
    files = []
    with tempfile.TemporaryDirectory() as folder:
        folder = Path(folder)
        profile = '-env:UserInstallation=' + (folder / 'profile').as_uri()
        version = subprocess.run([SOFFICE, profile, '--version'], capture_output=True, text=True, check=True).stdout.strip()

        def add(name, producer, path, tables):
            files.append({'name': name, 'producer': producer, 'tables': [annotate(table) for table in tables], 'pdf': base64.b64encode(path.read_bytes()).decode()})

        for name, program, source, tables in PAGES:
            extension, options = PROGRAMS[program]
            path = folder / (name + '.' + extension)
            path.write_text(source, 'utf-8')
            subprocess.run([SOFFICE, profile, '--headless', '--norestore', *options, '--outdir', str(folder), str(path)], capture_output=True, check=True, timeout=300)
            add(name, 'LibreOffice ' + program.capitalize(), folder / (name + '.pdf'), tables)

    manifest = {
        'schema': 1,
        'group': 'pdf/tables',
        'description': 'PDF pages with ruled tables whose cells are known, and pages without tables that look a little like them (T31.18.05, TR-IMP-009). The files are in base64.',
        'generator': 'eng/interop/make-pdf-table-corpus.py',
        'producers': [version],
        'license': 'MIT; the pages hold subsets of the fonts Liberation Serif and Liberation Sans (SIL Open Font License 1.1)',
        'files': files,
    }
    Path(target).write_text(json.dumps(manifest, indent=1, ensure_ascii=True) + '\n', encoding='utf-8')
    for item in files:
        print('%s: %d tables, %d cells, %d bytes' % (item['name'], len(item['tables']), sum(map(len, item['tables'])), len(item['pdf']) * 3 // 4))


if __name__ == '__main__':
    main(sys.argv[1])
