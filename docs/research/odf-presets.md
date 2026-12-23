# Custom-shape names of ODF and their presets

ODF does not standardize the values of `draw:type` ([spec 23](../spec/23-odp-io.md), table 5.4, SR-ODP-020). This note has the measurements behind `OdfPresetTable`
(`src/PowerSharp/Formats/Odf/Tables/OdfPresetTable.cs`), and what LibreOffice does where the text of ODF 1.4 part 3 leaves room.

Measured on 2026-12-23 with LibreOffice 26.8.3.1 on Windows, from files that its programming interface wrote. No program was inspected.

## Names

One shape of every name was made in LibreOffice and saved. For each name with a path, the path was evaluated by PowerSharp and compared with the preset, whose adjust
values come from the modifiers through `AdjustValueMap`. The number is the largest distance between the two outlines in percent of the shorter side, at 4 x 2 cm,
3 x 3 cm and 2 x 4 cm, first with the modifiers of the file and then with 80 % of them. A name is *exact* when all distances are at most 1 %: it becomes the preset.
The others become custom geometry from the path, and the element with its name is preserved (FR-ODP-141). Without a path the preset is used in any case.

| `draw:type` | MSOSPT | Preset | Distance, own modifiers | Distance, 80 % | Used |
|---|---|---|---|---|---|
| `rectangle` | 1 | `Rectangle` | 0.0 / 0.0 / 0.0 | – | preset |
| `round-rectangle` | 2 | `RoundRectangle` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `ellipse` | 3 | `Ellipse` | 0.0 / 0.0 / 0.0 | – | preset |
| `diamond` | 4 | `Diamond` | 0.0 / 0.0 / 0.0 | – | preset |
| `isosceles-triangle` | 5 | `Triangle` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `right-triangle` | 6 | `RightTriangle` | 0.0 / 0.0 / 0.0 | – | preset |
| `parallelogram` | 7 | `Parallelogram` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `trapezoid` | 8 | `Trapezoid` | 44.7 / 24.3 / 24.8 | 37.1 / 24.3 / 24.8 | path |
| `hexagon` | 9 | `Hexagon` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `octagon` | 10 | `Octagon` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `cross` | 11 | `Plus` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `star4` | 187 | `Star4` | 0.1 / 0.1 / 0.1 | 0.1 / 0.1 / 0.1 | preset |
| `star5` | 12 | `Star5` | 0.7 / 0.4 / 0.7 | – | preset |
| `star6` | – | `Star6` | no path written | – | preset |
| `star8` | 58 | `Star8` | 0.3 / 0.1 / 0.3 | 0.2 / 0.1 / 0.2 | preset |
| `star12` | – | `Star12` | no path written | – | preset |
| `star24` | 92 | `Star24` | 0.6 / 0.3 / 0.6 | 0.6 / 0.3 / 0.6 | preset |
| `right-arrow` | 13 | `RightArrow` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `left-arrow` | 66 | `LeftArrow` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `up-arrow` | 68 | `UpArrow` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `down-arrow` | 67 | `DownArrow` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `left-right-arrow` | 69 | `LeftRightArrow` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `up-down-arrow` | 70 | `UpDownArrow` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `quad-arrow` | 76 | `QuadArrow` | 17.5 / 3.7 / 17.5 | 26.0 / 9.8 / 26.0 | path |
| `circular-arrow` | 99 | `CircularArrow` | 37.5 / 24.8 / 49.5 | 40.3 / 29.4 / 58.8 | path |
| `notched-right-arrow` | 94 | `NotchedRightArrow` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `striped-right-arrow` | 93 | `StripedRightArrow` | 15.6 / 25.0 / 25.0 | 25.0 / 10.0 / 10.0 | path |
| `pentagon-right` | 15 | `HomePlate` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `chevron` | 55 | `Chevron` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `block-arc` | 95 | `BlockArc` | 17.7 / 0.0 / 24.9 | 34.5 / 29.4 / 58.8 | path |
| `can` | 22 | `Can` | 0.1 / 0.1 / 0.1 | 0.1 / 0.1 / 0.1 | preset |
| `cube` | 16 | `Cube` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `paper` | 65 | `FoldedCorner` | 9.4 / 2.2 / 9.7 | 22.5 / 5.4 / 23.2 | path |
| `smiley` | 96 | `SmileyFace` | 4.7 / 4.6 / 9.3 | 3.7 / 3.7 / 7.4 | path |
| `sun` | 183 | `Sun` | 0.3 / 0.1 / 0.3 | 0.4 / 0.2 / 0.4 | preset |
| `moon` | 184 | `Moon` | 1.3 / 1.0 / 1.3 | 1.0 / 0.8 / 1.2 | path |
| `heart` | 74 | `Heart` | 15.0 / 15.0 / 29.9 | – | path |
| `lightning` | 73 | `LightningBolt` | 0.4 / 0.4 / 0.6 | – | preset |
| `cloud` | – | `Cloud` | no path written | – | preset |
| `forbidden` | 57 | `NoSmoking` | 6.3 / 7.6 / 6.3 | 11.5 / 10.0 / 11.5 | path |
| `ring` | 23 | `Donut` | 24.9 / 0.0 / 24.9 | 15.0 / 5.0 / 15.0 | path |
| `frame` | – | `Frame` | no path written | – | preset |
| `horizontal-scroll` | 98 | `HorizontalScroll` | 0.9 / 0.9 / 0.9 | 0.7 / 0.7 / 0.7 | preset |
| `vertical-scroll` | 97 | `VerticalScroll` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `bang` | 71 | `IrregularSeal1` | 28.6 / 20.1 / 22.8 | – | path |
| `left-bracket` | 85 | `LeftBracket` | 0.4 / 0.4 / 0.7 | 0.3 / 0.3 / 0.6 | preset |
| `right-bracket` | 86 | `RightBracket` | 0.4 / 0.4 / 0.7 | 0.3 / 0.3 / 0.6 | preset |
| `left-brace` | 87 | `LeftBrace` | 0.4 / 0.4 / 0.7 | 0.3 / 0.3 / 0.5 | preset |
| `right-brace` | 88 | `RightBrace` | 0.4 / 0.4 / 0.7 | 0.3 / 0.3 / 0.5 | preset |
| `bracket-pair` | 185 | `BracketPair` | 0.0 / 0.0 / 3.1 | 0.0 / 0.0 / 2.5 | path |
| `brace-pair` | 186 | `BracePair` | 0.0 / 0.0 / 1.5 | 0.0 / 0.0 / 1.2 | path |
| `quad-bevel` | 84 | `Bevel` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `flowchart-process` | 109 | `FlowChartProcess` | 0.0 / 0.0 / 0.0 | – | preset |
| `flowchart-alternate-process` | 176 | `FlowChartAlternateProcess` | 0.0 / 0.0 / 0.0 | – | preset |
| `flowchart-decision` | 110 | `FlowChartDecision` | 0.0 / 0.0 / 0.0 | – | preset |
| `flowchart-data` | 111 | `FlowChartInputOutput` | 0.8 / 0.4 / 0.4 | – | preset |
| `flowchart-predefined-process` | 112 | `FlowChartPredefinedProcess` | 1.5 / 0.7 / 0.7 | – | path |
| `flowchart-internal-storage` | 113 | `FlowChartInternalStorage` | 14.2 / 7.1 / 14.2 | – | path |
| `flowchart-document` | 114 | `FlowChartDocument` | 1.3 / 1.3 / 2.6 | – | path |
| `flowchart-multidocument` | 115 | `FlowChartMultidocument` | 2.2 / 2.1 / 3.8 | – | path |
| `flowchart-terminator` | 116 | `FlowChartTerminator` | 0.0 / 0.0 / 0.0 | – | preset |
| `flowchart-preparation` | 117 | `FlowChartPreparation` | 0.2 / 0.1 / 0.1 | – | preset |
| `flowchart-manual-input` | 118 | `FlowChartManualInput` | 0.1 / 0.1 / 0.2 | – | preset |
| `flowchart-manual-operation` | 119 | `FlowChartManualOperation` | 0.3 / 0.1 / 0.1 | – | preset |
| `flowchart-connector` | 120 | `FlowChartConnector` | 0.0 / 0.0 / 0.0 | – | preset |
| `flowchart-off-page-connector` | 177 | `FlowChartOffpageConnector` | 0.6 / 0.6 / 0.9 | – | preset |
| `flowchart-card` | 121 | `FlowChartPunchedCard` | 0.1 / 0.1 / 0.1 | – | preset |
| `flowchart-punched-tape` | 122 | `FlowChartPunchedTape` | 1.1 / 0.8 / 1.3 | – | path |
| `flowchart-summing-junction` | 123 | `FlowChartSummingJunction` | 0.5 / 0.4 / 0.5 | – | preset |
| `flowchart-or` | 124 | `FlowChartOr` | 0.0 / 0.0 / 0.0 | – | preset |
| `flowchart-collate` | 125 | `FlowChartCollate` | 0.0 / 0.0 / 0.0 | – | preset |
| `flowchart-sort` | 126 | `FlowChartSort` | 0.0 / 0.0 / 0.0 | – | preset |
| `flowchart-extract` | 127 | `FlowChartExtract` | 0.0 / 0.0 / 0.0 | – | preset |
| `flowchart-merge` | 128 | `FlowChartMerge` | 0.0 / 0.0 / 0.0 | – | preset |
| `flowchart-stored-data` | 130 | `FlowChartOnlineStorage` | 0.0 / 0.0 / 0.0 | – | preset |
| `flowchart-delay` | 135 | `FlowChartDelay` | 0.0 / 0.0 / 0.0 | – | preset |
| `flowchart-sequential-access` | 131 | `FlowChartMagneticTape` | 5.7 / 2.9 / 2.9 | – | path |
| `flowchart-magnetic-disk` | 132 | `FlowChartMagneticDisk` | 1.9 / 1.9 / 3.7 | – | path |
| `flowchart-direct-access-storage` | 133 | `FlowChartMagneticDrum` | 3.7 / 1.9 / 1.9 | – | path |
| `flowchart-display` | 134 | `FlowChartDisplay` | 0.6 / 0.5 / 0.6 | – | preset |
| `rectangular-callout` | 61 | `WedgeRectangleCallout` | 0.1 / 0.1 / 0.1 | 4.0 / 4.0 / 7.0 | path |
| `round-rectangular-callout` | 62 | `WedgeRoundRectangleCallout` | 3.0 / 0.1 / 3.0 | 3.0 / 2.8 / 5.2 | path |
| `round-callout` | 63 | `WedgeEllipseCallout` | 1.4 / 0.8 / 1.0 | 1.2 / 0.6 / 1.2 | path |
| `cloud-callout` | 106 | `CloudCallout` | 8.5 / 2.3 / 8.1 | 10.2 / 2.3 / 6.8 | path |
| `line-callout-1` | 47 | `BorderCallout1` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `line-callout-2` | 48 | `BorderCallout2` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `line-callout-3` | 49 | `BorderCallout3` | 33.3 / 18.7 / 37.3 | 33.3 / 17.3 / 33.6 | path |
| `pentagon` | 56 | `Pentagon` | 0.8 / 0.5 / 0.5 | – | preset |
| `up-arrow-callout` | 79 | `UpArrowCallout` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `down-arrow-callout` | 80 | `DownArrowCallout` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `left-arrow-callout` | 77 | `LeftArrowCallout` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `quad-arrow-callout` | 83 | `QuadArrowCallout` | 8.8 / 6.5 / 8.8 | 21.9 / 8.4 / 21.9 | path |
| `right-arrow-callout` | 78 | `RightArrowCallout` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `up-down-arrow-callout` | 82 | `UpDownArrowCallout` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |
| `left-right-arrow-callout` | 81 | `LeftRightArrowCallout` | 0.0 / 0.0 / 0.0 | 0.0 / 0.0 / 0.0 | preset |

