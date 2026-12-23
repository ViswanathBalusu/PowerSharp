"""Builds the observation fixtures: one chart part for each statement, written as text. See README.md."""
import json, sys, zipfile
NS = ('xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" '
      'xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"')
F = []   # id, kind, chart xml, deck

def num(tag, ref, v, fmt='General'):
    return f'<c:{tag}><c:numRef><c:f>{ref}</c:f><c:numCache><c:formatCode>{fmt}</c:formatCode><c:ptCount val="{len(v)}"/>' + ''.join(
        f'<c:pt idx="{i}"><c:v>{x}</c:v></c:pt>' for i, x in enumerate(v) if x is not None) + f'</c:numCache></c:numRef></c:{tag}>'
def tx(k): return f'<c:tx><c:strRef><c:f>Sheet1!R1C{k+2}</c:f><c:strCache><c:ptCount val="1"/><c:pt idx="0"><c:v>Name {k+1}</c:v></c:pt></c:strCache></c:strRef></c:tx>'.replace(f'R1C{k+2}', '$%s$1' % col(k+1))
def col(i):
    s = ''
    i += 1
    while i: i, r = divmod(i-1, 26); s = chr(65+r)+s
    return s
def cat(n=4): return '<c:cat><c:strRef><c:f>Sheet1!$A$2:$A$%d</c:f><c:strCache><c:ptCount val="%d"/>' % (n+1, n) + ''.join(f'<c:pt idx="{i}"><c:v>C{i+1}</c:v></c:pt>' for i in range(n)) + '</c:strCache></c:strRef></c:cat>'
V = [(4, 2, 3, 5), (6, 5, 7, 8), (2, 1, 2, 3), (3, 4, 3, 6), (5, 6, 2, 2)]
def vals(k, n=4): return [V[k % 5][i % 4] for i in range(n)]
def ser(k, before='', after='', v=None, idx=None, order=None, name=True, cats=True, n=4):
    v = v or vals(k, n)
    return (f'<c:ser><c:idx val="{k if idx is None else idx}"/><c:order val="{k if order is None else order}"/>' + (tx(k) if name else '') + before
            + (cat(len(v)) if cats else '') + num('val', 'Sheet1!$%s$2:$%s$%d' % (col(k+1), col(k+1), len(v)+1), v) + after + '</c:ser>')
AX = '<c:axId val="111"/><c:axId val="222"/>'
def catax(extra='<c:majorTickMark val="none"/><c:minorTickMark val="none"/><c:tickLblPos val="nextTo"/>', d='<c:delete val="0"/>', tail='', name='catAx', pos='b', tx=''):
    return f'<c:{name}><c:axId val="111"/><c:scaling><c:orientation val="minMax"/></c:scaling>{d}<c:axPos val="{pos}"/>{tx}{extra}<c:crossAx val="222"/><c:crosses val="autoZero"/>{tail}</c:{name}>'
def valax(extra='<c:majorTickMark val="none"/><c:minorTickMark val="none"/><c:tickLblPos val="nextTo"/>', d='<c:delete val="0"/>', pos='l', grid='<c:majorGridlines/>', scal='', tx='', tail='', i=222, x=111):
    return f'<c:valAx><c:axId val="{i}"/><c:scaling><c:orientation val="minMax"/>{scal}</c:scaling>{d}<c:axPos val="{pos}"/>{grid}{tx}<c:numFmt formatCode="General" sourceLinked="1"/>{extra}<c:crossAx val="{x}"/><c:crosses val="autoZero"/>{tail}</c:valAx>'
SERAX = '<c:serAx><c:axId val="333"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="b"/><c:crossAx val="111"/><c:crosses val="autoZero"/></c:serAx>'
def space(plot, title='', atd='<c:autoTitleDeleted val="1"/>', legend='', pvo='<c:plotVisOnly val="1"/>', dba='<c:dispBlanksAs val="gap"/>', rc='<c:roundedCorners val="0"/>', style='', txpr='', head='', extra='', tail='', layout='<c:layout/>', view='', sppr=''):
    return f'<c:chartSpace {NS}>{head}{rc}{style}<c:chart>{title}{atd}{view}<c:plotArea>{layout}{plot}</c:plotArea>{legend}{pvo}{dba}{extra}</c:chart>{sppr}{txpr}{tail}</c:chartSpace>'
def bar(sers, vary='<c:varyColors val="0"/>', grouping='<c:grouping val="clustered"/>', gap='<c:gapWidth val="150"/>', lbl='', d='col', axes=None):
    return f'<c:barChart><c:barDir val="{d}"/>{grouping}{vary}{"".join(sers)}{lbl}{gap}{AX}</c:barChart>' + (axes if axes is not None else catax()+valax())
def line(sers, vary='<c:varyColors val="0"/>', grouping='<c:grouping val="standard"/>', mid='<c:marker val="1"/>', axes=None):
    return f'<c:lineChart>{grouping}{vary}{"".join(sers)}{mid}{AX}</c:lineChart>' + (axes or catax()+valax())
def pie(s, vary='<c:varyColors val="1"/>', lbl='', tail='', name='pieChart'): return f'<c:{name}>{vary}{s}{lbl}{tail}</c:{name}>'
LEG = '<c:legend><c:legendPos val="r"/><c:overlay val="0"/></c:legend>'
FLAGS = 'showLegendKey showVal showCatName showSerName showPercent showBubbleSize'.split()
def lbls(on=('showVal',), pos='', head='', tail='', tag='dLbls'):
    return f'<c:{tag}>{head}{pos and f"""<c:dLblPos val="{pos}"/>"""}' + ''.join(f'<c:{f} val="{int(f in on)}"/>' for f in FLAGS) + tail + f'</c:{tag}>'
