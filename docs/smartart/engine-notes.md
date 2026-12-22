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

## Differences from the standard

**Rule (SR-SMA-126).** None found so far. PowerPoint opens definition parts that follow ECMA-376 part 1 clause 21.4 and writes their content back unchanged (`smartart-row`, `smartart-pictures`). In the data part it adds `phldr="1"` to the properties of the document point, presentation points with their connections, and the extension above, all of which the standard allows.
