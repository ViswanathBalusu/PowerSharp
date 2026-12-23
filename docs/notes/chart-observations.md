# Chart observations

What PowerPoint does with charts where no standard says it ([spec 16](../spec/16-charts-model-data.md) sections 5 and 6, TR-CHM-007). Chapter 16 states the rules; this file says how each was found.

**Build.** Every result is from PowerPoint 16.0 build 20625 (Office Home & Business 2019 retail, 32-bit), on 2026-12-22.

**Fixtures.** [corpus/charts/observations](../../corpus/charts/observations/README.md) has the script that writes the charts, and a manifest with every fixture and every statement. In the tables, `*` stands for any text in the name of a fixture.

**Method.** Each fixture is one chart on a slide of 960 by 540 pt with the Office theme, opened without a window. Names, titles, label texts, legend entries, sizes and flags were read through automation; what automation does not tell was read from a picture of 1920 by 1080 pixels (2 pixels per point). Colors were read from the pictures and are right within 1 of 255 per channel, widths within 0.25 pt.

## Absent and empty elements

| Statement | Fixtures | Observed | Rows |
|---|---|---|---|
| `roundedcorners` | `rounded-corners`, `rounded-line-*` | `c:roundedCorners` absent, or without `val`: the corners are rounded. This shows as soon as the chart area has a line. | SR-CHM-022, table 5.14.1 |
| `auto-title-deleted` | `auto-title-one-series`, `auto-title-three-series`, `auto-title-kept-*` | `c:autoTitleDeleted` absent: the automatic title is deleted, also with one series. With `val="0"`, one series shows its name as the title and three series show none. | table 5.3.2, table 5.14.1, section 6.7 |
| `title-without-text` | `title-without-text-*` | A title without `c:tx` shows the name of the only series, and "Chart Title" for several series. An axis title without text shows "Axis Title". | section 6.7 |
| `vary-colors` | `vary-colors-*` | `c:varyColors` absent counts as true: the points of a single series vary, for bars and lines as for pies. Three bar series do not vary. | FR-CHM-026, section 6.2 |
| `plot-visible-only` | `plot-visible-only` | `c:plotVisOnly` absent is true. | table 5.14.1 |
| `blanks` | `blanks-*` | `c:dispBlanksAs` absent, or without `val`, is `zero`: the line falls to zero at the missing point. Only `val="gap"` leaves a gap. | table 5.14.1 |
| `labels-over-maximum` | `labels-over-max*` | `c:showDLblsOverMax` absent is true: the labels of values above the maximum of the axis show. | table 5.14.1 |
| `line-group-marker` | `line-group-marker*`, `line-marker-none` | `c:marker` of a line group has no effect: absent, true and false all draw the automatic markers of the series. Only `c:symbol val="none"` of the series removes them. | table 5.14.1, section 6.1 |
| `smooth` | `smooth-series-*` | `c:smooth` of a line or scatter series absent, or without `val`, is true. | table 5.14.1 |
| `group-smooth` | `smooth-group-true` | `c:smooth` of the line group has no effect; that of the series decides. | table 5.4.1 |
| `invert` | `invert-*` | `c:invertIfNegative` of a bar series absent is true. Inverted bars are white (`FFFFFF`, not a theme color) and have a line in `tx1` with the width of the first theme line. | table 5.14.1, section 6.2 |
| `bubbles` | `bubble-*` | `c:bubble3D` absent draws flat bubbles. `c:showNegBubbles` absent is true: negative bubbles show. `c:invertIfNegative` absent is true for bubbles too: they show white with a line. | table 5.14.1 |
| `wireframe` | `wireframe-absent` | `c:wireframe` absent is false: the surface is filled. It is the exception among the booleans. | table 5.14.1 |
| `axis-delete` | `axis-delete` | `c:delete` of an axis absent is true: the axis does not show. | table 5.14.1, SR-CHM-060 |
| `axis-crossing` | `axis-crosses-absent` | `c:crosses` and `c:crossesAt` absent: the axes cross at automatic zero. | table 5.14.1 |
| `category-auto` | `category-auto-*`, `dates-group` | `c:auto` absent is true: date categories get a date axis. False keeps the category axis. | table 5.14.1 |
| `multi-level` | `multi-level-*` | `c:noMultiLvlLbl` absent is true: the levels are not drawn as groups. False draws them with separators. | table 5.14.1 |
| `tick-marks` | `tick-marks` | `c:majorTickMark` and `c:minorTickMark` absent are `cross`. | table 5.14.1 |
| `overlay` | `legend-overlay`, `title-without-text-one` | `c:overlay` of a title or legend absent is true: the plot area does not make room. | table 5.14.1 |
| `legend-position` | `legend-pos-absent` | `c:legendPos` absent is right. | table 5.14.1 |
| `label-flags` | `label-flags-*` | The `c:show…` flags absent in `c:dLbls` are true. The key, the series name, the category name and the value show; a share or a bubble size shows only where the kind has one. A flag that only the group declares applies to its series when the series has no `c:dLbls`. | SR-CHM-131, section 6.1 |
| `leader-lines` | `leader-lines-*` | `c:showLeaderLines` absent is true: a label that was moved away from its slice has a line. | table 5.14.1 |
| `data-table` | `data-table-empty` | All four flags of an empty `c:dTable` are true. | SR-CHM-036 |
| `trendline-flags` | `trendline-flags-absent` | `c:dispRSqr` and `c:dispEq` absent are true: equation and coefficient show. | table 5.14.1 |
| `error-bar-caps` | `error-bars-no-cap` | `c:noEndCap` absent is true: the error bars have no caps. | table 5.14.1 |
| `bar-grouping` | `bar-grouping-*` | `c:grouping` absent, or `standard` in `c:barChart`: clustered. | table 5.4.1 |
| `gap-overlap` | `gap-and-overlap` | `c:gapWidth` absent is 150 and `c:overlap` absent 0. | table 5.14.1 |
| `hole-size` | `hole-size-absent` | `c:holeSize` absent: the doughnut has no hole (0, not 10). | table 5.14.1 |
| `view-3d` | `three-d-no-view` | A 3D chart without `c:view3D` opens and is drawn with the view of its type. | table 5.14.1 |
| `picture-options` | `picture-options-*` | An absent or empty `c:pictureOptions` applies the picture to front, sides and ends, stretched. `c:applyToFront val="0"` leaves the front without it. | section 5.5, table 5.14.1 |
| `rotation` | `rotation-automatic` | `a:bodyPr rot="-60000000"` is the automatic rotation of the tick labels. | SR-CHM-063 |
| `booleans-2007` | `no-val-*` | A boolean element without `val`, and an absent one, is true. In a file whose `AppVersion` is 12.x both are false. `AppVersion` 14, 15, 16, an absent `AppVersion` and an absent `docProps/app.xml` all behave alike. | SR-CHM-130 |