def add(id, xml, deck='absent', **k): F.append(dict(id=id, chart=xml, deck=deck, **k))
s3 = [ser(0), ser(1), ser(2)]

# absent elements of table 5.14.1
add('rounded-corners', space(bar(s3), rc=''))
add('style', space(bar(s3)))
add('auto-title-one-series', space(bar([ser(0)]), atd=''))
add('auto-title-three-series', space(bar(s3), atd=''))
add('title-without-text-three', space(bar(s3), title='<c:title><c:overlay val="0"/></c:title>', atd='<c:autoTitleDeleted val="0"/>'))
add('title-without-text-one', space(bar([ser(0)]), title='<c:title/>', atd='<c:autoTitleDeleted val="0"/>'))
add('title-without-text-no-names', space(bar([ser(0, name=False), ser(1, name=False)]), title='<c:title/>', atd='<c:autoTitleDeleted val="0"/>', legend=LEG))
add('vary-colors-bar', space(bar([ser(0)], vary=''), legend=LEG))
add('vary-colors-bar-three', space(bar(s3, vary=''), legend=LEG))
add('vary-colors-pie', space(pie(ser(0), vary=''), legend=LEG))
add('vary-colors-line', space(line([ser(0)], vary=''), legend=LEG))
add('plot-visible-only', space(bar(s3), pvo=''))
gapv = (4, None, 3, 5)
add('blanks-as', space(line([ser(0, v=gapv)]), dba=''))
add('blanks-as-no-val', space(line([ser(0, v=gapv)]), dba='<c:dispBlanksAs/>'))
add('labels-over-max', space(bar([ser(0, before='<c:invertIfNegative val="0"/>'+lbls())], axes=catax()+valax(scal='<c:max val="3"/>'))))
add('labels-over-max-true', space(bar([ser(0, before='<c:invertIfNegative val="0"/>'+lbls())], axes=catax()+valax(scal='<c:max val="3"/>')), extra='<c:showDLblsOverMax val="1"/>'))
add('line-group-marker', space(line(s3, mid='')))
add('line-group-marker-true', space(line(s3)))
add('line-group-marker-false', space(line(s3, mid='<c:marker val="0"/>')))
add('smooth-series-absent', space(line([ser(0)])))
add('smooth-series-no-val', space(line([ser(0, after='<c:smooth/>')])))
add('smooth-series-false', space(line([ser(0, after='<c:smooth val="0"/>')])))
add('smooth-group-true', space(line([ser(0, after='<c:smooth val="0"/>')], mid='<c:marker val="1"/><c:smooth val="1"/>')))
neg = (4, -2, 3, -5)
add('invert-absent', space(bar([ser(0, v=neg)])))
add('invert-true', space(bar([ser(0, v=neg, before='<c:invertIfNegative val="1"/>')])))
add('tick-marks', space(bar(s3, axes=catax(extra='')+valax(extra=''))))
add('axis-delete', space(bar(s3, axes=catax(d='')+valax(d=''))))
add('bar-grouping-absent', space(bar(s3, grouping='')))
add('bar-grouping-standard', space(bar(s3, grouping='<c:grouping val="standard"/>')))
add('gap-and-overlap', space(bar(s3, gap='')))
add('legend-overlay', space(bar(s3), legend='<c:legend/>'))
add('names-absent', space(bar([ser(0, name=False), ser(1, name=False), ser(4, name=False, idx=4, order=2)]), legend=LEG))
add('leader-lines-absent', space(pie(ser(0, before=lbls(on=('showVal',))), tail='<c:firstSliceAng val="0"/>')))
add('hole-size-absent', space(pie(ser(0), name='doughnutChart')))
add('three-d-no-view', space(bar(s3).replace('barChart>', 'bar3DChart>')))
add('rotation-automatic', space(bar(s3, axes=catax(tail='').replace('<c:crossAx', '<c:txPr><a:bodyPr rot="-60000000"/><a:lstStyle/><a:p><a:pPr><a:defRPr/></a:pPr><a:endParaRPr lang="en-US"/></a:p></c:txPr><c:crossAx', 1)+valax())))
dates = '<c:cat><c:numRef><c:f>Sheet1!$A$2:$A$5</c:f><c:numCache><c:formatCode>yyyy\\-mm\\-dd</c:formatCode><c:ptCount val="4"/>' + ''.join(f'<c:pt idx="{i}"><c:v>{44197+i*3}</c:v></c:pt>' for i in range(4)) + '</c:numCache></c:numRef></c:cat>'
for a, t in (('absent', ''), ('false', '<c:auto val="0"/>'), ('true', '<c:auto val="1"/>')):
    add('category-auto-'+a, space(bar([ser(0).replace(cat(), dates)], axes=catax(tail=t)+valax())))

