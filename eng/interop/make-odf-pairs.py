#!/usr/bin/env python3
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
"""Makes the fixtures of the OpenDocument mapping tables (T23.25.04, TR-ODP-006): python3 eng/interop/make-odf-pairs.py [--soffice PATH] [NAME...]

For each table it writes a flat document with one object per row, named after the row, has LibreOffice load and save it, and puts what LibreOffice wrote into tests/PowerSharp.Conformance/Odf/Pairs.
OdfMappingPairTests then looks at each row: LibreOffice still writes the identifier, and PowerSharp reads it as the table says. The rows come from the tables in the source.
"""

import argparse
import re
import subprocess
import sys
import tempfile
from pathlib import Path
from xml.sax.saxutils import quoteattr

ROOT = Path(__file__).resolve().parents[2]
TABLES = ROOT / 'src/PowerSharp/Formats/Odf/Tables'
OUTPUT = ROOT / 'tests/PowerSharp.Conformance/Odf/Pairs'
NAMESPACES = {
    'office': 'office:1.0', 'style': 'style:1.0', 'text': 'text:1.0', 'draw': 'drawing:1.0', 'svg': 'svg-compatible:1.0', 'fo': 'xsl-fo-compatible:1.0',
    'presentation': 'presentation:1.0', 'smil': 'smil-compatible:1.0', 'anim': 'animation:1.0', 'script': 'script:1.0'}


def document(styles, pages, common=''):
    names = ' '.join('xmlns:%s="urn:oasis:names:tc:opendocument:xmlns:%s"' % item for item in NAMESPACES.items()) + ' xmlns:xlink="http://www.w3.org/1999/xlink" xmlns:dom="http://www.w3.org/2001/xml-events"'
    return ('<?xml version="1.0" encoding="UTF-8"?>\n<office:document %s office:version="1.3" office:mimetype="application/vnd.oasis.opendocument.presentation">'
            '<office:styles>%s</office:styles><office:automatic-styles><style:page-layout style:name="p"><style:page-layout-properties fo:page-width="28cm" fo:page-height="15.75cm"/></style:page-layout>%s</office:automatic-styles>'
            '<office:master-styles><style:master-page style:name="Default" style:page-layout-name="p"/></office:master-styles>'
            '<office:body><office:presentation>%s</office:presentation></office:body></office:document>') % (names, common, ''.join(styles), ''.join(pages))


def page(name, content='', style=None):
    return '<draw:page draw:name=%s draw:master-page-name="Default"%s>%s</draw:page>' % (quoteattr(name), ' draw:style-name="%s"' % style if style else '', content)


def shape(name, kind, index=0, identifier=None):
    x, y = 1 + index % 6 * 4, 1 + index // 6 % 4 * 3
    return ('<draw:custom-shape draw:name=%s%s svg:x="%dcm" svg:y="%dcm" svg:width="3cm" svg:height="2cm"><text:p>x</text:p>'
            '<draw:enhanced-geometry svg:viewBox="0 0 21600 21600" draw:type=%s%s draw:enhanced-path="M 0 0 L 21600 0 21600 21600 0 21600 0 0 Z N"/></draw:custom-shape>'
            % (quoteattr(name), ' xml:id="%s" draw:id="%s"' % (identifier, identifier) if identifier else '', x, y, quoteattr(kind),
               ' draw:text-path="true"' if kind.startswith('fontwork') else ''))


def source(name):
    return (TABLES / name).read_text(encoding='utf-8')


