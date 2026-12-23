# Adjust values of the PPT shape types

T22.10.02 (SR-PPT-040) needs, for each `MSOSPT` value of [spec 22 section 5.4](../spec/22-ppt-binary-io.md#54-msospt-to-shape-type), how the adjust values of the binary format (`adjustValue` … `adjust8Value`) become the adjust guides of the DrawingML preset. [MS-ODRAW] gives the properties and leaves their meaning per shape open, so the table below was measured. `AdjustValueMap` holds it in code.

## Method

1. PowerPoint 16.0 build 20625 (Office Home & Business 2019 retail, 32-bit) saved a deck of rectangles as PPT.
2. The team rewrote the shape type, the anchor and the property table of each rectangle in that file, with one adjust value set and the others absent. A deck that PowerPoint only saves as PPT and opens again does not show the mapping, because the file then carries the DrawingML of each shape beside the binary properties (`metroBlob`) and PowerPoint takes that.
3. PowerPoint opened the rewritten file and saved it as PPTX. The guides of the presets in the PPTX file are the result.
4. Each type was measured with no adjust value set in boxes of 100 × 100, 200 × 100 and 100 × 200 points, and with 3 to 6 values for each adjust value in boxes of 200 × 100 and 100 × 200 points: 2,571 shapes. The formulas give the guides of all of them within 1 unit (1/100,000, or 1/60,000 of a degree), the rounding of PowerPoint.

`AdjustValueMapTests` holds 1,197 of these points and checks them.

## Table

`a1` … `a8` are the binary adjust values, in 1/21600 where nothing else is said; the default is the value that applies when the property is absent. The guides are listed in the order of the preset (`adj`, or `adj1`, `adj2` …). A formula gives 1/21600; the guide is the result × 100000 / 21600, rounded half away from zero. `w` and `h` are the width and height of the shape and `s` the shorter of them. A constant is the guide itself.

| `MSOSPT` | Binary name | Preset | Defaults | Guides | Shapes |
|---|---|---|---|---|---|
| 2 | RoundRectangle | `roundRect` | 3600 | a1 | 11 |
| 5 | IsocelesTriangle | `triangle` | 10800 | a1 | 11 |
| 7 | Parallelogram | `parallelogram` | 5400 | a1 × w / s | 11 |
| 9 | Hexagon | `hexagon` | 5400 | a1 × w / s; 115470 (constant) | 11 |
| 10 | Octagon | `octagon` | 6326 | a1 | 11 |
| 11 | Plus | `plus` | 5400 | a1 | 11 |
| 13 | Arrow | `rightArrow` | 16200, 5400 | 21600 − 2 × a2; (21600 − a1) × w / s | 19 |
| 14 | ThickArrow | `rightArrow` | 16200, 5400 | 21600 − 2 × a2; (21600 − a1) × w / s | 19 |
| 15 | HomePlate | `homePlate` | 16200 | (21600 − a1) × w / s | 11 |
| 16 | Cube | `cube` | 5400 | a1 | 11 |
| 17 | Balloon | `wedgeRoundRectCallout` | 1800 | a1 − 10800; 66667 (constant); 16667 (constant) | 27 |
| 18 | Seal | `star16` | 2700 | 10800 − a1 | 11 |
| 21 | Plaque | `plaque` | 3600 | a1 | 11 |
| 22 | Can | `can` | 5400 | a1 × h / s | 11 |
| 34 | BentConnector3 | `bentConnector3` | 10800 | a1 | 15 |
| 35 | BentConnector4 | `bentConnector4` | 10800, 10800 | a1; a2 | 27 |
| 36 | BentConnector5 | `bentConnector5` | 10800, 10800, 10800 | a1; a2; a3 | 39 |
| 38 | CurvedConnector3 | `curvedConnector3` | 0 | a1 | 15 |
| 39 | CurvedConnector4 | `curvedConnector4` | 0, 0 | a1; a2 | 27 |
| 40 | CurvedConnector5 | `curvedConnector5` | 0, 0, 0 | a1; a2; a3 | 39 |
| 41 | Callout1 | `callout1` | −8280, 24300, −1800, 4050 | a4; a3; a2; a1 | 35 |
| 42 | Callout2 | `callout2` | −10080, 24300, −3600, 4050, −1800, 4050 | a6; a5; a4; a3; a2; a1 | 51 |
| 43 | Callout3 | `callout3` | 23400, 24400, 25200, 21600, 25200, 4050, 23400, 4050 | a8; a7; a6; a5; a4; a3; a2; a1 | 67 |
| 44 | AccentCallout1 | `accentCallout1` | −8280, 24300, −1800, 4050 | a4; a3; a2; a1 | 35 |
| 45 | AccentCallout2 | `accentCallout2` | −10080, 24300, −3600, 4050, −1800, 4050 | a6; a5; a4; a3; a2; a1 | 51 |
| 46 | AccentCallout3 | `accentCallout3` | 23400, 24400, 25200, 21600, 25200, 4050, 23400, 4050 | a8; a7; a6; a5; a4; a3; a2; a1 | 67 |
| 47 | BorderCallout1 | `borderCallout1` | −8280, 24300, −1800, 4050 | a4; a3; a2; a1 | 35 |
| 48 | BorderCallout2 | `borderCallout2` | −10080, 24300, −3600, 4050, −1800, 4050 | a6; a5; a4; a3; a2; a1 | 51 |
| 49 | BorderCallout3 | `borderCallout3` | 23400, 24400, 25200, 21600, 25200, 4050, 23400, 4050 | a8; a7; a6; a5; a4; a3; a2; a1 | 67 |
| 50 | AccentBorderCallout1 | `accentBorderCallout1` | −8280, 24300, −1800, 4050 | a4; a3; a2; a1 | 35 |
| 51 | AccentBorderCallout2 | `accentBorderCallout2` | −10080, 24300, −3600, 4050, −1800, 4050 | a6; a5; a4; a3; a2; a1 | 51 |
| 52 | AccentBorderCallout3 | `accentBorderCallout3` | 23400, 24400, 25200, 21600, 25200, 4050, 23400, 4050 | a8; a7; a6; a5; a4; a3; a2; a1 | 67 |
| 53 | Ribbon | `ribbon` | 5400, 2700 | a2; 21600 − 2 × a1 | 27 |
| 54 | Ribbon2 | `ribbon2` | 5400, 18900 | 21600 − a2; 21600 − 2 × a1 | 27 |
| 55 | Chevron | `chevron` | 16200 | (21600 − a1) × w / s | 11 |
| 58 | Seal8 | `star8` | 2538 | 10800 − a1 | 11 |
| 59 | Seal16 | `star16` | 2700 | 10800 − a1 | 11 |
| 60 | Seal32 | `star32` | 2700 | 10800 − a1 | 11 |
| 61 | WedgeRectCallout | `wedgeRectCallout` | 1350, 25920 | a1 − 10800; a2 − 10800 | 19 |
| 62 | WedgeRRectCallout | `wedgeRoundRectCallout` | 1350, 25920 | a1 − 10800; a2 − 10800; 16667 (constant) | 27 |
| 63 | WedgeEllipseCallout | `wedgeEllipseCallout` | 1350, 25920 | a1 − 10800; a2 − 10800 | 19 |
| 64 | Wave | `wave` | 2809, 10800 | a1; a2 − 10800 | 19 |
| 65 | FoldedCorner | `foldedCorner` | 18900 | 21600 − a1 | 11 |
| 66 | LeftArrow | `leftArrow` | 5400, 5400 | 21600 − 2 × a2; a1 × w / s | 19 |
| 67 | DownArrow | `downArrow` | 16200, 5400 | 21600 − 2 × a2; (21600 − a1) × h / s | 19 |
| 68 | UpArrow | `upArrow` | 5400, 5400 | 21600 − 2 × a2; a1 × h / s | 19 |
| 69 | LeftRightArrow | `leftRightArrow` | 4320, 5400 | 21600 − 2 × a2; a1 × w / s | 19 |
| 70 | UpDownArrow | `upDownArrow` | 5400, 4320 | 21600 − 2 × a1; a2 × h / s | 19 |
| 77 | LeftArrowCallout | `leftArrowCallout` | 7200, 5400, 3600, 8100 | (21600 − 2 × a4) × h / s; (10800 − a2) × h / s; a3 × w / s; 21600 − a1 | 51 |
| 78 | RightArrowCallout | `rightArrowCallout` | 14400, 5400, 18000, 8100 | (21600 − 2 × a4) × h / s; (10800 − a2) × h / s; (21600 − a3) × w / s; a1 | 51 |
| 79 | UpArrowCallout | `upArrowCallout` | 7200, 5400, 3600, 8100 | (21600 − 2 × a4) × w / s; (10800 − a2) × w / s; a3 × h / s; 21600 − a1 | 51 |
| 80 | DownArrowCallout | `downArrowCallout` | 14400, 5400, 18000, 8100 | (21600 − 2 × a4) × w / s; (10800 − a2) × w / s; (21600 − a3) × h / s; a1 | 51 |
| 81 | LeftRightArrowCallout | `leftRightArrowCallout` | 5400, 5400, 2700, 8100 | (21600 − 2 × a4) × h / s; (10800 − a2) × h / s; a3 × w / s; 21600 − 2 × a1 | 51 |
| 82 | UpDownArrowCallout | `upDownArrowCallout` | 5400, 5400, 2700, 8100 | (21600 − 2 × a4) × w / s; (10800 − a2) × w / s; a3 × h / s; 21600 − 2 × a1 | 51 |
| 84 | Bevel | `bevel` | 2700 | a1 | 11 |
| 85 | LeftBracket | `leftBracket` | 1800 | a1 × h / s | 11 |
| 86 | RightBracket | `rightBracket` | 1800 | a1 × h / s | 11 |
| 87 | LeftBrace | `leftBrace` | 1800, 10800 | a1 × h / s; a2 | 19 |
| 88 | RightBrace | `rightBrace` | 1800, 10800 | a1 × h / s; a2 | 19 |
| 92 | Seal24 | `star24` | 2700 | 10800 − a1 | 11 |
| 94 | NotchedRightArrow | `notchedRightArrow` | 16200, 5400 | 21600 − 2 × a2; (21600 − a1) × w / s | 27 |
| 96 | SmileyFace | `smileyFace` | 17520 | a1 − 16515 | 11 |
| 97 | VerticalScroll | `verticalScroll` | 2700 | a1 | 11 |
| 98 | HorizontalScroll | `horizontalScroll` | 2700 | a1 | 11 |
| 102 | CurvedRightArrow | `curvedRightArrow` | 12960, 19440, 14400 | (2 × a2 − a1 − 21600) × h / s; (21600 − a1) × h / s; (21600 − a3) × w / s | 39 |
| 103 | CurvedLeftArrow | `curvedLeftArrow` | 12960, 19440, 7200 | (2 × a2 − a1 − 21600) × h / s; (21600 − a1) × h / s; a3 × w / s | 39 |
| 104 | CurvedUpArrow | `curvedUpArrow` | 12960, 19440, 7200 | (2 × a2 − a1 − 21600) × w / s; (21600 − a1) × w / s; a3 × h / s | 39 |
| 105 | CurvedDownArrow | `curvedDownArrow` | 12960, 19440, 14400 | (2 × a2 − a1 − 21600) × w / s; (21600 − a1) × w / s; (21600 − a3) × h / s | 39 |
| 106 | CloudCallout | `cloudCallout` | 1350, 25920 | a1 − 10800; a2 − 10800 | 19 |
| 107 | EllipseRibbon | `ellipseRibbon` | 5400, 5400, 18900 | a2; 21600 − 2 × a1; 21600 − a3 | 39 |
| 108 | EllipseRibbon2 | `ellipseRibbon2` | 5400, 16200, 2700 | 21600 − a2; 21600 − 2 × a1; a3 | 39 |
| 136 | TextPlainText | `textPlain` | 10800 | a1 | 9 |
| 137 | TextStop | `textStop` | 4800 | a1 | 9 |
| 138 | TextTriangle | `textTriangle` | 10800 | a1 | 9 |
| 139 | TextTriangleInverted | `textTriangleInverted` | 10800 | a1 | 9 |
| 140 | TextChevron | `textChevron` | 5400 | a1 | 9 |
| 141 | TextChevronInverted | `textChevronInverted` | 16200 | a1 | 9 |
| 142 | TextRingInside | `textRingInside` | 13500 | a1 | 9 |
| 143 | TextRingOutside | `textRingOutside` | 13500 | a1 | 9 |
| 144 | TextArchUpCurve | `textArchUp` | −11796480 | atan2(h × sin a1, w × cos a1), as an angle | 9 |
| 145 | TextArchDownCurve | `textArchDown` | 0 | atan2(h × sin a1, w × cos a1), as an angle | 9 |
| 146 | TextCircleCurve | `textCircle` | −11730944 | atan2(h × sin a1, w × cos a1), as an angle | 9 |
| 147 | TextButtonCurve | `textButton` | 11796480 | atan2(h × sin a1, w × cos a1), as an angle | 9 |
| 148 | TextArchUpPour | `textArchUpPour` | −11796480, 5400 | atan2(h × sin a1, w × cos a1), as an angle; 2 × a2 | 15 |
| 149 | TextArchDownPour | `textArchDownPour` | 0, 5400 | atan2(h × sin a1, w × cos a1), as an angle; 2 × a2 | 15 |
| 150 | TextCirclePour | `textCirclePour` | −11730944, 5400 | atan2(h × sin a1, w × cos a1), as an angle; 2 × a2 | 15 |
| 151 | TextButtonPour | `textButtonPour` | 11796480, 5400 | atan2(h × sin a1, w × cos a1), as an angle; 2 × a2 | 15 |
| 152 | TextCurveUp | `textCurveUp` | 9931 | a1 | 9 |
| 153 | TextCurveDown | `textCurveDown` | 9391 | a1 | 9 |
| 154 | TextCascadeUp | `textCascadeUp` | 9600 | a1 | 9 |
| 155 | TextCascadeDown | `textCascadeDown` | 9600 | a1 | 9 |
| 156 | TextWave1 | `textWave1` | 2809, 10800 | a1; a2 − 10800 | 15 |
| 157 | TextWave2 | `textWave2` | 2809, 10800 | a1; a2 − 10800 | 15 |
| 158 | TextWave3 | `textDoubleWave1` | 1404, 10800 | a1; a2 − 10800 | 15 |
| 159 | TextWave4 | `textWave4` | 1404, 10800 | a1; a2 − 10800 | 15 |
| 160 | TextInflate | `textInflate` | 2945 | a1 | 9 |
| 161 | TextDeflate | `textDeflate` | 4050 | a1 | 9 |
| 162 | TextInflateBottom | `textInflateBottom` | 14706 | a1 | 9 |
| 163 | TextDeflateBottom | `textDeflateBottom` | 11475 | a1 | 9 |
| 164 | TextInflateTop | `textInflateTop` | 6894 | a1 | 9 |
| 165 | TextDeflateTop | `textDeflateTop` | 10125 | a1 | 9 |
| 166 | TextDeflateInflate | `textDeflateInflate` | 6054 | a1 | 9 |
| 167 | TextDeflateInflateDeflate | `textDeflateInflateDeflate` | 6054 | a1 | 9 |
| 168 | TextFadeRight | `textFadeRight` | 7200 | a1 | 9 |
| 169 | TextFadeLeft | `textFadeLeft` | 7200 | a1 | 9 |
| 170 | TextFadeUp | `textFadeUp` | 7200 | a1 | 9 |
| 171 | TextFadeDown | `textFadeDown` | 7200 | a1 | 9 |
| 172 | TextSlantUp | `textSlantUp` | 12000 | a1 | 9 |
| 173 | TextSlantDown | `textSlantDown` | 9600 | a1 | 9 |
| 174 | TextCanUp | `textCanUp` | 18514 | a1 | 9 |
| 175 | TextCanDown | `textCanDown` | 3086 | a1 | 9 |
| 178 | Callout90 | `callout1` | −1800, 24300, −1800, 4050 | a4; a3; a2; a1 | 35 |
| 179 | AccentCallout90 | `callout1` | −1800, 24300, −1800, 4050 | a4; a3; a2; a1 | 35 |
| 180 | BorderCallout90 | `borderCallout1` | −1800, 24300, −1800, 4050 | a4; a3; a2; a1 | 35 |
| 181 | AccentBorderCallout90 | `borderCallout1` | −1800, 24300, −1800, 4050 | a4; a3; a2; a1 | 35 |
| 183 | Sun | `sun` | 5400 | a1 | 11 |
| 184 | Moon | `moon` | 10800 | a1 | 11 |
| 185 | BracketPair | `bracketPair` | 3600 | a1 | 11 |
| 186 | BracePair | `bracePair` | 1800 | a1 | 11 |
| 187 | Seal4 | `star4` | 8100 | 10800 − a1 | 11 |
| 188 | DoubleWave | `doubleWave` | 1404, 10800 | a1; a2 − 10800 | 19 |

## Notes

- WordArt types 144 to 151: `a1` is an angle in 16.16 degrees (default −180°, 0°, −179° or 180°, stated above as the stored number), and the guide is an angle in 60,000ths of a degree from 0 up to a full turn. The second value of 148 to 151 is a length.
- 17 (Balloon) has a second binary adjust value that PowerPoint ignores.
- 103 to 105 use the same rule as 102 for their first guide: the width of the band follows from the difference of the two values.
- PowerPoint gives a value outside the range of a handle unchanged to the guide; the preset itself limits it.

## Shape types without a row

- Types without adjust values have no row.
- 8, 19, 23, 57, 74, 76, 83, 89, 90, 91, 93, 95, 99, 100, 101 and 182 become custom geometry in the conversion of PowerPoint, because no preset has their outline with the same handles. `LegacyPresetGeometry` draws them with their binary adjust values, except the arcs 19, 95, 99 and 100, which PowerPoint draws at their defaults.
- 24 to 31 (WordArt of the first generation) get no text warp.