# legend entries and names
swapped = [ser(0, idx=2, order=1), ser(1, idx=0, order=2), ser(2, idx=1, order=0)]
add('legend-idx-order', space(bar(swapped), legend='<c:legend><c:legendPos val="r"/></c:legend>'), 'legend')
for i in range(3): add(f'legend-idx-order-deleted-{i}', space(bar(swapped), legend=f'<c:legend><c:legendPos val="r"/><c:legendEntry><c:idx val="{i}"/><c:delete val="1"/></c:legendEntry></c:legend>'), 'legend')
TL = '<c:trendline><c:trendlineType val="%s"/>%s<c:dispRSqr val="0"/><c:dispEq val="0"/></c:trendline>'
def tl(t, x=''): return TL % (t, x)
add('legend-trendlines', space(bar([ser(0, before='<c:invertIfNegative val="0"/>'+tl('linear')+tl('movingAvg', '<c:period val="2"/>')), ser(1, before='<c:invertIfNegative val="0"/>'+tl('exp')+tl('log')+tl('poly', '<c:order val="2"/>')+tl('power'))]), legend=LEG), 'legend')
add('legend-trendlines-deleted-2', space(bar([ser(0, before='<c:invertIfNegative val="0"/>'+tl('linear')), ser(1)]), legend='<c:legend><c:legendPos val="r"/><c:legendEntry><c:idx val="2"/><c:delete val="1"/></c:legendEntry></c:legend>'), 'legend')
add('legend-doughnut-two', space(pie(ser(0)+ser(1, n=5), name='doughnutChart', tail='<c:firstSliceAng val="0"/><c:holeSize val="50"/>'), legend=LEG), 'legend')
add('percentages-negative', space(pie(ser(0, v=(4, -2, 3, 1), before=lbls(on=('showPercent',), pos='outEnd'))), legend=LEG), 'legend')
add('percentages-round', space(pie(ser(0, v=(1, 1, 1, 0), before=lbls(on=('showPercent',), pos='outEnd'))), legend=LEG), 'legend')
add('label-all-fields', space(pie(ser(0, before=lbls(on=('showVal', 'showCatName', 'showSerName', 'showPercent', 'showLegendKey'), pos='outEnd'))), legend=LEG), 'legend')
add('label-separator', space(bar([ser(0, before='<c:invertIfNegative val="0"/>'+lbls(on=('showVal', 'showCatName', 'showSerName'), tail='<c:separator> | </c:separator>'))])), 'legend')
surf = '<c:surface3DChart><c:wireframe val="0"/>'+''.join(s3)+AX+'<c:axId val="333"/></c:surface3DChart>'+catax()+valax()+SERAX
add('legend-surface', space(surf, legend=LEG), 'legend')

# text defaults
T = '<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang="en-US"/><a:t>Hxg title</a:t></a:r></a:p></c:rich></c:tx><c:overlay val="0"/></c:title>'
ttlab = '<c:invertIfNegative val="0"/>'+lbls()
def full(**k): return space(bar([ser(0, before=ttlab), ser(1)], axes=catax(tx=T)+valax(tx=T)), title=T, atd='<c:autoTitleDeleted val="0"/>', legend=LEG, **k)
def tp(a): return f'<c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr {a}/></a:pPr><a:endParaRPr lang="en-US"/></a:p></c:txPr>'
add('text-defaults', full(), 'text')
for n, a in (('size-20', 'sz="2000"'), ('size-10', 'sz="1000"'), ('size-7', 'sz="700"'), ('bold-0', 'b="0"'), ('bold-1', 'b="1"'), ('italic', 'i="1"')): add('text-space-'+n, full(txpr=tp(a)), 'text')
add('text-style-42', full(style='<c:style val="42"/>'), 'text')
add('text-style-10', full(style='<c:style val="10"/>'), 'text')

# styles: 48 with three series, some with one, two and seven, and many series
INNER = '<c:layout><c:manualLayout><c:layoutTarget val="inner"/><c:xMode val="edge"/><c:yMode val="edge"/><c:x val="0.05"/><c:y val="0.05"/><c:w val="0.9"/><c:h val="0.9"/></c:manualLayout></c:layout>'
def flat(n, st, vary='<c:varyColors val="0"/>', grid='<c:majorGridlines/>'):
    sers = [ser(k, v=(1,), idx=k) for k in range(n)]
    return space(bar(sers, vary=vary, gap='<c:gapWidth val="%d"/>' % (100 if n < 10 else 0), axes=catax(extra='<c:majorTickMark val="none"/><c:tickLblPos val="none"/>')+valax(extra='<c:majorTickMark val="none"/><c:tickLblPos val="none"/>', scal='<c:max val="1.25"/><c:min val="0"/>', grid=grid)), layout=INNER, style=f'<c:style val="{st}"/>' if st else '')
for st in range(1, 49): add(f'style-{st}-3', flat(3, st), 'styles')
for n in (1, 2, 4, 5, 7):
    for st in (1, 2, 3): add(f'style-{st}-{n}', flat(n, st), 'styles')
add('style-2-60', flat(60, 2), 'styles'); add('style-1-60', flat(60, 1), 'styles'); add('style-3-60', flat(60, 3), 'styles')
add('style-absent-3', flat(3, 0), 'styles')
add('style-vary-3-7', space(bar([ser(0, v=(1,)*7)], vary='<c:varyColors val="1"/>', axes=catax(extra='<c:majorTickMark val="none"/><c:tickLblPos val="none"/>')+valax(extra='<c:majorTickMark val="none"/><c:tickLblPos val="none"/>', scal='<c:max val="1.25"/><c:min val="0"/>')), layout=INNER, style='<c:style val="3"/>'), 'styles')

# lines, markers and structure for one style of each row
def lineflat(st, n=3, mk='<c:marker val="1"/>'):
    sers = [ser(k, v=(k+1,)*4) for k in range(n)]
    return space(line(sers, mid=mk, axes=catax(extra='<c:majorTickMark val="out"/><c:tickLblPos val="none"/>')+valax(extra='<c:majorTickMark val="out"/><c:tickLblPos val="none"/>', scal=f'<c:max val="{n+1}"/><c:min val="0"/>')), layout=INNER, style=f'<c:style val="{st}"/>')
