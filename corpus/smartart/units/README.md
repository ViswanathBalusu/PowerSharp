# SmartArt units

Diagrams that show the units of layout definitions and of custom placement ([engine notes](../../../docs/smartart/engine-notes.md#units)). The layout definitions are ours, written from ECMA-376 part 1 clause 21.4.

| File | Holds |
|---|---|
| `lengths.json` | Lengths, font sizes and references between them |
| `placement.json` | The `cust*` attributes of presentation points, in rows, circles, lines that break and free layouts |

Each case has a name, the size of the frame in EMU, the nodes, the root layout node of its definition (in the diagram namespace, `r:` for relationships) and the shapes that PowerPoint 16.0 build 20625 drew, in z-order: geometry, box (x, y, width, height in EMU from the corner of the frame), rotation in degrees and the font sizes of text without and with a bullet. `custom` lists the attributes, for the item with this name and number in the presentation tree.

`tools/SmartArtIdentity/EngineObservations.cs` makes the decks again and compares them; its first lines have the commands. The first decks are not kept, because PowerPoint had put definitions of its own into some of their slides. Decks never go into git.

Font sizes hold for a computer that has Calibri.