## Names, titles and legend

| Statement | Fixtures | Observed | Rows |
|---|---|---|---|
| `series-names` | `names-absent` | Series without a name are "Series1", "Series2" and, for `c:idx` 4, "Series5": the word, no space, and the index plus one. | FR-CHM-043 |
| `legend-order` | `legend-idx-order*` | The entries follow `c:order`. `c:legendEntry/c:idx` is the position in that order, not the `c:idx` of the series. | section 6.6, open question 10 |
| `legend-trendlines` | `legend-trendlines*` | All trendlines follow all series, series by series, and count on in the numbering. Their automatic names are "Linear (S)", "2 per. Mov. Avg. (S)", "Expon. (S)", "Log. (S)", "Poly. (S)" and "Power (S)". | section 6.6 |
| `legend-doughnut` | `legend-doughnut-two` | A doughnut with several series has one entry for each category up to the longest series. The entry of a point without a category in the first series has no text. | section 6.6 |
| `legend-surface` | `legend-surface` | A surface has one entry for each band of the value axis, "0-1", "1-2" and so on. A legend at the right lists the top band first. | section 6.6 |

## Data labels

| Statement | Fixtures | Observed | Rows |
|---|---|---|---|
| `label-parts` | `label-all-fields`, `label-separator` | The parts are series name, category name, value, share and bubble size in that order. The separator is ", " when the file has none. | FR-CHM-148 |
| `label-fields` | `label-fields` | The field types `VALUE`, `SERIESNAME` and `CATEGORYNAME` in rich text show the current values. | SR-CHM-054 |
| `percentages` | `percentages-*` | The share is the value over the sum of the absolute values, and it keeps its sign: 4, -2, 3, 1 give 40%, -20%, 30%, 10%. The shares are rounded one by one: 1, 1, 1, 0 give 33%, 33%, 33%, 0%. | FR-CHM-149 |
| `label-positions` | `position-*` | A position that the kind does not have makes the file fail to open. Clustered bars open with `ctr`, `inBase`, `inEnd` and `outEnd`; stacked bars with the first three; line, scatter and bubble with `b`, `ctr`, `l`, `r` and `t`; pie, 3D pie and pie-of-pie with `bestFit`, `ctr`, `inEnd` and `outEnd`; 3D bars, doughnut, area and radar with none. | FR-CHM-143, SR-CHM-053, section 6.4 |