for st in (1, 2, 3, 10, 18, 26, 34, 42): add(f'line-{st}', lineflat(st), 'lines')
add('markers-12', lineflat(2, 12), 'lines')
updown = '<c:dropLines/><c:hiLowLines/><c:upDownBars><c:gapWidth val="150"/><c:upBars/><c:downBars/></c:upDownBars><c:marker val="1"/>'
for st in (2, 10, 18, 26, 34, 42): add(f'structure-{st}', space(line([ser(0), ser(1), ser(2)], mid=updown, axes=catax(extra='<c:majorTickMark val="out"/><c:tickLblPos val="nextTo"/>')+valax(extra='<c:majorTickMark val="out"/><c:tickLblPos val="nextTo"/>')), style=f'<c:style val="{st}"/>', legend=LEG), 'lines')
for st in (2, 34, 42): add(f'walls-{st}', space(bar(s3).replace('barChart>', 'bar3DChart>'), style=f'<c:style val="{st}"/>'), 'lines')
XY = lambda sty, extra: '<c:scatterChart><c:scatterStyle val="%s"/><c:varyColors val="0"/><c:ser><c:idx val="0"/><c:order val="0"/>%s%s%s</c:ser>%s</c:scatterChart>' % (sty, tx(0), num('xVal', 'Sheet1!$A$2:$A$5', (1, 2, 3, 4)), num('yVal', 'Sheet1!$B$2:$B$5', (4, 2, 3, 5))+extra, AX) + valax(pos='b', i=111, x=222) + valax()
for sty in ('lineMarker', 'smoothMarker', 'marker', 'line', 'smooth', 'none'): add('scatter-'+sty, space(XY(sty, '')), 'lines')
add('radar-marker', space('<c:radarChart><c:radarStyle val="marker"/><c:varyColors val="0"/>'+''.join(s3)+AX+'</c:radarChart>'+catax()+valax()), 'lines')
add('radar-standard', space('<c:radarChart><c:radarStyle val="standard"/><c:varyColors val="0"/>'+''.join(s3)+AX+'</c:radarChart>'+catax()+valax()), 'lines')
add('user-shapes', space(bar(s3), tail='<c:userShapes r:id="rId1"/>'), 'legend', shapes=True)
fld = lambda t: f'<a:fld id="{{0B7A5C10-0000-4000-8000-00000000000{t[0]}}}" type="{t[1]}"><a:rPr/><a:pPr/><a:t>[{t[1]}]</a:t></a:fld><a:r><a:rPr lang="en-US"/><a:t>;</a:t></a:r>'
dl = '<c:invertIfNegative val="0"/><c:dLbls><c:dLbl><c:idx val="0"/><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p>'+''.join(map(fld, ((1, 'VALUE'), (2, 'SERIESNAME'), (3, 'CATEGORYNAME'))))+'</a:p></c:rich></c:tx>'+lbls(on=('showVal', 'showSerName', 'showCatName'), tag='x')[3+0:].replace('</c:x>', '').replace('x>', '', 1)+'</c:dLbl>'+lbls()[9:]
add('label-fields', space(bar([ser(0, before=dl)])), 'legend')

# second round: more absent flags, titles, extended charts
TD = '<a:p><a:pPr><a:defRPr/></a:pPr><a:r><a:rPr lang="en-US"/><a:t>Hxg title</a:t></a:r></a:p>'
T2 = '<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/>'+TD+'</c:rich></c:tx><c:overlay val="0"/></c:title>'
T3 = '<c:title><c:overlay val="0"/></c:title>'
DU = '<c:dispUnits><c:builtInUnit val="hundreds"/><c:dispUnitsLbl><c:layout/></c:dispUnitsLbl></c:dispUnits>'
def ful2(t, **k): return space(bar([ser(0, before='<c:invertIfNegative val="0"/>'+lbls()+'<c:trendline><c:trendlineType val="linear"/><c:dispRSqr val="0"/><c:dispEq val="1"/></c:trendline>'), ser(1)], axes=catax(tx=t)+valax(tx=t, tail=DU)+DT), title=t, atd='<c:autoTitleDeleted val="0"/>', legend=LEG, **k)
DT = '<c:dTable><c:showHorzBorder val="1"/><c:showVertBorder val="1"/><c:showOutline val="1"/><c:showKeys val="1"/></c:dTable>'
add('titles-default-run', ful2(T2), 'second')
add('titles-no-text', ful2(T3), 'second')
for n, a in (('20', 'sz="2000"'), ('10', 'sz="1000"'), ('7', 'sz="700"'), ('b0', 'b="0"'), ('i1', 'i="1"'), ('18', 'sz="1800"')):
    add('titles-default-run-space-'+n, ful2(T2, txpr=tp(a)), 'second'); add('titles-no-text-space-'+n, ful2(T3, txpr=tp(a)), 'second')
