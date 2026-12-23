# SmartArt engine notes

Observed behaviour of PowerPoint that ECMA-376 leaves open or states differently, with the file that shows it ([spec 18](../spec/18-smartart.md)). Every entry comes from a deck that the PowerSharp team made with PowerPoint.

## Origin of the drawing coordinates

**Rule (SR-SMA-102).** The transforms in the drawing part are in EMU in the coordinate space of the frame, whose origin is the top-left corner of the frame.

**Evidence.** The decks `smartart-position-1` to `smartart-position-4` ([corpus/smartart/positions](../../corpus/smartart/positions/README.md)) hold the same diagram in frames of 6,096,000 by 4,064,000 EMU. PowerPoint 16.0 build 20625 wrote identical shape and text transforms in all four:

| Deck | Frame offset | First shape: offset, size |
|---|---|---|
| `smartart-position-1` | 0, 0 | 2,976, 507,999; 2,030,015 by 3,048,000 |
| `smartart-position-2` | 1,524,000, 1,397,000 | the same |
| `smartart-position-3` | 6,096,000, 2,794,000 | the same |
| `smartart-position-4` | -3,048,000, 4,826,000 | the same |

**Check.** `tests/PowerSharp.Conformance/SmartArt/DrawingCoordinateTests.cs`.

## Form of the drawing part

**Rule (SR-SMA-107).** PowerPoint 16.0 build 20625 writes in every drawing part:

| Where | Form |
|---|---|
| `dsp:spTree` | `dsp:nvGrpSpPr`, `dsp:grpSpPr`, then only `dsp:sp`; no group inside |
| `dsp:nvGrpSpPr` | `<dsp:cNvPr id="0" name=""/><dsp:cNvGrpSpPr/>` |
| `dsp:grpSpPr` | empty: no transform, no attribute |
| `dsp:nvSpPr` of every shape | `<dsp:cNvPr id="0" name=""/><dsp:cNvSpPr/>` |
| `dsp:sp/@modelId` | the GUID of the presentation point, in braces |
| Children of `dsp:sp` | `dsp:nvSpPr`, `dsp:spPr`, `dsp:style`; a shape for text has `dsp:txBody` and `dsp:txXfrm` as well |
| Images | `a:blip/@r:embed`, a relationship of the drawing part, which has its own `.rels` |
| Extension lists | none, neither in the shapes nor in the tree nor in `dsp:drawing` |
| Connectors | a `dsp:sp` with an arrow geometry, no connector element |

**Evidence.** `smartart-row`, `smartart-position-1` to `smartart-position-4`, and `smartart-pictures` ([corpus/smartart/pictures](../../corpus/smartart/pictures/README.md)) for images, connectors and a turned shape.

**Check.** `tests/PowerSharp.Conformance/SmartArt/DrawingConventionTests.cs`, for the decks and for a drawing that PowerSharp writes.

## Link from the data part to the drawing

**Rule (SR-SMA-122).** The extension of the data part is `<dsp:dataModelExt relId="…" minVer="http://schemas.openxmlformats.org/drawingml/2006/diagram"/>` under the extension URI `http://schemas.microsoft.com/office/drawing/2008/diagram`. `relId` names a relationship of the slide, not of the data part.

**Evidence.** The same decks.

## What PowerPoint does with the drawing part

**Rule (FR-SMA-204).** The data model decides. PowerPoint lays a diagram out from its data part when it opens the file, and writes a new drawing part when it saves:

| Edit made by PowerSharp, then opened in PowerPoint 16.0 build 20625 | Result |
|---|---|
| Text of a node changed, node with a child added, nodes of the picture diagram changed; saved without a drawing part | Opens; the slide shows the edit, and the saved file has a drawing with it |
| Clone of a diagram edited beside the original; diagram imported into a new deck and edited | Opens; both show their own text |
| Only the text of a shape in the drawing part changed | Opens; the slide shows the text of the data part, and the edit is gone after a save |

An edit of the cached drawing therefore reaches only programs that draw the cache. To change a diagram for PowerPoint, change its data model.

**Evidence.** Measured on 2026-12-22 with copies of `smartart-row` and `smartart-pictures` that PowerSharp had edited and saved, through automation without alerts; the copies are not kept.

## How PowerPoint builds the presentation points