## Text

| Statement | Fixtures | Observed | Rows |
|---|---|---|---|
| `text-defaults` | `text-defaults`, `text-style-*`, `titles-default-run`, `titles-no-text`, `titles-style-42`, `title-rich-no-default` | Titles of the chart and of the axes are 10 pt bold, all other text 10 pt regular, in the minor font of the theme and in `tx1`. Style row 6 uses `lt1`. In a file of Office 2007 the chart title is 18 pt bold when the chart space has no size. Rich text whose first paragraph has no `a:defRPr` is 18 pt regular in Arial, with all its paragraphs, and takes nothing from the chart. | section 6.3 |
| `title-scaling` | `text-space-*`, `titles-*-space-*` | A size s of the chart space gives chart titles of 1.2 s (7, 10, 18 and 20 pt give 8.4, 12, 21.6 and 24 pt) and s for all other text, the axis titles included. Titles stay bold unless the chart space declares `b="0"`; italic is taken over. | section 6.3, open question 4 |

## Automatic formatting

| Statement | Fixtures | Observed | Rows |
|---|---|---|---|
| `palette` | `style`, `style-*`, `theme-bar-*`, `area-three`, `of-pie` | The palettes of the style columns are variations of one color with `shade` and `tint` over the number of indices in use (the highest index plus one, counted over the whole chart). Section 6.2 has the formulas. They hold for all 48 styles, for 1 to 60 series and for a second theme within 2 of 255 per channel. | section 6.2 |
| `rows` | `style-*-3`, `theme-bar-*`, `theme-pie-*`, `plain-gray-*` | The rows take fill, line and effect from the format scheme of the theme: row 1 fill 1; row 2 fill 1, a line in `lt1` and effect 1; row 3 fill 3 and effect 2; rows 4 and 6 fill 3 and effect 3; row 5 fill 1 and a line in the color with `shade 50000`. | section 6.2 |
| `lines` | `line-1`, `line-2`, `line-3`, `line-10`, `line-18`, `line-26`, `line-34`, `line-42`, `theme-line-*` | The width of a series line is the first line of the theme times 3 (row 1), 7 (row 4) or 5 (the other rows). | section 6.2 |
| `markers` | `markers-*` | The symbols are diamond, square, triangle, x, star, circle, plus, dot and dash. An automatic size is twice the width of the line plus 3 pt, without the fraction (2.25 pt gives 7); a marker that declares a symbol and no size has 5 pt. | section 6.2 |
| `structure` | `structure-*`, `theme-structure-*`, `plain-structure-*` | Chart area, plot area, gridlines and axes have the colors of section 6.2. Rows 1 to 4 have no chart area fill and no line. | section 6.2 |
| `walls` | `walls-*`, `theme-walls-*`, `plain-walls-*` | Walls and floor have no fill in rows 1 to 4, and the fill of the plot area in rows 5 and 6. | section 6.2 |
| `extras` | `theme-extras-*`, `plain-extras-*` | Up and down bars, high-low lines, drop lines, error bars, trendlines and the data table have the colors of section 6.2. | section 6.2 |
| `scatter-style` | `scatter-*` | `c:scatterStyle` does not decide what shows: `lineMarker`, `marker`, `line`, `smooth` and `smoothMarker` all draw what the series say. A file with `none` does not open. | section 6.4 |
| `radar-style` | `radar-*` | `marker` and `standard` both draw the automatic markers of the series. | section 6.4 |