add('titles-style-42', ful2(T2, style='<c:style val="42"/>'), 'second')
add('auto-title-kept-one', space(bar([ser(0)]), atd='<c:autoTitleDeleted val="0"/>'), 'second')
add('auto-title-kept-three', space(bar(s3), atd='<c:autoTitleDeleted val="0"/>'), 'second')
LN = '<c:spPr><a:solidFill><a:srgbClr val="FFFFCC"/></a:solidFill><a:ln w="76200"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:ln></c:spPr>'
for n, x in (('absent', ''), ('no-val', '<c:roundedCorners/>'), ('false', '<c:roundedCorners val="0"/>'), ('true', '<c:roundedCorners val="1"/>')): add('rounded-line-'+n, space(bar(s3), rc=x, sppr=LN), 'second')
def bub(sx='', gx=''): return space(XY('lineMarker', '<c:bubbleSize><c:numLit><c:ptCount val="4"/><c:pt idx="0"><c:v>1</c:v></c:pt><c:pt idx="1"><c:v>-3</c:v></c:pt><c:pt idx="2"><c:v>2</c:v></c:pt><c:pt idx="3"><c:v>3</c:v></c:pt></c:numLit></c:bubbleSize>'+sx).replace('<c:scatterStyle val="lineMarker"/>', '').replace('</c:ser>', '</c:ser>'+gx).replace('scatterChart', 'bubbleChart'))
add('bubble-3d-absent', bub(), 'second'); add('bubble-3d-false', bub('<c:bubble3D val="0"/>'), 'second')
add('bubble-negative-false', bub('<c:bubble3D val="0"/>', '<c:showNegBubbles val="0"/>'), 'second'); add('bubble-negative-true', bub('<c:bubble3D val="0"/>', '<c:showNegBubbles val="1"/>'), 'second')
add('wireframe-absent', space(surf.replace('<c:wireframe val="0"/>', '')), 'second')
ML = '<c:cat><c:multiLvlStrRef><c:f>Sheet1!$A$2:$B$5</c:f><c:multiLvlStrCache><c:ptCount val="4"/><c:lvl><c:pt idx="0"><c:v>a</c:v></c:pt><c:pt idx="1"><c:v>b</c:v></c:pt><c:pt idx="2"><c:v>c</c:v></c:pt><c:pt idx="3"><c:v>d</c:v></c:pt></c:lvl><c:lvl><c:pt idx="0"><c:v>One</c:v></c:pt><c:pt idx="2"><c:v>Two</c:v></c:pt></c:lvl></c:multiLvlStrCache></c:multiLvlStrRef></c:cat>'
for n, x in (('absent', ''), ('false', '<c:noMultiLvlLbl val="0"/>'), ('true', '<c:noMultiLvlLbl val="1"/>')): add('multi-level-'+n, space(bar([ser(0).replace(cat(), ML)], axes=catax(tail=x)+valax())), 'second')
add('data-table-empty', space(bar(s3, axes=catax()+valax()+'<c:dTable/>')), 'second')
add('trendline-flags-absent', space(bar([ser(0, before='<c:invertIfNegative val="0"/><c:trendline><c:trendlineType val="linear"/></c:trendline>')])), 'second')
add('error-bars-no-cap', space(bar([ser(0, before='<c:invertIfNegative val="0"/><c:errBars><c:errBarType val="both"/><c:errValType val="fixedVal"/><c:val val="1"/></c:errBars>')])), 'second')
add('label-flags-absent', space(bar([ser(0, before='<c:invertIfNegative val="0"/><c:dLbls><c:showVal val="1"/></c:dLbls>')])), 'second')
add('label-flags-group-only', space(bar([ser(0), ser(1)], lbl=lbls())), 'second')
far = '<c:dLbls><c:dLbl><c:idx val="1"/><c:layout><c:manualLayout><c:x val="0.2"/><c:y val="0.1"/></c:manualLayout></c:layout>'+''.join(f'<c:{f} val="{int(f=="showVal")}"/>' for f in FLAGS)+'</c:dLbl>'+lbls()[9:-10]+'%s</c:dLbls>'
for n, x in (('absent', ''), ('true', '<c:showLeaderLines val="1"/>')): add('leader-lines-moved-'+n, space(pie(ser(0, before=far % x))), 'second')
add('line-marker-none', space(line([ser(k, before='<c:marker><c:symbol val="none"/></c:marker>', after='<c:smooth val="0"/>') for k in range(3)])), 'second')
add('blanks-gap', space(line([ser(0, v=gapv, after='<c:smooth val="0"/>')])), 'second')
add('axis-crosses-absent', space(bar(s3, axes=(catax()+valax()).replace('<c:crosses val="autoZero"/>', ''))), 'second')
add('legend-pos-absent', space(bar(s3), legend='<c:legend><c:overlay val="0"/></c:legend>'), 'second')

# third round: a theme whose fills, lines and effects tell which entry of the format scheme a style uses, on a colored slide
def sty(n): return f'<c:style val="{n}"/>'
UD = [ser(0, v=(4, 2, 3, 5)), ser(1, v=(6, 5, 7, 8)), ser(2, v=(2, 5, 6, 1))]
BIGMK = lambda k: '<c:marker><c:symbol val="auto"/><c:size val="30"/></c:marker>'
for st in (1, 2, 3, 9, 10, 11, 17, 18, 25, 26, 33, 34, 35, 41, 42, 43):
    add(f'theme-bar-{st}', space(bar(s3), style=sty(st)), 'theme')
    if st in (2, 9, 10, 18, 26, 33, 34, 35, 41, 42):
        add(f'theme-line-{st}', space(line([ser(k, v=(k+1,)*4, after='<c:smooth val="0"/>') for k in range(3)]), style=sty(st)), 'theme')
        add(f'theme-structure-{st}', space(line(UD, mid=updown, axes=catax()+valax()), style=sty(st)), 'theme')
        add(f'theme-extras-{st}', space(bar([ser(0, before='<c:invertIfNegative val="0"/><c:trendline><c:trendlineType val="linear"/><c:dispRSqr val="0"/><c:dispEq val="0"/></c:trendline><c:errBars><c:errBarType val="both"/><c:errValType val="fixedVal"/><c:noEndCap val="0"/><c:val val="1"/></c:errBars>'), ser(1, v=(4, -2, 3, -4))], axes=catax()+valax(grid='<c:majorGridlines/><c:minorGridlines/>')+DT), title=T3, atd='<c:autoTitleDeleted val="0"/>', legend=LEG, style=sty(st)), 'theme')
