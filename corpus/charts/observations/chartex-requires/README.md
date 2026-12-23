# What PowerPoint requires of an extended chart

Measured on 2026-12-22 with PowerPoint 16.0 build 20625 (32-bit, Office Home and Business 2019 retail) for T16.14.01. The test files are self-written XML in a deck that PowerPoint wrote; one thing was changed at a time.

## Namespaces of `mc:Choice@Requires`

| Layouts | Prefix | Namespace |
|---|---|---|
| treemap, sunburst, histogram, Pareto, box and whisker, waterfall | `cx1` | `http://schemas.microsoft.com/office/drawing/2015/9/8/chartex` |
| funnel | `cx2` | `http://schemas.microsoft.com/office/drawing/2015/10/21/chartex` |
| region map | `cx4` | `http://schemas.microsoft.com/office/drawing/2016/5/10/chartex` |

**Observed.** Frames without `mc:AlternateContent` were opened and saved, and PowerPoint added these blocks itself. They are those of [MS-ODRAWXML]. On reading it is not strict: a frame without a block, one that requires the 2014 namespace, and one without a fallback open too.

## What is refused, and how

`Presentations.Open` fails with 0x80070570, "The file or directory is corrupted and unreadable." There is no prompt when alerts are off. Opening with repair replaces the whole slide by an empty one: neither the chart nor the fallback picture stays. The same message comes for a damaged classic chart part, so it does not name the cause.

The part is refused, not the frame: with a namespace that PowerPoint does not know, the same file opens and shows the fallback picture, and an empty `mc:Choice` opens as well.

1. **Style parts.** The chartEx part needs a chart style part and a chart color style part, with the 2011 relationship types `chartStyle` and `chartColorStyle`. Without either one, or with one that is missing, no XML or empty, the file is refused. The style needs every entry of `cs:chartStyle` except `cs:dataLabelCallout` (each was left out in turn); four references with `idx="0"`, and `minor` for the font, are enough for an entry. The colors need one color. Any `id` is accepted. A classic chart needs neither part, and no chart needs a workbook.
2. **`cx:axisId`, `cx:binSize`, `cx:binCount`.** They have to be written with the attribute `val`. The schema that [MS-ODRAWXML] prints has them as text; that form is valid there and refused by PowerPoint, which writes `val` itself.
3. **`cx:valueColorPositions`.** Only `cx:extremeValue` is accepted. No form of `cx:number` and `cx:percent` was found that opens; see open question 37 of chapter 16 for what was tried.

`autoUpdate` of `cx:externalData` is obeyed with and without the prefix `cx`; PowerPoint writes it with the prefix.

## Numbers of points in treemaps and sunbursts

`cx:dataPt@idx` and the `idx` of labels number the nodes of the tree in the order of the rows, parents first. Below, a dash is an empty cell, and the last column lists the nodes from number 0.

| Leaves | Parents | Outer parents | Nodes |
|---|---|---|---|
| A B C D | P P Q Q, or P - Q - | | P A B Q C D |
| A B C D | P Q P Q | | P A Q B P C Q D |
| A B C D | P - Q - | X - - - | X P A B Q C D |
| A - C D | P P Q Q | | P A Q C D |
| A - C D | P Q R R | | P A Q R C D |
| A B C D | P - Q Q | X Y Y Y | X P A Y B Q C D |
| A B C D | - P P Q | | A P B C Q D |
| A B C D | P P P P | X X Y Y | X P A B Y P C D |

The size of the points plays no part. A leaf without a value keeps its number.

## PowerSharp

Before this observation PowerSharp wrote the text form of point 2 and no style parts, so PowerPoint refused its extended charts. Since then all eight layouts, changed and saved by PowerSharp, open in this PowerPoint with their chart type and without a repair, and PowerPoint reopens what it saves from them. The region map was only seen with names that are no regions.

## Correction

An earlier state of this file said that this PowerPoint cannot make extended charts because `Shapes.AddChart2` fails for their types, and that it refuses every presentation with a `cx:` part. Both were wrong conclusions: `AddChart2` fails here for classic types as well, and the refused files lacked the style parts.
