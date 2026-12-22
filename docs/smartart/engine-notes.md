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
## Differences from the standard

**Rule (SR-SMA-126).** None found so far. PowerPoint opens definition parts that follow ECMA-376 part 1 clause 21.4 and writes their content back unchanged (`smartart-row`, `smartart-pictures`). The section above lists definitions that it does not accept, one of which, a layout node without `alg`, the schema allows. In the data part it adds `phldr="1"` to the properties of the document point, presentation points with their connections, and the extension above, all of which the standard allows.