def presets():
    names = re.findall(r'^        new\("([^"]+)", \d+, (?:true|false)\)', source('OdfPresetTable.cs'), re.M)
    return document([], [page('presets %d' % (start // 24 + 1), ''.join(shape(name, name, i) for i, name in enumerate(names[start:start + 24]))) for start in range(0, len(names), 24)])


def transition_pages(attributes):
    styles = ['<style:style style:name="t%d" style:family="drawing-page"><style:drawing-page-properties %s/></style:style>' % (i, item) for i, (_, item) in enumerate(attributes)]
    return document(styles, [page(name, style='t%d' % i) for i, (name, _) in enumerate(attributes)])


def transitions():
    constants = {'Bar': 'barWipe', 'Push': 'pushWipe', 'Slide': 'slideWipe', 'Misc': 'miscShapeWipe'}
    rows = []
    for kind, subtype, reverse, rest in re.findall(r'^        new\((Bar|Push|Slide|Misc|"[^"]+"), ("[^"]+"|null), (true|false|null), (.*)$', source('SlideTransitionTable.cs'), re.M):
        kind = constants.get(kind, kind.strip('"'))
        text = 'presentation:transition-speed="medium" smil:type="%s"' % kind
        text += ' smil:subtype=%s' % subtype if subtype != 'null' else ''
        text += ' smil:direction="reverse"' if reverse == 'true' else ''
        color = re.search('FadeColor: (White|Black)', rest)
        text += ' smil:fadeColor="%s"' % {'White': '#ffffff', 'Black': '#000000'}[color.group(1)] if color else ''
        rows.append(('row %d' % len(rows), text))
    return transition_pages(rows)


def legacy_transitions():
    names = re.findall(r'^        new\("([^"]+)", TransitionKind', source('SlideTransitionTable.cs'), re.M)
    return transition_pages([(name, 'presentation:transition-style="%s"' % name) for name in names])


def animation_presets():
    classes = {'Entrance': 'entrance', 'Exit': 'exit', 'Emphasis': 'emphasis', 'MotionPath': 'motion-path', 'Path': 'motion-path'}
    pages = []
    for i, (name, kind) in enumerate(re.findall(r'^        new\("([^"]+)", EffectClass\.(\w+), \d+\)', source('AnimationPresetTable.cs'), re.M)):
        target = 's%d' % i
        effect = ('<anim:animateMotion smil:dur="1s" smil:fill="hold" smil:targetElement="%s" svg:path="M 0 0 L 0.25 0"/>' % target if 'Path' in kind else
                  '<anim:set smil:begin="0s" smil:dur="0.001s" smil:fill="hold" smil:targetElement="%s" smil:attributeName="visibility" smil:to="visible"/>' % target)
        pages.append(page(name, shape(name, 'rectangle', identifier=target) + click_effect('presentation:preset-class="%s" presentation:preset-id="%s"' % (classes[kind], name), effect)))
    return document([], pages)


def click_effect(attributes, content):
    return ('<anim:par presentation:node-type="timing-root"><anim:seq presentation:node-type="main-sequence"><anim:par smil:begin="next"><anim:par smil:begin="0s">'
            '<anim:par smil:begin="0s" smil:fill="hold" presentation:node-type="on-click" %s>%s</anim:par></anim:par></anim:par></anim:seq></anim:par>') % (attributes, content)


def animated_attributes():
    values = {'visibility': 'hidden', 'fill': 'solid', 'FillOn': 'true', 'stroke': 'solid', 'font-family': 'Arial', 'font-weight': 'bold', 'font-style': 'italic', 'text-underline': 'solid',
              'char-font-name': 'Arial', 'char-weight': 'bold', 'char-posture': 'italic', 'char-underline': 'solid', 'font-size': '1.5', 'char-height': '1.5'}
    pages = []
    names = re.findall(r'^        new\("([^"]+)", AnimatedAttribute', source('AnimatedAttributeTable.cs'), re.M)
    for i, name in enumerate(dict.fromkeys(names)):
        value = values.get(name, '#336699' if 'color' in name or name == 'dim' else '0.5')
        effect = '<anim:set smil:begin="0s" smil:dur="1s" smil:fill="hold" smil:targetElement="s%d" smil:attributeName="%s" smil:to="%s"/>' % (i, name, value)
        pages.append(page(name, shape(name, 'rectangle', identifier='s%d' % i) + click_effect('presentation:preset-class="emphasis"', effect)))
    return document([], pages)


def transition_filters():
    rows = re.findall(r'^        new\("([^"]+)", ("[^"]+"|null), (true|false), FilterKind', source('TransitionFilterTable.cs'), re.M)
    pages = []
    for i, (kind, subtype, reverse) in enumerate(rows):
        effect = '<anim:transitionFilter smil:dur="1s" smil:targetElement="s%d" smil:type="%s"%s%s/>' % (
            i, kind, ' smil:subtype=%s' % subtype if subtype != 'null' else '', ' smil:direction="reverse"' if reverse == 'true' else '')
        pages.append(page('row %d' % i, shape('x', 'rectangle', identifier='s%d' % i) + click_effect('presentation:preset-class="entrance"', effect)))
    return document([], pages)


def actions():
    targets = {'show': ' xlink:href="#next" xlink:type="simple" xlink:show="embed" xlink:actuate="onRequest"', 'verb': ' presentation:verb="1"',
               'execute': ' xlink:href="file:///usr/bin/true" xlink:type="simple" xlink:show="embed" xlink:actuate="onRequest"', 'fade-out': ' presentation:effect="fade" presentation:speed="slow"'}
    pages = []
    for name in re.findall(r'^        \("([^"]+)", OdfActionKind', source('OdfActionMap.cs'), re.M):
        sound = '<presentation:sound xlink:href="../sound.wav" xlink:type="simple" xlink:show="new" xlink:actuate="onRequest"/>' if name == 'sound' else ''
        listener = '<office:event-listeners><presentation:event-listener script:event-name="dom:click" presentation:action="%s"%s>%s</presentation:event-listener></office:event-listeners>' % (
            name, targets.get(name, ''), sound)
        pages.append(page(name, shape(name, 'rectangle').replace('<text:p>', listener + '<text:p>')))
    return document([], pages + [page('next')])


def underlines():
    words = {'LongDash': 'long-dash', 'DotDash': 'dot-dash', 'DotDotDash': 'dot-dot-dash'}
    styles, pages = [], []
    for name, line, kind, width, only in re.findall(
            r'^        new\(TextUnderline\.(\w+), OdfUnderlineStyle\.(\w+), OdfUnderlineType\.(\w+), OdfUnderlineWidth\.(\w+), (true|false)', source('UnderlineMap.cs'), re.M):
        styles.append('<style:style style:name="u%s" style:family="text"><style:text-properties style:text-underline-style="%s" style:text-underline-type="%s" style:text-underline-width="%s"%s/></style:style>' % (
            name, words.get(line, line.lower()), kind.lower(), {'Normal': 'auto', 'Bold': 'bold'}[width], ' style:text-underline-mode="skip-white-space"' if only == 'true' else ''))
        pages.append(page(name, shape(name, 'rectangle').replace('<text:p>x</text:p>', '<text:p><text:span text:style-name="u%s">x</text:span></text:p>' % name)))
    return document(styles, pages)


def hatches():
    common, styles, pages = [], [], []
    for kind, turns in (('single', (0, 450, 900, 1350)), ('double', (0, 450)), ('triple', (0,))):
        for turn in turns:
            for distance in ('0.01', '0.05', '0.1'):
                name = '%s-%d-%s' % (kind, turn, distance)
                common.append('<draw:hatch draw:name="%s" draw:style="%s" draw:color="#336699" draw:distance="%scm" draw:rotation="%d"/>' % (name, kind, distance, turn))
                styles.append('<style:style style:name="h%d" style:family="graphic"><style:graphic-properties draw:fill="hatch" draw:fill-hatch-name="%s" draw:fill-hatch-solid="false"/></style:style>' % (len(styles), name))
                pages.append(page(name, shape(name, 'rectangle').replace('<draw:custom-shape ', '<draw:custom-shape draw:style-name="h%d" ' % (len(styles) - 1))))
    return document(styles, pages, ''.join(common))


def number_formats():
    code = source('NumberFormatMap.cs')
    formats = {'HindiNumber': re.search(r'^            _ => "(\\u0967[^"]*)"', code, re.M).group(1).encode('ascii').decode('unicode_escape')}
    for names, text in re.findall(r'^            (Counting\.\w+(?: or Counting\.\w+)*) => "([^"]+)"', code, re.M):
        for name in re.findall(r'Counting\.(\w+)', names):
            formats[name] = text.encode('ascii').decode('unicode_escape')
    marks = {'Plain': ('', ''), 'Period': ('', '.'), 'ParenR': ('', ')'), 'ParenBoth': ('(', ')'), 'Minus': ('', '-'), 'WidePeriod': ('', '\uff0e')}
    styles, pages = [], []
    for name, counting, form in re.findall(r'^        new\(AutoNumberScheme\.(\w+), Counting\.(\w+), Form\.(\w+)', code, re.M):
        prefix, suffix = marks[form]
        styles.append('<text:list-style style:name="n%s"><text:list-level-style-number text:level="1" style:num-format=%s%s%s><style:list-level-properties text:min-label-width="1cm"/></text:list-level-style-number></text:list-style>' % (
            name, quoteattr(formats[counting]), ' style:num-prefix="%s"' % prefix if prefix else '', ' style:num-suffix="%s"' % suffix if suffix else ''))
        pages.append(page(name, shape(name, 'rectangle').replace('<text:p>x</text:p>', '<text:list text:style-name="n%s"><text:list-item><text:p>x</text:p></text:list-item></text:list>' % name)))
    return document(styles, pages)


def markers():
    rows = {'triangle': 'M1000 0L2000 3000 0 3000Z', 'concave': 'M1000 0L2000 3000 1000 2000 0 3000Z', 'diamond': 'M1000 0L2000 1000 1000 2000 0 1000Z',
            'circle': 'M1000 0C1552 0 2000 448 2000 1000C2000 1552 1552 2000 1000 2000C448 2000 0 1552 0 1000C0 448 448 0 1000 0Z',
            'open': 'M1000 0L2000 1200 1700 1400 1150 700 1150 3000 850 3000 850 700 300 1400 0 1200Z', 'square': 'M0 0L2000 0 2000 2000 0 2000Z'}
    common, styles, pages = [], [], []
    for name, path in rows.items():
        height = 3000 if '3000' in path else 2000
        common.append('<draw:marker draw:name="m-%s" svg:viewBox="0 0 2000 %d" svg:d="%s"/>' % (name, height, path))
        styles.append('<style:style style:name="l%s" style:family="graphic"><style:graphic-properties draw:stroke="solid" svg:stroke-width="0.1cm" draw:marker-start="m-%s" draw:marker-start-width="0.4cm" draw:marker-end="m-%s" draw:marker-end-width="0.4cm"/></style:style>' % (name, name, name))
        pages.append(page(name, '<draw:line draw:name="%s" draw:style-name="l%s" svg:x1="2cm" svg:y1="2cm" svg:x2="20cm" svg:y2="9cm"/>' % (name, name)))
    return document(styles, pages, ''.join(common))


def glue_points():
    pages = []
    for point in range(4):
        ends = 'draw:start-shape="a%d" draw:start-glue-point="%d" draw:end-shape="b%d" draw:end-glue-point="%d"' % (point, point, point, (point + 2) % 4)
        pages.append(page('point %d' % point, shape('a', 'rectangle', 0, 'a%d' % point) + shape('b', 'rectangle', 14, 'b%d' % point)
                          + '<draw:connector draw:name="connector" draw:type="line" svg:x1="1cm" svg:y1="1cm" svg:x2="9cm" svg:y2="7cm" %s/>' % ends))
    return document([], pages)


def auto_layouts():
    rows = {0: 'title subtitle', 1: 'title outline', 2: 'title chart', 3: 'title outline outline', 4: 'title outline chart', 5: 'title orgchart', 6: 'title outline graphic', 7: 'title chart outline',
            8: 'title table', 9: 'title graphic outline', 10: 'title outline object', 11: 'title object', 12: 'title outline object object', 13: 'title object outline', 14: 'title object/outline',
            15: 'title object object outline', 16: 'title object object/outline', 17: 'title outline/object', 18: 'title object object object object', 19: 'title', 20: ''}
    elements = {'title': 'text-box', 'subtitle': 'text-box', 'outline': 'text-box', 'graphic': 'image'}
    common, pages = [], []
    for number, row in rows.items():
        frames, listed = [], []
        lines = row.split('/')
        for i, line in enumerate(lines):
            names = [name for name in line.split() if name != 'title']
            for j, name in enumerate(names):
                size = (25.0 / len(names) - 0.5, 11.0 / len(lines) - 0.5)
                frames.append((name, 1.5 + j * 25.0 / len(names), 4 + i * 11.0 / len(lines)) + size)
        if row:
            frames.insert(0, ('title', 1.5, 0.7, 25, 2.6))
        for name, x, y, width, height in frames:
            box = 'svg:x="%.2fcm" svg:y="%.2fcm" svg:width="%.2fcm" svg:height="%.2fcm"' % (x, y, width, height)
            listed.append('<presentation:placeholder presentation:object="%s" %s/>' % (name, box))
        common.append('<style:presentation-page-layout style:name="AL%dT%d">%s</style:presentation-page-layout>' % (len(pages), number, ''.join(listed)))
        content = ''.join('<draw:frame presentation:style-name="pr" presentation:class="%s" presentation:placeholder="true" svg:x="%.2fcm" svg:y="%.2fcm" svg:width="%.2fcm" svg:height="%.2fcm"><draw:%s/></draw:frame>' % (*frame, elements.get(frame[0], 'object')) for frame in frames)
        pages.append(page('layout %d' % number, content).replace('<draw:page ', '<draw:page presentation:presentation-page-layout-name="AL%dT%d" ' % (len(pages), number)))
    return document(['<style:style style:name="pr" style:family="presentation"/>'], pages, ''.join(common))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--soffice')
    parser.add_argument('names', nargs='*', help='the fixtures to make; all without a name')
    options = parser.parse_args()
    office = [sys.executable, str(Path(__file__).with_name('libreoffice-odf.py'))] + (['--soffice', options.soffice] if options.soffice else [])
    OUTPUT.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as folder:
        for name, make in (('presets', presets), ('transitions', transitions), ('legacy-transitions', legacy_transitions), ('animation-presets', animation_presets),
                           ('animated-attributes', animated_attributes), ('transition-filters', transition_filters), ('actions', actions), ('underlines', underlines), ('hatches', hatches),
                           ('number-formats', number_formats), ('markers', markers), ('glue-points', glue_points), ('auto-layouts', auto_layouts)):
            if options.names and name not in options.names:
                continue
            made = Path(folder) / (name + '.fodp')
            made.write_text(make(), encoding='utf-8')
            subprocess.run([*office, 'save', '--as', 'fodp', str(made), str(OUTPUT / made.name)], check=True)
    return 0


if __name__ == '__main__':
    sys.exit(main())