for st in (2, 34, 42): add(f'theme-walls-{st}', space(bar(s3).replace('barChart>', 'bar3DChart>'), style=sty(st)), 'theme')
for st in (2, 10, 34): add(f'theme-pie-{st}', space(pie(ser(0)), style=sty(st)), 'theme')
for st in (41, 33): add(f'style-{st}-14', flat(14, st), 'third')
add('style-2-index-gap', space(bar([ser(0, v=(1,), idx=0), ser(1, v=(1,), idx=9), ser(2, v=(1,), idx=20)], gap='<c:gapWidth val="100"/>'), style=sty(2)), 'third')
add('style-3-index-gap', space(bar([ser(0, v=(1,), idx=0), ser(1, v=(1,), idx=9), ser(2, v=(1,), idx=20)], gap='<c:gapWidth val="100"/>'), style=sty(3)), 'third')
add('style-3-two-groups', space('<c:barChart><c:barDir val="col"/><c:grouping val="clustered"/><c:varyColors val="0"/>'+ser(0)+ser(1)+AX+'</c:barChart><c:lineChart><c:grouping val="standard"/><c:varyColors val="0"/>'+ser(2)+'<c:marker val="1"/>'+AX+'</c:lineChart>'+catax()+valax(), style=sty(3)), 'third')
add('style-3-pie', space(pie(ser(0)), style=sty(3)), 'third')
add('style-3-doughnut-two', space(pie(ser(0)+ser(1, n=5), name='doughnutChart', tail='<c:holeSize val="50"/>'), style=sty(3)), 'third')
add('style-3-surface', space(surf, style=sty(3), legend=LEG), 'third')
add('markers-large', space(line([ser(k, v=(k+1,)*4, before=BIGMK(k), after='<c:smooth val="0"/>') for k in range(12)])), 'third')
add('markers-large-variants', space(line([ser(k, v=(k+1,)*4, before='<c:marker><c:symbol val="circle"/></c:marker>', after='<c:smooth val="0"/>') for k in range(3)])), 'third')
add('of-pie', space('<c:ofPieChart><c:ofPieType val="pie"/><c:varyColors val="1"/>'+ser(0, n=8)+'<c:gapWidth val="100"/><c:serLines/></c:ofPieChart>', legend=LEG), 'third')
add('area-three', space('<c:areaChart><c:grouping val="standard"/><c:varyColors val="0"/>'+''.join(s3)+AX+'</c:areaChart>'+catax()+valax(), legend=LEG), 'third')
add('dates-group', space(bar([ser(0).replace(cat(), dates)], axes=catax()+valax())), 'third')
add('title-rich-no-default', space(bar(s3), title=T, atd='<c:autoTitleDeleted val="0"/>'), 'third')
# fourth round: the same with a format scheme of plain fills and lines, for the colors of the structure
for st in [r*8+c for r in range(6) for c in (1, 2, 3, 4)]:
    add(f'plain-structure-{st}', space(line(UD, mid=updown, axes=catax()+valax(grid='<c:majorGridlines/><c:minorGridlines/>')), style=sty(st)), 'plain')
    if st % 8 != 4: add(f'plain-extras-{st}', space(bar([ser(0, before='<c:invertIfNegative val="0"/><c:trendline><c:trendlineType val="linear"/><c:dispRSqr val="0"/><c:dispEq val="0"/></c:trendline><c:errBars><c:errBarType val="both"/><c:errValType val="fixedVal"/><c:noEndCap val="0"/><c:val val="1"/></c:errBars>'), ser(1, v=(4, -2, 3, -4))], axes=catax()+valax(grid='')+DT), title=T3, atd='<c:autoTitleDeleted val="0"/>', style=sty(st)), 'plain')
    if st % 8 == 2: add(f'plain-walls-{st}', space(bar(s3, axes=catax()+valax(grid='')).replace('barChart>', 'bar3DChart>'), view='<c:view3D><c:rotX val="0"/><c:rotY val="0"/><c:rAngAx val="1"/></c:view3D>', style=sty(st)), 'plain')
for st in (1, 41): add(f'plain-gray-{st}', flat(6, st), 'plain')

# elements without val in a file of PowerPoint 2007, and the options of pictures
NV = [('smooth', space(line([ser(0, after='<c:smooth/>')]))), ('rounded', space(bar(s3), rc='<c:roundedCorners/>', sppr=LN)), ('overlay', space(bar(s3), legend='<c:legend><c:legendPos val="r"/><c:overlay/></c:legend>')),
      ('delete', space(bar(s3, axes=catax(d='<c:delete/>')+valax(d='<c:delete/>')))), ('title-deleted', space(bar([ser(0)]), atd='<c:autoTitleDeleted/>'))]
for n, x in NV: add('no-val-'+n, x, 'noval'); add('no-val-2007-'+n, x, 'noval2007')
BL = '<c:spPr><a:blipFill><a:blip r:embed="rId1"/><a:stretch><a:fillRect/></a:stretch></a:blipFill></c:spPr><c:invertIfNegative val="0"/>'
for n, x in (('absent', ''), ('no-front', '<c:pictureOptions><c:applyToFront val="0"/></c:pictureOptions>'), ('empty', '<c:pictureOptions/>'), ('stack', '<c:pictureOptions><c:pictureFormat val="stack"/></c:pictureOptions>'), ('none', '<c:pictureOptions><c:applyToFront val="0"/><c:applyToSides val="0"/><c:applyToEnd val="0"/></c:pictureOptions>')):
    add('picture-options-'+n, space(bar([ser(0, before=BL+x)]).replace('barChart>', 'bar3DChart>')), 'noval', image=True)