Spec 18 [section 6.3](../spec/18-smartart.md#63-presentation-tree-builder) and [section 6.4](../spec/18-smartart.md#64-hidden-nodes) state the rules; this section says which diagram shows each one. The decks `smartart-build-select`, `smartart-build-branch` and `smartart-build-link` ([corpus/smartart/build](../../corpus/smartart/build/README.md)) hold 89 diagrams, each with a layout definition written to show one rule. The name of a case is the end of the definition's unique ID, `urn:powersharp:layout/<case>`. Measured with PowerPoint 16.0 build 20625.

| Rule | Cases |
|---|---|
| An iteration has one step for each axis; missing entries of the other lists are the defaults of the schema; no axis selects nothing | `r9-len`, `r9-steps`, `r2-of_axisnone` |
| Axes give document order; `follow` and `preced` stay below the parent; the picks of all points are concatenated with repetitions | `r2-anc1`, `r2-anc2`, `r9-prevd`, `r2-sel1`, `r9-sel3` |
| `cnt` bounds the places, not the number of picks; `st` = 0 and `step` = 0 count as 1 | `r10-win`, `r2-sel2`, `r2-sel4` |
| `nonNorm` is an assistant, `nonAsst` a normal node; neither is a transition | `r4-filt`, `r4-filt2`, `r9-org` |
| One instance per layout node and point; a second one ends the loops around it | `r1-prec1`, `r1-refdef`, `r1-refbefore4`, `r2-brk1` to `r2-brk7`, `r5-ab1` to `r5-ab4`, `r6-ab6`, `r8-ab7`, `r8-ab8` |
| `presOf` works only with a shape type other than `none`; the last one counts; the root always shows the document point | `r2-of_noshape` and the other `r2-of_…`, `r1-twoof`, `r1-rootof2`, `r1-rootof3`, `r3-ofdup`, `r4-late` |
| Style labels, their index and count, hidden geometry | `r4-lbl1`, `r4-lbl2`, `r5-sty2`, `r6-sty1`, `r8-asst`, `r10-hide` |
| Functions of conditions | `r3-pos1` to `r3-pos4`, `r4-pos5`, `r4-cnt1`, `r4-cnt2`, `r4-dep1` to `r4-dep3`, `r5-md`, `r4-ops` |
| Layout variables and tokens as numbers | `r5-var_def`, `r5-var_nov`, `r5-var_set`, `r5-var_scope`, `r5-var_tok`, `r8-tok_true`, `r8-tok_hang`, `r8-tok_norm` |
| Kept points: variables stay as they are in the file, whatever the definition says now | `r7-rootrev`, `r7-itemvars`, `r7-newvar`, `r7-dropvar` |
| A node is hidden without a `presOf` link to an instance with the algorithm `tx` | every case; the alternative text of its frame lists the nodes that PowerPoint's object model calls hidden |

The uniqueness rule explains two things that look like faults of an axis. `ch precedSib` selects the preceding siblings of every child, so the first node comes again for the third child, and a layout node inside the loop ends it there. A `forEach` that a `ref` expanded before finds all of its instances made and makes nothing.

**What a save drops.** PowerPoint writes no `dgm:t` for a hidden node (all nodes of `r3-pos1`), although its object model still has the text while the file is open. PowerSharp keeps it.

**Definitions that PowerPoint does not accept.** It lays the diagram out with a layout of its own when two layout nodes or two loops have the same name, a layout node has no `alg`, or an `if` has a `val` that `ST_FunctionValue` does not allow. A layout node below the root with the document point as its context and a `presOf` that selects it makes PowerPoint save a damaged tree. These cases are in no deck.

**Check.** `tests/PowerSharp.Tests/SmartArt/Presentation/PowerPointTreeTests.cs` builds the points of every diagram, once with the points of the file kept and once without them, and compares names, order, links, style numbers, variables and IDs.

## Facts from the library definitions

Found while the first layouts and styles of the library were written ([authoring.md](authoring.md)), with PowerPoint 16.0 build 20625. The observations are in [corpus/smartart/oracle](../../corpus/smartart/oracle/README.md) and [corpus/smartart/observations](../../corpus/smartart/observations/README.md).

- **Color lists.** `repeat` takes the colors in turn, `cycle` goes to the last color and back, and `span` goes to the last color. PowerPoint interpolates hue, saturation, luminance and alpha linearly in HSL of the sRGB values, by signed differences, and ignores `hueDir`. It writes the result as offsets from the lower of the two colors.
- **Text colors** are not in the drawing part. PowerPoint applies them from the colors definition when it shows the diagram.
- **The scene of a quick style** (`dgm:scene3d` below `dgm:styleDef`) is not in the drawing part either.
- **`alignOff`** of `hierRoot` is a fraction of the width of the root box, not a length.
- **`bendDist`** of a connector is an absolute distance from the end that `bendPt` names. With `op="equ"` it follows the boxes when they shrink to fit; without it the value from before the shrinking stays. An organization chart shows it: its elbows are 0.105 box widths above the reports, also where assistants make the way longer.
- **The children of `hierRoot`** come in the order box, reports, assistants.
- **Branch styles.** `l` and `r` keep their side when the diagram is reversed (`mid-left-rev`, `mid-right-rev` of `OrganizationChart.json`).
- **More definitions that PowerPoint does not accept.** It also uses its own layout when a loop has the name of a layout node, when names repeat in different branches of a `choose`, and when a constraint refers to a value of another node that no earlier constraint of the same list sets.
- **Identifiers.** A definition that is not PowerPoint's own text but has a built-in identifier is used as it is. PowerPoint reports and saves the identifier with the suffix `#1`.

## Units

**Rule (FR-SMA-157, FR-SMA-183).** Measured with PowerPoint 16.0 build 20625 on definitions of our own; spec 18 section 13, questions 2 and 3.

| Value | Unit | Cases |
|---|---|---|
| Lengths in `dgm:constr@val` and `dgm:rule@val` (`w`, `h`, `l`, `sibSp`, `diam`, `begPad`, …) | millimeters | `l1fromL`: 30 by 20 give 1,080,000 by 720,000 EMU |
| `primFontSz`, `secFontSz`, `lMarg`, `tMarg`, `rMarg`, `bMarg` | points | `l71` |
| A reference from one to the other | the number is copied without a conversion | `r5`, `r6`, `r10`: a height of 1.2 times 36 pt is 43.2 mm |
| `custScaleX`, `custScaleY`, `custLinFactX`, `custLinFactY`, `custLinFactNeighborX`, `custLinFactNeighborY`, `custRadScaleRad` | 100,000 is 100 % | `sx`, `ox`, `nx`, `cr` |
| `custRadScaleInc` | 100,000 is the angle between two children | `ci`, `ci2`, `ci3` |
| `custSzX`, `custSzY` | EMU | `zx`, `zy` |
| `custAng` | 1/60,000 degree | `ang` |

**Evidence.** The definitions, nodes, attributes and drawn shapes in [corpus/smartart/units](../../corpus/smartart/units/README.md), from which `tools/SmartArtIdentity/EngineObservations.cs` makes the decks again.

**Check.** `LayoutUnitsTests` and `CustomPlacementTests` in `tests/PowerSharp.Rendering.Tests/SmartArt`.

## Custom placement

**Rule (FR-SMA-183).** Measured with PowerPoint 16.0 build 20625 (`units/placement`).

- A fixed size replaces the size, and the scale multiplies it. Both work before the children are placed, so the neighbors make room.
- The two kinds of linear factors add up. They count in sizes of the shape without its own scale, move the shape and what is in it after the layout, and stop at the edge of the frame.
- In a `cycle` the neighbor factors have no effect. The radial scale multiplies the distance from the center, and the increment turns the shape along the circle.
- The angle adds to that of the layout. Mirrored shapes keep their place.

## Layout of the diagram

**Rules (FR-SMA-152 to FR-SMA-159, FR-SMA-170 to FR-SMA-182).** ECMA-376 names the parameters and values but not what a consumer makes of them. The following was measured with PowerPoint 16.0 build 20625. The observations are in [corpus/smartart/engine](../../corpus/smartart/engine/README.md); each file there belongs to the test class of the same name.

**Constraints** (`constraints.json`)

- A constraint of an ancestor comes before one of the item itself, and the nearest ancestor that has one wins. In one list the last one wins. The bounds of the item (`lte`, `gte`) and an `equ` with a reference work on the result.
- A bound without a reference has no effect.
- `equ` without a reference gives way to a plain value of the same list. The members get the same length only when something changes one of them: heights that rules made grow go to the greatest, font sizes to the smallest.
- A reference reads the declared size of an item, before the container scales it. The size of the item that declares the constraint is the one that it was given.
- Without a constraint: a width or height is 100 mm in a flow and the size of the box in a `composite`; `primFontSz` is 36, `secFontSz` 0.78 of it; margins are 0.56 of the font size; `begPad` is 0.22 and `endPad` 0.25 of `connDist`; `pyraAcctRatio` is 0.33, also for a pyramid without accents.

**Rules** (`rules.json`)

- The rules run one after the other while the text does not fit. A font size goes to the greatest whole number that fits. A length doubles until the text fits and is halved back until at most 2 % is left.
- A rule with only a factor replaces the factor of the constraint, and has no effect on a value without a reference.
- A container with rules for lengths of its children uses them only when the row does not fit.

**Algorithms** (`composite.json`, `linear.json`, `snake.json`, `cycle.json`, `pyramid.json`)

- `composite`: `l`, `t`, `w`, `h` win over `r` and `b`. A child that goes over the box is scaled in each direction alone; it is not cut.
- `lin`, `snake` and `cycle` look for the scale by halving and stop when at most 0.3 mm of the box is free. That is why a row that fills its frame begins 2,976 EMU or so from the edge.
- `snake` takes the number of lines that comes from this search. A full line alone does not end it.
- `pyra`: levels without a height are 100 mm high and shrink to the box. `linDir` `fromT` turns the pyramid upside down, and `txDir` tells whether the first level is at the top.
- A root with a size of its own is in the corner of the frame. The rest of the content is aligned by its algorithm.
- `cycle` with `rotPath` `alongPath` turns each child by its angle.

**Reversal** (`reversal.json`). The variable `dir` has no effect of its own: the definition asks for it in a `dgm:if` and chooses `linDir`, `grDir` or a negative `spanAng`. An engine that mirrored as well would undo that. `dgm:alg/@rev` is a revision number in the schema (an unsigned integer) and does not reverse anything.

**Hierarchies** (`hierarchy.json`; cases `root-`, `child-`, `aide-` and `line-`)

- `hierRoot` stacks its box, the assistants and the reports, `sp` apart. A child block is the one of the assistants when it shows assistants, wherever it stands in the definition.
- `CtrCh` is the middle between the boxes of the first and the last child root, `CtrDes` that of all descendants. At an edge the root moves outward by `alignOff` times its size.
- Subtrees move together across the flow until their outlines are `sibSp` apart. Along the flow their bounding boxes count.
- With `secLinDir` the children go in pairs: `secSibSp` in the pair, `sibSp` between the pairs.
- A chart that is too large shrinks as a whole with its distances. The search ends at 0.1 % of the box.
- Connectors go from the box of the parent, or the item that `srcNode` names in its root, to the box of the child root.

**Connectors** (`routing.json`)

- Without `srcNode` and `dstNode` a connector takes the items before and after it that show data and have a shape. Connectors count as such items, with the place that a shape there would have, and after the last one comes the first. Between groups without `presOf` it therefore goes to other connectors, and has length 0 at the end of the list (`k-tx-0`, `g-def-none`). A connector of a `parTrans` goes from the parent to the child.
- A name that no item has counts as none. A connector is drawn only for a transition that it presents itself.
- Without `begPts` and `endPts`: left and right when the shapes stand beside each other or overlap by less than 2.54 mm across; else the side of one and the top or bottom of the other when a middle is beyond the edge of the other shape; else top and bottom. `auto` in the list is another thing: the point where the line between the centers leaves the shape.
- `radial` in a `cycle` is the point on its circle that is half the width of the shape away from the middle of the shape.
- `stra` in `1D` is a path, in `2D` an arrow whose height is the greater of `hArH` and the stem. Without arrowheads it is a rectangle as high as the stem. `bend` is a path in both, and its box is at least 91,440 EMU wide and high.
- `curve` and `longCurve` are half circles over the line between the points, clockwise and counterclockwise. The pads are lengths of the arc.
- Defaults: `stemThick` 0.6, `wArH` 0.5 and `hArH` 1 times `h`, each at least 0.1 mm; `bendDist` half of the way; `begPad` 0.22 and `endPad` 0.25 of it; no arrowhead at the begin and one at the end.

**Text** (`text.json`; cases `text-`, `turn-`, `fit-` and `child-`)

- A shape without bullets: anchored in the middle, centered, with `parTx…`, `txAnchorVert` and `txAnchorHorz`. A shape with a bullet: at the top and at the side where lines begin, with the parameters whose names end in `Ch`, in all of its paragraphs.
- Levels from the second on have bullets and the secondary font size. `stBulletLvl` 1 gives them to the first too and moves all by a level; 0, 2 and 3 are the same. The variable `bulletEnabled` is not needed.
- The indent of a level is a multiple of 57,150 EMU that grows with the font size. Lines have 90 % of their height, with 35 % after a paragraph and 15 % after one with a bullet.
- `txBlDir` `vert` sets `vert="vert"` and keeps the box and its margins.
- `autoTxRot` is `upr` without the parameter. Shape rotations of 0° to 45°, 135° to 225° and 315° to 360° keep the box of the text along the width, the others turn it by a quarter; 45° and 135° belong to the former. `grav` turns the text by 180° between 90° and 270° and leaves it at these two. The box of the text goes around the center of the shape with it.
- Lines are as high as the font says: ascender, descender and line gap of `hhea`, not the 1.2 of other slide text. Method: one, two and three lines without margins in boxes of 60, 77, 95 and 97 mm with a rule that shrinks the text, and the size that PowerPoint chose; the error is one point, 0.3 % to 1.7 %. The rule holds for Arial, Calibri, Cambria, Candara, Consolas, Constantia, Ebrima, Gabriola, Georgia, Impact, Segoe UI, Tahoma, Times New Roman, Trebuchet MS and Verdana. Courier New is 2.9 % higher (1.048 to 1.049 instead of 1.020 with the 90 %).
- Not measured: an alignment that the text of the node declares wins over the parameters; the text of a shape that `rotPath` turns is fitted as if the shape stood upright.

**Shapes** (`output.json`, `connectors.json`)

- A turned shape gets the largest rectangle that fits its box after the turn.
- A hidden shape (`hideGeom`) is drawn only when it is for the text of a node. A shape with one side of 0 is drawn, one with both sides of 0 is not.
- `chOrder` `t` puts the items below their container, the last first, and holds for everything inside.
- `zOrderOff` counts two places for each shape, one for the shape and one for its text. The shapes move one after the other.

**Known differences.** The engine gives other shapes than PowerPoint in these cases. Those with names from the corpus decks are in the list of `CorpusLayoutTests`.

| Case | What PowerPoint does | State |
|---|---|---|
| `r6-base`, `r7-rootrev`, `r7-itemvars`, `r7-newvar`, `r7-dropvar` | saved an empty drawing | nothing to compare |
| `r4-lbl1`, `r8-asst` | starts connectors for a child of the document, or for a parent in the same row, at other points | open |
| `r6-sty1` | other font sizes for text of several levels in transition shapes | open |
| `r9-org` | another place for `lin` with a `hierRoot` inside, in a `hierRoot` | open |
| `lin` in a `lin`, whose items have no height | gives the items the height of the root | open |
| Hierarchy for `ptType="none"` | uses a layout of its own | nothing to compare |
| `radial` outside of a `cycle` | another point | open |
| `curve` between large shapes that overlap in a `cycle` | another pair of sides | open |
| Text shown by an item whose algorithm is not `tx` | draws the text with a size | drawn with the size of the constraint; the size that PowerPoint chooses is not measured |
| `gte` against the width of the item itself | makes the width smaller | open |
| `equ` for widths of different size | gives all the first width once the row is scaled | open |
| `sp` items of different size in a `cycle` | share the circle by their sizes | open |
| `cycle` with a small span | does not let the radius grow without end | open |
| `chOrder` `t` or a negative `zOrderOff` on containers inside each other | another order | open |
| Font rules of the root for two groups of shapes | another size in some of them | open |
| Accents of `pyra` | did not accept a definition of ours that names its accent items | places follow ECMA-376, not measured |

**Check.** The observations in the test classes under `tests/PowerSharp.Rendering.Tests/SmartArt`, the decks of the corpus in `Oracle/CorpusLayoutTests.cs`, and the first layouts of the library in `Library/ListLayoutTests.cs` and `Library/ProcessLayoutTests.cs`, all within the tolerances of TR-SMA-005. The largest shift in the four layouts of the library is below 0.9 % of the frame.

## Differences from the standard

**Rule (SR-SMA-126).** None found so far. PowerPoint opens definition parts that follow ECMA-376 part 1 clause 21.4 and writes their content back unchanged (`smartart-row`, `smartart-pictures`). The section above lists definitions that it does not accept, one of which, a layout node without `alg`, the schema allows. In the data part it adds `phldr="1"` to the properties of the document point, presentation points with their connections, and the extension above, all of which the standard allows.
