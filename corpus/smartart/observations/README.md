# Observed SmartArt colors and quick styles

What PowerPoint 16.0 build 20625 draws for its color styles and quick styles. The definitions in `src/PowerSharp/SmartArt/Library` are written from these files, and `ColorStyleTests` and `QuickStyleTests` compare them. `tools/SmartArtIdentity/ColorObservations.cs` writes the files; its first lines have the commands.

The probe diagram has a layout of our own with one shape for each of 49 style labels and each node.

## colors.json

`styles` has, for each color style and style label, the `fill` and `line` that the drawing contains, as the theme slot and its transforms: `accent1 shade=80000 hueOff=349283`. One value holds for every shape. Otherwise the member names are the numbers of nodes (1, 2, 3, 4, 7) and the lists have one value for each node. `scrgb 0 0 0` is the color of the probe's quick style: the color style gives none. `theme` has the theme of the probe deck, on which the offsets depend.

`text` has the color of the text, which PowerPoint does not write into the drawing. It was read from pictures of a filled glyph (U+2588), so it is a resolved color. Each member name has two colors: the first with the normal color map, the second with light and dark swapped and `accent6` (70AD47) as the font color of the quick style. `000000 000000` is therefore `dk1`, `000000 FFFFFF` is `tx1`, and a second color of `70AD47` means that the color style sets no text color.

## quickstyles.json

For each quick style and style label: the indexes into the theme (`line`, `fill`, `effect`), the font reference, and the 3D settings on one line. There is no `3d8` (Sunset Scene), because this build of PowerPoint does not know it.

The scene that turns a whole diagram (Brick, Flat, Metallic and Bird's Eye Scene) is not in the drawing. It was found by comparing pictures: slides with four nodes that PowerPoint exports are equal, pixel for pixel, with its own definition and with ours, for all 13 styles.

## definition-hashes.json

SHA-256 values of the normalized definitions that PowerPoint saves, for `ProvenanceTests`. `tools/SmartArtIdentity/DefinitionHashes.cs` writes them without showing a definition.
