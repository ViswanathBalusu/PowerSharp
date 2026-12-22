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

## Header of the drawing part

**Rule (SR-SMA-107).** In the same decks PowerPoint writes `dsp:nvGrpSpPr` with `<dsp:cNvPr id="0" name=""/><dsp:cNvGrpSpPr/>`, an empty `dsp:grpSpPr`, and `<dsp:cNvPr id="0" name=""/>` in every shape.