The 24 `fontwork-` names are text warps and have the shape types 136 to 141, 144 to 153, 156, 160 and 168 to 173. The first modifier of the types 144 to 151 is an
angle in whole degrees; the binary format has 16.16 degrees there.

The names `signet`, `circle`, `quadrat`, `flower`, `puzzle`, `doorplate`, `circle-pie`, `split-arrow`, `concave-star6`, `round-quadrat`, `up-right-arrow`,
`diamond-bevel`, `octagon-bevel`, `s-sharped-arrow`, `split-round-arrow`, `corner-right-arrow`, `up-right-down-arrow` and `up-right-arrow-callout` are written without
geometry and LibreOffice draws nothing for them. They are not in the table: PowerSharp draws a rectangle and reports PS2313.

## Paths and formulas

- `T` and `U`: angles are degrees and run clockwise from the first to the second; 0 to 360 is the whole ellipse. `T` joins with a line, `U` starts a new outline.
- `A` and `B` run counterclockwise, `W` and `V` clockwise; `A` and `W` join, `B` and `V` start a new outline.
- `X` and `Y`: the quadrants of one letter take turns, the first leaves along the axis of the letter and the next along the other one.
- `sin`, `cos`, `tan`, `atan` and `atan2` count in radians; files write `sin($0*(pi/180))`.
- `draw:text-rotate-angle` turns counterclockwise. `draw:mirror-vertical` turns the text by 180 degrees as well.
- Stretch points: the shape keeps the scale of its shorter side, and what lies beyond the point moves with the far edge. This applies only to the longer side.
- A path may end in a letter without parameters (`line-callout-2` ends in `M`); it means nothing.
- Without `draw:auto-grow-height="false"` LibreOffice enlarges the shape to its text.

Sixteen shapes with these commands differ from the PDF of LibreOffice by 0.31 % in the mean of all pixels. One difference is known: LibreOffice leaves out the outline
of a `B` arc that is closed by `Z` and followed by another arc.

## Automatic text color

Text with `style:use-window-font-color="true"` is black or white by the fill behind it. Measured on the same day with gray and colored fills: white up to gray 158, black
from gray 160, which is a relative luminance of about 0.347. Red and blue give white; `#00c000`, `#ff8080`, green and yellow give black (`WindowFontColor`).

## Tables that PowerSharp writes

Two files made by `OdfTableWriter` (one with a template, one with direct styles only) open in LibreOffice with their spans, fills, insets, anchors, 90 degree text, dashed and
double borders and template flags. In the file with the template, the text of the styled table is drawn
larger and in another font than in the file with direct styles only; the cause was not looked for.
