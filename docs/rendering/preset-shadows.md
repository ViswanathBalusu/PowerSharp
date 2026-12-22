# Preset shadows

`a:prstShdw` names one of 20 shadows that no standard describes with numbers. PowerSharp draws each as one or two outer shadows (chapter 10 section 6.13, chapter 24 section 6.7.2) from a table that the PowerSharp team measured. The rendering reads it from the core library: `PresetShadowTable`.

## Method (ADR-0006 section 4, T10.03.07)

The deck `preset-shadows.pptx`, written by `tools/corpus-decks/GeneratePresetShadowDeck.cs`, has one slide for each preset. It shows six shapes with the preset (offset, turned, flipped, half transparent, without attributes, outlined) and beside each of them its twin with the outer shadows of the table. PowerPoint 16.0 build 20625 (32-bit, Office Home & Business 2019 retail) drew it on 2026-12-18 at 4 pixels to the point.

- The scales, the skew and the anchors were fitted to the edges of red shadows of two rectangles, 60 by 30 and 40 by 80 pt. The skew was confirmed to 0.002 degrees as the angle whose tangent is the cosine of 30 degrees.
- A preset with one shadow equals its twin in every pixel of every case.
- A preset with two shadows equals its twin in every pixel where the edges lie on pixel boundaries. With slanted edges up to 0.9 percent of the pixels differ, by at most 60 of 255, on the outline of the shape, because the twin is drawn twice.
- The renders cannot show the alignment of a shadow that is neither scaled nor mirrored, nor the horizontal half of the alignment of one with full width. The table has the default of the schema there, `b`.

A group ignores its preset shadow (measured on 2026-12-22 with the same version).

## Values

The element gives the distance and the direction, both 0 when absent, and the color. The factor multiplies the distance; a negative one turns the direction by half a turn. Scales are in percent, the skew is in degrees. The blur and the vertical skew are 0, and no shadow turns with its shape. The lightened color adds 102 to each 8-bit sRGB component of the resolved color, clamped to 255, and keeps its alpha. Where a preset has two rows, the first one lies behind the second.

| Preset | Distance factor | Scale x | Scale y | Skew x | Alignment | Color |
|---|---|---|---|---|---|---|
| shdw1 | 1 | 100 | 100 | 0 | b | element |
| shdw2 | 1 | 100 | 100 | 0 | b | element |
| shdw3 | 1 | 100 | 50 | 40.8934 | b | element |
| shdw4 | 1 | 100 | 50 | -40.8934 | b | element |
| shdw5 | 1 | 100 | 100 | 0 | b | element |
| shdw6 | 1 | 100 | 100 | 0 | b | element |
| shdw7 | 1 | 100 | -50 | 40.8934 | b | element |
| shdw8 | 1 | 100 | -50 | -40.8934 | b | element |
| shdw9 | 1 | 75 | 75 | 0 | tl | element |
| shdw10 | 1 | 125 | 125 | 0 | br | element |
| shdw11 | 1 | 100 | 50 | 40.8934 | b | element |
| shdw12 | 1 | 100 | 50 | -40.8934 | b | element |
| shdw13 | 2 | 100 | 100 | 0 | b | lightened |
| shdw13 | 1 | 100 | 100 | 0 | b | element |
| shdw14 | 1 | 100 | 100 | 0 | b | element |
| shdw15 | 1 | 100 | -50 | 40.8934 | b | element |
| shdw16 | 1 | 100 | -50 | -40.8934 | b | element |
| shdw17 | -1 | 100 | 100 | 0 | b | lightened |
| shdw17 | 1 | 100 | 100 | 0 | b | element |
| shdw18 | -1 | 100 | 100 | 0 | b | lightened |
| shdw18 | 1 | 100 | 100 | 0 | b | element |
| shdw19 | 1 | 100 | 50 | 0 | b | element |
| shdw20 | 1 | 100 | -100 | 0 | b | element |
