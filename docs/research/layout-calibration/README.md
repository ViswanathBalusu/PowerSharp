# Layout calibration

Task T12.25.01, TR-LYT-006: line breaks identical for at least 98 % of paragraphs and baselines within 0.5 pt for at least 95 % of
lines.

## Method

1. `tools/LayoutCalibration` writes the cases: one text box per slide, each isolating a constant of chapter 12 section 6.21.
2. `corpus/reference/calibration/New-CalibrationDecks.ps1` makes the deck in PowerPoint and exports it to PDF (D-010). The script gets the
   PowerPoint application, the case file and an output folder.
3. The tool reads the glyph origins from the text operators of the PDF and compares them with the layout of PowerSharp, line by line:
   the text of each line without white space, and its baseline from the top of the slide.

```bash
dotnet run tools/LayoutCalibration/LayoutCalibration.cs -- self-test
dotnet run tools/LayoutCalibration/LayoutCalibration.cs -- cases cases.json
dotnet run tools/LayoutCalibration/LayoutCalibration.cs -- compare cases.json calibration.pdf -v
```

The deck and the PDF are in the corpus store (`layout-calibration`, `layout-calibration-pdf`), not in git.

## Result

Measured on 2026-12-22 with PowerPoint 16.0 build 20625 (32-bit, Office Home & Business 2019 retail) on Windows 11, with the fonts Arial,
Calibri, Times New Roman and Verdana of that system.

| Constant | Paragraphs with equal breaks | Baselines within 0.5 pt |
|---|---|---|
| Line breaks (16 pt, three widths, four fonts) | 24/24 | 162/162 |
| LineMetricsSource (18 and 40 pt) | 32/32 | 40/40 |
| PercentSpacingPlacement (90 % and 150 %) | 4/4 | 22/22 |
| ExactSpacingBaseline (20 and 40 pt) | 4/4 | 22/22 |
| SpacePercentBase | 3/3 | 6/6 |
| HonorSpaceFirstLastParagraph | 2/2 | 4/4 |
| SuperSubScale | 4/4 | 4/4 |
| SmallCapsScale | 2/2 | 2/2 |
| Bold face, justification, middle and bottom anchor | 6/6 | 16/16 |
| All | 100 % | 100 % |

Limits of the method: the comparison does not look at horizontal positions or glyph sizes; a baseline of a line is that of most of its
glyphs, so a raised or lowered word is not checked on its own.

Not covered by these cases: autofit steps and rounding, shape autofit, distributed anchoring, clipping, columns, tabs beyond the line,
bullets, synthetic bold and italic, text warps and East Asian or right-to-left text. Underline, strikethrough and highlight geometry was
measured with T12.12.01 and T12.12.02.
