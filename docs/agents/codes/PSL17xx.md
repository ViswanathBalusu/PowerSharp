# Chart rendering lint rules PSL1701 to PSL1713

The lint rules about charts as they are drawn (spec 17 section 12.4, FR-CHR-175). They need `PowerSharp.Rendering`: `RenderingLintModule` adds them, and they read the layout that the renderer draws. A finding has the ref of the chart element, the measured values and, where one helps, operations to apply. The thresholds are configured through `LintOptions`: `maxOverlap` (PSL1701), `maxLines` (PSL1703), `minChartTextSize` (PSL1706), `minShare` and `minSide` (PSL1709), `minReadabilityScore` (PSL1713), and those that `Descriptor.Thresholds` of the other rules list. Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PSL1701

- Name: `TwoDrawnDataLabelsOverlap`
- Meaning: Two drawn data labels overlap by more than 15% of the smaller label's area, or a data label overlaps a title, tick label or legend.
- Severity: warning
- Raised by: lint with `RenderingLintModule`
- Example: Ten columns with value, category and series name in each label on a chart 300 pt wide.

Remediation: Pie: setDataLabels position bestFit; others: setDataLabels with fewer fields or another valid position; setChartText for data labels with size reduced by 2 pt but not below 9 pt

## PSL1702

- Name: `CategoryLabelsSkippedAutomatically`
- Meaning: Category labels skipped automatically (skip ≥ 2), with the hidden count.
- Severity: info
- Raised by: lint with `RenderingLintModule`
- Example: Forty categories with long names, of which every third has a label.

Remediation: setChartType to the bar orientation of the same grouping; setChartText axis size −2 pt (not below 9 pt)

## PSL1703

- Name: `CategoryLabelsRotatedTo90`
- Meaning: Category labels rotated to −90° or wrapped to `maxLines` lines (default 3).
- Severity: info
- Raised by: lint with `RenderingLintModule`
- Example: Twelve category names that are turned by 90 degrees because the chart is narrow.

Remediation: setChartType to the bar orientation; setAxis with an explicit labelRotation of −45

## PSL1704

- Name: `LegendEntriesTruncated`
- Meaning: Legend entries truncated (count).
- Severity: warning
- Raised by: lint with `RenderingLintModule`
- Example: A legend with forty entries beside a chart 200 pt high.

Remediation: setLegend position r for horizontal legends or b for vertical ones; setChartText legend size −2 pt (not below 9 pt)

## PSL1705

- Name: `TwoDrawnSeries`
- Meaning: Two drawn series (or points of a varied series) have CIEDE2000 ΔE00 below 10, or below 6 under protanopia or deuteranopia simulation (Machado et al., severity 1.0).
- Severity: warning
- Raised by: lint with `RenderingLintModule`
- Example: Two series in two shades of the same blue.

Remediation: setSeriesFormat with the next unused theme accent; setChartStyle with a colorful palette

## PSL1706

- Name: `ChartTextBelow`minChartTextSize``
- Meaning: Chart text below `minChartTextSize` (9 pt) at slide scale.
- Severity: info
- Raised by: lint with `RenderingLintModule`
- Example: Axis labels of 7 pt.

Remediation: setChartText for the element with size 9 pt

## PSL1707

- Name: `ChartTextContrastAgainstItsEffective`
- Meaning: Chart text contrast against its effective background below 4.5:1 (3:1 at 18 pt, or 14 pt bold, and above).
- Severity: warning
- Raised by: lint with `RenderingLintModule`
- Example: A light gray title on white.

Remediation: setChartText color set to whichever of the theme's dark 1 and light 1 passes

## PSL1708

- Name: `BarAreaOrSliceFillAgainst`
- Meaning: Bar, area or slice fill against the plot or chart background below 3:1 with no outline (WCAG 1.4.11).
- Severity: info
- Raised by: lint with `RenderingLintModule`
- Example: Pale yellow columns without an outline on white.

Remediation: setSeriesFormat adding an outline in the theme's dark 1 or light 1

## PSL1709

- Name: `InnerPlotAreaBelow30`
- Meaning: Inner plot area below 30% of the chart area, or below 72 pt in width or height.
- Severity: warning
- Raised by: lint with `RenderingLintModule`
- Example: A plot area 60 pt high under a tall title and a legend.

Remediation: setChartLayout reset to automatic; setLegend position b; setAxis removing axis titles

## PSL1710

- Name: `PlottedValuesOutsideFixedAxisBounds`
- Meaning: Plotted values outside fixed axis bounds are clipped (count).
- Severity: warning
- Raised by: lint with `RenderingLintModule`
- Example: A value of 120 on an axis that ends at 100.

Remediation: setAxis with automatic minimum and maximum

## PSL1711

- Name: `ValuesNotPlottedOnLogarithmicAxis`
- Meaning: Values not plotted on a logarithmic axis (count).
- Severity: warning
- Raised by: lint with `RenderingLintModule`
- Example: A value of 0 on a logarithmic axis.

Remediation: setAxis with linear scale

## PSL1712

- Name: `ChartElementWasNotDrawn`
- Meaning: A chart element was not drawn (PS1703, PS1705, PS1706, PS1707), with the reason.
- Severity: info
- Raised by: lint with `RenderingLintModule`
- Example: An exponential trendline on data with negative values.

Remediation: Trendlines: setTrendline type linear or removeTrendline; others: none

## PSL1713

- Name: `Enhancement`
- Meaning: The readability score of the chart is below `minReadabilityScore` (default 60); the values are the points that each factor costs.
- Severity: info
- Raised by: lint with `RenderingLintModule`
- Example: Three series in one color over forty categories, with labels of 7 pt, on a chart 260 pt wide.

Remediation: The fix of the rule of the factor that costs most; setChartType to the best recommendation when it scores at least 15 points higher