# label positions: each in its own deck, because an invalid one can stop the file from opening
G3 = lambda s: s.replace('barChart>', 'bar3DChart>')
P = 'bestFit b ctr inBase inEnd l outEnd r t'.split()
def grp(kind, p):
    L = lbls(pos=p); inv = '<c:invertIfNegative val="0"/>'
    if kind == 'bar': return bar([ser(0, before=inv+L)])
    if kind == 'bar-stacked': return bar([ser(0, before=inv+L), ser(1)], grouping='<c:grouping val="stacked"/>', gap='<c:gapWidth val="150"/><c:overlap val="100"/>')
    if kind == 'bar-3d': return G3(bar([ser(0, before=inv+L)]))
    if kind == 'line': return line([ser(0, before=L)])
    if kind == 'pie': return pie(ser(0, before=L))
    if kind == 'pie-3d': return pie(ser(0, before=L), name='pie3DChart')
    if kind == 'of-pie': return '<c:ofPieChart><c:ofPieType val="pie"/><c:varyColors val="1"/>'+ser(0, before=L)+'<c:gapWidth val="100"/><c:serLines/></c:ofPieChart>'
    if kind == 'doughnut': return pie(ser(0, before=L), name='doughnutChart', tail='<c:firstSliceAng val="0"/><c:holeSize val="50"/>')
    if kind == 'area': return f'<c:areaChart><c:grouping val="standard"/><c:varyColors val="0"/>{ser(0, before=L)}{AX}</c:areaChart>'+catax()+valax()
    if kind == 'radar': return f'<c:radarChart><c:radarStyle val="marker"/><c:varyColors val="0"/>{ser(0, before=L)}{AX}</c:radarChart>'+catax()+valax()
    if kind == 'scatter': return XY('lineMarker', '').replace('<c:xVal>', L+'<c:xVal>')
    if kind == 'bubble': return XY('lineMarker', '<c:bubbleSize><c:numLit><c:ptCount val="1"/><c:pt idx="0"><c:v>1</c:v></c:pt></c:numLit></c:bubbleSize>').replace('<c:xVal>', L+'<c:xVal>').replace('<c:scatterStyle val="lineMarker"/>', '').replace('scatterChart', 'bubbleChart')
for kind in 'bar bar-stacked bar-3d line pie pie-3d of-pie doughnut area radar scatter bubble'.split():
    for p in P: add(f'position-{kind}-{p}', space(grp(kind, p)), f'pos-{kind}-{p}')