## Drawing

| Statement | Fixtures | Observed | Rows |
|---|---|---|---|
| `user-shapes` | `user-shapes` | The anchor places a user shape. Its `a:xfrm` has no effect. | SR-CHM-111 |

## Files that PowerSharp writes

T16.18.03 opened one new chart of each of the 73 classic types, with sample data and an embedded workbook, and named the type through automation.

- PowerPoint opens all of them and gives the type that was asked for. Charts with a secondary axis group, category levels, dates and switched rows and columns open too.
- A file with `c:bubble3D` in `c:bubbleChart` does not open, with `val="0"` nor with `val="1"`. With the element in the series only, it opens as a bubble chart with a 3D effect (table 5.4.3, section 6.4).
- Whether PowerPoint can edit the workbooks could not be tried, because the computer has no program for them.

## Cache refresh (T16.23.01)

Measured with the chart engine of Excel 16.0 build 20625 (32-bit, Office Home & Business 2019), because PowerPoint cannot open the data of a chart without a window on this computer. The cells and caches are in `corpus/charts/refresh/manifest.json`.

- Open question 1: with `plotVisOnly` true, hidden rows and columns take no point index; the later points move up. A multi-level label of a hidden row is lost.
- Open question 2: `#N/A` stays as the text of the point; other errors, texts in number ranges and `FALSE` are written as 0, `TRUE` as 1; an empty cell has no point.
- The extended charts (waterfall, treemap) had no caches in the saved workbooks, so chartEx dimensions were not observed.

## Not observed

| Statement | Rows | Why |
|---|---|---|
| Strict graphic-data URI | SR-CHM-008 | Observed on a presentation that PowerPoint saved as Strict Open XML, not on a fixture: it writes `a:graphicData uri="http://purl.oclc.org/ooxml/drawingml/chart"`. |
| Extended charts: the prefix of `autoUpdate`, the layout of parent labels, region labels, connector lines, whether `cx:series@uniqueId` is needed, hierarchical point indices (open question 12), the fallback that PowerPoint writes, automatic colors | SR-CHM-101, SR-CHM-106, SR-CHM-107, tables 5.11.x, section 6.2 | Not observable with this build: every chartEx file that the team wrote is refused as corrupt. The chapter keeps its values as provisional. |
| Order of the relationships of a new chart, look of a new chart | SR-CHM-006, section 6.8 | Not observable on this computer: `Shapes.AddChart2` fails, because the installation has no program that opens the workbook. The chapter keeps its values as provisional. |
| Extension URIs marked "verify" in section 5.9 | section 5.9 | Not part of this observation; T16.11.01 checks them. |
| Excel behaviour marked "observed Excel behaviour" | sections 6.11 to 6.13 | Not part of this observation; the TR rows of section 10 cover them. |
