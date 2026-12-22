# Positions of the built-in SmartArt layouts

Where PowerPoint 16.0 build 20625 puts the shapes of its layouts. The definitions in `src/PowerSharp/SmartArt/Library/Layouts` are written from these files, and the engine is checked against them (TR-SMA-005). `tools/SmartArtIdentity/LayoutOracle.cs` writes them; its first lines have the commands.

Each file has the cases of one layout:

| Field | Meaning |
|---|---|
| `name` | Name of the case |
| `frame` | Offset and size of the frame on the slide, in EMU |
| `nodes` | The nodes: a text, or an object with `text`, `nodes` and `assistant` |
| `reversed` | The direction is right to left (`dir` = `rev`) |
| `branch` | The branch style (`std`, `hang`, `l`, `r`, `init`) of the node with this number, counted in pre-order from 1 |
| `shapes` | The shapes in drawing order |

Each shape has its style label, geometry, adjust values, box, rotation, text box, body properties and paragraphs as in the drawing part. A connector has the geometry `custom` and its `path`: `M` moves, `L` draws, with points in EMU from the corner of the box. Boxes are x, y, width and height in EMU from the corner of the frame. Colors use `simple1` and `accent1_2` and are not recorded here.

The names that PowerPoint's definitions give their shapes are left out on purpose ([docs/smartart/authoring.md](../../../docs/smartart/authoring.md)).

The fonts are those of the Office theme (Calibri), so font sizes and everything that depends on them hold for a computer that has them.