if __name__ == '__main__':
    out = sys.argv[1]; decks = {}
    for f in F:
        if f['deck'] == 'lines': f['deck'] = 'l-'+f['id']
        if f['deck'] == 'cx': f['deck'] = f['id']
    for f in F: decks.setdefault(f['deck'], []).append(f)
    src = zipfile.ZipFile(out+'/blank.pptx'); parts = {n: src.read(n) for n in src.namelist()}
    slide, rels = parts.pop('ppt/slides/slide1.xml').decode(), parts.pop('ppt/slides/_rels/slide1.xml.rels').decode()
    C = 'http://schemas.openxmlformats.org/drawingml/2006/chart'; R = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships'
    for d, fs in decks.items():
        p = dict(parts); ct = p['[Content_Types].xml'].decode(); pr = p['ppt/presentation.xml'].decode(); prr = p['ppt/_rels/presentation.xml.rels'].decode()
        for i, f in enumerate(fs, 1):
            g = f'<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id="2" name="{f["id"]}"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x="0" y="0"/><a:ext cx="12192000" cy="6858000"/></p:xfrm><a:graphic><a:graphicData uri="{C}"><c:chart xmlns:c="{C}" r:id="rId90"/></a:graphicData></a:graphic></p:graphicFrame>'
            ex = f.get('cx'); part = f'chartEx{i}' if ex else f'chart{i}'; X = 'http://schemas.microsoft.com/office/drawing/2014/chartex'
            if ex: g = '<mc:AlternateContent xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"><mc:Choice xmlns:cx1="http://schemas.microsoft.com/office/drawing/2015/9/8/chartex" Requires="cx1">'+g.replace(f'uri="{C}"', f'uri="{X}"').replace(f'<c:chart xmlns:c="{C}"', f'<cx:chart xmlns:cx="{X}"')+'</mc:Choice><mc:Fallback><p:sp><p:nvSpPr><p:cNvPr id="2" name="fallback"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="100" cy="100"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></p:spPr></p:sp></mc:Fallback></mc:AlternateContent>'
            p[f'ppt/slides/slide{i}.xml'] = slide.replace('</p:spTree>', g+'</p:spTree>').encode()
            p[f'ppt/slides/_rels/slide{i}.xml.rels'] = rels.replace('</Relationships>', f'<Relationship Id="rId90" Type="{"http://schemas.microsoft.com/office/2014/relationships/chartEx" if ex else R+"/chart"}" Target="../charts/{part}.xml"/></Relationships>').encode()
            p[f'ppt/charts/{part}.xml'] = ('<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'+f['chart']).encode()
            add_ct = f'<Override PartName="/ppt/charts/{part}.xml" ContentType="{"application/vnd.ms-office.chartex+xml" if ex else "application/vnd.openxmlformats-officedocument.drawingml.chart+xml"}"/>'
            if f.get('image'):
                import zlib, struct
                ch = lambda t, b: struct.pack('>I', len(b))+t+b+struct.pack('>I', zlib.crc32(t+b))
                p['ppt/media/obs.png'] = b'\x89PNG\r\n\x1a\n'+ch(b'IHDR', struct.pack('>IIBBBBB', 2, 2, 8, 2, 0, 0, 0))+ch(b'IDAT', zlib.compress(b'\0\xff\0\0\0\xff\0\0\0\0\xff\xff\xff\0'))+ch(b'IEND', b'')
                p[f'ppt/charts/_rels/chart{i}.xml.rels'] = f'<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="{R}/image" Target="../media/obs.png"/></Relationships>'.encode()
                if 'Extension="png"' not in ct: ct = ct.replace('<Default ', '<Default Extension="png" ContentType="image/png"/><Default ', 1)
            if f.get('shapes'):
                p[f'ppt/charts/_rels/chart{i}.xml.rels'] = f'<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="{R}/chartUserShapes" Target="../drawings/drawing{i}.xml"/></Relationships>'.encode()
                p[f'ppt/drawings/drawing{i}.xml'] = f'<c:userShapes xmlns:c="{C}" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"><cdr:relSizeAnchor xmlns:cdr="http://schemas.openxmlformats.org/drawingml/2006/chartDrawing"><cdr:from><cdr:x>0.5</cdr:x><cdr:y>0.5</cdr:y></cdr:from><cdr:to><cdr:x>0.75</cdr:x><cdr:y>0.75</cdr:y></cdr:to><cdr:sp><cdr:nvSpPr><cdr:cNvPr id="2" name="Box"/><cdr:cNvSpPr/></cdr:nvSpPr><cdr:spPr><a:xfrm><a:off x="100000" y="100000"/><a:ext cx="500000" cy="500000"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val="FF00FF"/></a:solidFill></cdr:spPr></cdr:sp></cdr:relSizeAnchor></c:userShapes>'.encode()
                add_ct += f'<Override PartName="/ppt/drawings/drawing{i}.xml" ContentType="application/vnd.openxmlformats-officedocument.drawingml.chartshapes+xml"/>'
            if i > 1:
                add_ct += f'<Override PartName="/ppt/slides/slide{i}.xml" ContentType="application/vnd.openxmlformats-officedocument.presentationml.slide+xml"/>'
                pr = pr.replace('</p:sldIdLst>', f'<p:sldId id="{1000+i}" r:id="rId{1000+i}"/></p:sldIdLst>')
                prr = prr.replace('</Relationships>', f'<Relationship Id="rId{1000+i}" Type="{R}/slide" Target="slides/slide{i}.xml"/></Relationships>')
            ct = ct.replace('</Types>', add_ct+'</Types>')
        p['[Content_Types].xml'] = ct.encode(); p['ppt/presentation.xml'] = pr.encode(); p['ppt/_rels/presentation.xml.rels'] = prr.encode()
        if d == 'noval2007':
            import re
            p['docProps/app.xml'] = re.sub('<AppVersion>.*?</AppVersion>', '<AppVersion>12.0000</AppVersion>', p['docProps/app.xml'].decode()).encode()
        if d in ('theme', 'plain'):
            import re
            G = lambda c, n: f'<a:effectStyle><a:effectLst><a:glow rad="{n}"><a:srgbClr val="{c}"/></a:glow></a:effectLst></a:effectStyle>'
            FS = '<a:fmtScheme name="Test"><a:fillStyleLst>'+''.join(f'<a:solidFill>{c}</a:solidFill>' for c in ('<a:schemeClr val="phClr"/>', '<a:srgbClr val="00C000"/>', '<a:srgbClr val="C000C0"/>'))+'</a:fillStyleLst><a:lnStyleLst>'+''.join(f'<a:ln w="{w}"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:ln>' for w in (25400, 50800, 101600))+'</a:lnStyleLst><a:effectStyleLst>'+G('FF0000', 63500)+G('0000FF', 63500)+G('FFFF00', 63500)+'</a:effectStyleLst><a:bgFillStyleLst>'+'<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>'*3+'</a:bgFillStyleLst></a:fmtScheme>'
            if d == 'plain': FS = re.sub('<a:srgbClr val=.(00C000|C000C0).?/>', '<a:schemeClr val=\"phClr\"/>', re.sub('<a:effectLst>.*?</a:effectLst>', '<a:effectLst/>', FS)).replace('=\\"', '=\"')
            for n in p:
                if n.startswith('ppt/theme/'):
                    x = re.sub('(?s)<a:fmtScheme.*?</a:fmtScheme>', FS, p[n].decode())
                    for a, b in (('dk1', '102040'), ('lt1', 'E0F0D0'), ('dk2', '404000'), ('lt2', 'F0C0C0')): x = re.sub(f'(?s)<a:{a}>.*?</a:{a}>', f'<a:{a}><a:srgbClr val="{b}"/></a:{a}>', x)
                    p[n] = x.encode()
                if re.match(r'ppt/slides/slide\d+\.xml', n): p[n] = re.sub(r'(<p:cSld[^>]*>)', r'\1<p:bg><p:bgPr><a:solidFill><a:srgbClr val="00FFFF"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>', p[n].decode()).encode()
        with zipfile.ZipFile(f'{out}/{d}.pptx', 'w', zipfile.ZIP_DEFLATED) as z:
            for n, b in p.items(): z.writestr(n, b)
    json.dump([{k: f[k] for k in ('id', 'deck', 'chart')} for f in F], open(out+'/fixtures.json', 'w'), indent=1)
    print(len(F), len(decks))
