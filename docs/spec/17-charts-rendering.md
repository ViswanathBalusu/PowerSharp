# 17. Charts: layout and rendering

Status: Draft 0.1 · Area code: CHR · Epic: [E17](../backlog/E17-charts-rendering.md) · Depends on: [03](03-display-list.md), [04](04-core-primitives.md), [10](10-fill-line-effects-3d.md), [11](11-text-model.md), [12](12-fonts-text-layout.md), [16](16-charts-model-data.md), [24](24-scene-construction.md), [25](25-raster-backend.md), [29](29-svg-emf-export.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope:

- The chart layout engine: chart area, title, legend, data table, plot area (outer and inner), axis bands, manual layout (`c:manualLayout`) and the iterative measurement of tick labels.
- Excel-compatible automatic axis scaling: linear value axes (zero-baseline rule, headroom, nice major units), stacked and percent-stacked ranges, display units, logarithmic axes, date axes (base, major and minor time units), category axes, crossing rules.
- Tick-label generation and fitting: number formatting, wrapping, automatic rotation (−45°, −90°), label skipping, multi-level category labels.
- Legend layout: entry list rules, keys, flows, wrapping and truncation.
- Data labels: text composition (fields, separators, number formats, percentages, value-from-cells, rich-text overrides with field runs) and placement for every `c:dLblPos` value, pie best-fit collision resolution, leader lines and callout shapes.
- Trendline and error-bar mathematics.
- Geometry of every chart family: bar and column, line, area, pie, doughnut, pie-of-pie and bar-of-pie, radar, scatter, stock, surface and contour, bubble, markers, and 3D projection of the 3D variants (walls, floor, bar shapes, 3D pie).
- ChartEx algorithms: treemap (squarified), sunburst, histogram binning, Pareto, box-and-whisker quartiles, waterfall subtotals, funnel, region map from cached geometry only.
- The computed-layout API (`ChartLayout`, the counterpart of the inventoried `Charts.IActualLayout`).
- The chart snapshot service (`IChartSnapshotService` from [01](01-architecture.md) §3.2) used for chartEx fallback pictures and for formats without native charts.
- Display-list emission for charts, performance budgets, visual and conformance tests, and the chart rendering AI surface (DeckView layout fields, vision marks, rendering lint).
- Enhancements beyond the parity floor (rows whose text starts with "Enhancement:"): accessible chart output that carries the `ChartSummary` of [16] into structure tags, hidden data tables and vision crops; a render-based readability score usable by lint and by the `ChartRecommender` of [16]; an explainable layout trace; a color-vision-deficiency-safe rendering mode; optional label collision resolution for exports; resolution-independent vector output for every chart family.

Out of scope:

- The chart model, chart XML (`c:`, `c14:`, `c15:`, `c16:`, `cx:`) read/write, the embedded workbook, the formula engine, effective-value resolution of chart formatting (including automatic series and point colors from `c:style`, `cs:chartStyle`, `cs:colorStyle` and the theme), the number-format engine, chart editing operations and structural chart lint: [16](16-charts-model-data.md). This chapter consumes them.
- Fill, line, effect and 3D bevel primitives: [10](10-fill-line-effects-3d.md). Text layout and glyph runs: [12](12-fonts-text-layout.md). Slide composition and raster islands: [24](24-scene-construction.md), [03](03-display-list.md).
- PPT and ODP chart conversion: [22](22-ppt-binary-io.md), [23](23-odp-io.md). They call the snapshot service defined here.
- Animation of chart elements (by series, by category): [20](20-animation-transitions.md) consumes `ChartLayout` element boxes.
- Live geographic data for region maps (no network access, [00](00-overview.md) §3).
- `ChartSummary` (`chart.CreateSummary(ChartSummaryOptions?)`) and `ChartRecommender` are defined in the core by [16]; this chapter only consumes the summary and supplies a readability scorer.
- Cross-cutting enhancements are chapter 40: SARIF output of lint findings, RTL mirroring of slides including chart axes (the renderer draws the mirrored model as it is), brand kits and the other deck-level features listed there.

## 2. Normative references

Edition policy: ADR-0008 (latest-standards policy). The newest published edition of each reference is normative and older editions are supported for reading. For charts the normative set is ECMA-376-1:2016 plus the latest revisions of [MS-ODRAWXML], [MS-OI29500] and the documentation of the `c14`, `c15`, `c16` and chartex extensions; charts written against older editions (including ECMA-376 1st edition files) render with the same engine. The exact revisions used are recorded in `docs/standards/README.md` (FR-CHR-191).

- ECMA-376-1:2016 §21.2 (DrawingML Charts): elements `c:chartSpace`, `c:chart`, `c:title`, `c:autoTitleDeleted`, `c:plotArea`, `c:layout`, `c:manualLayout` (with `c:layoutTarget`, `c:xMode`, `c:yMode`, `c:wMode`, `c:hMode`, `c:x`, `c:y`, `c:w`, `c:h`), `c:legend`, `c:legendPos`, `c:legendEntry`, `c:dTable`, `c:catAx`, `c:valAx`, `c:dateAx`, `c:serAx`, `c:scaling`, `c:dispUnits`, all chart-group elements (`c:barChart` … `c:bubbleChart`), `c:dLbls`, `c:dLbl`, `c:trendline`, `c:errBars`, `c:upDownBars`, `c:view3D`, `c:floor`, `c:sideWall`, `c:backWall`, `c:pictureOptions`, and the simple types `ST_LayoutMode`, `ST_LayoutTarget`, `ST_DLblPos`, `ST_LegendPos`, `ST_Crosses`, `ST_CrossBetween`, `ST_TickLblPos`, `ST_TickMark`, `ST_TimeUnit`, `ST_BuiltInUnit`, `ST_Shape`, `ST_SplitType`, `ST_SizeRepresents`, `ST_TrendlineType`, `ST_ErrValType`, `ST_ErrBarType`, `ST_ErrDir`.
- ECMA-376-1:2016 §20.1 (DrawingML main) for `a:bodyPr` (`rot`, `vert`, `wrap`) and `a:fld` field runs inside chart rich text.
- [MS-ODRAWXML], latest revision: Office drawing extensions, chartex namespace (`cx:plotAreaRegion`, `cx:series@layoutId`, `cx:layoutPr`, `cx:binning`, `cx:statistics`, `cx:subtotals`, `cx:visibility`, `cx:parentLabelLayout`, `cx:geography`, `cx:geoCache`, `cx:valueColors`) and the `c14:`, `c15:` and `c16r3:` chart extensions (`c14:invertSolidFillFmt`, `c15:layout`, `c15:spPr`, `c15:showLeaderLines`, `c15:leaderLines`, `c15:dlblFieldTable`, `c15:showDataLabelsRange`, `c16r3:dispNaAsBlank`).
- [MS-OI29500], latest revision: Office implementation notes for the chart elements above. Where PowerPoint renders differently from the standard, this chapter follows PowerPoint and names the deviation.
- M. Bruls, K. Huizing, J. J. van Wijk, "Squarified Treemaps", Data Visualization 2000 (Proc. Joint Eurographics and IEEE TCVG Symposium on Visualization), pp. 33–42.
- R. J. Hyndman, Y. Fan, "Sample Quantiles in Statistical Packages", The American Statistician 50(4), 1996 (definitions 6 and 7 used for exclusive and inclusive quartiles).
- D. W. Scott, "On optimal and data-based histograms", Biometrika 66(3), 1979 (normal reference rule for automatic bin width).
- P. S. Heckbert, "Nice Numbers for Graph Labels", Graphics Gems, 1990 (nice-number rounding).
- CIE 15:2018 Colorimetry and G. Sharma, W. Wu, E. N. Dalal, "The CIEDE2000 Color-Difference Formula", Color Research and Application 30(1), 2005 (series color distinctness lint).
- G. M. Machado, M. M. Oliveira, L. A. F. Fernandes, "A Physiologically-based Model for Simulation of Color Vision Deficiency", IEEE TVCG 15(6), 2009 (color-vision-deficiency simulation for lint).
- WCAG 2.2 §1.4.3 (text contrast), §1.4.11 (non-text contrast), §1.1.1 (text alternatives).
- ISO 32000-2:2020 §14.8 (tagged PDF) and ISO 14289-2:2024 (PDF/UA-2), `Figure` and `Table` structure elements, used through the structure tags of [03](03-display-list.md) §4.8.

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Chart frame | The `p:graphicFrame` that hosts a chart (`ChartFrame` in [16](16-charts-model-data.md) §3). Its extents define the chart space. |
| Chart area | The rectangle of the chart space, filled and outlined with `c:chartSpace/c:spPr`. |
| Plot area (outer) | The rectangle that contains the data area plus tick labels, tick marks and axis titles. `c:layoutTarget val="outer"` addresses it. |
| Plot area (inner) | The data area bounded by the axes, where series are drawn and clipped. `c:layoutTarget val="inner"` addresses it. |
| Axis band | The strip between the inner and outer plot area that holds one axis's tick marks, tick labels, display-units label and title. |
| Scale | The resolved numeric mapping of an axis: minimum, maximum, major and minor unit, log base, orientation, crossing value, time units. |
| Slot | The length along a category axis available to one category (between tick marks) or one tick (on tick marks). |
| Render input | An immutable snapshot of the chart's effective values and plotted data, taken once per render from [16](16-charts-model-data.md). |
| Layout pass | One iteration of measuring tick labels and recomputing the inner plot area. |
| Provisional constant | A numeric parameter of this chapter whose value comes from observing PowerPoint renders of team-made files. Its default is a starting value that the calibration tasks of E17 confirm or replace against the corpus. |

Units: the model stores EMU. Layout computes in points as `double` (1 pt = 12,700 EMU) relative to the chart frame's top-left corner, unrotated. The display list receives `float` points ([03](03-display-list.md) §3). Public layout results use `Length`.

### 3.2 Pipeline

```
ChartFrame + effective values ([16])
   │  ChartRenderInputBuilder: plotted values after plotVisOnly, dispBlanksAs and dispNaAsBlank,
   │  formatted strings, effective formats, automatic colors
   ▼
ChartLayoutEngine
   1 chart area insets ─ 2 title ─ 3 legend ─ 4 data table band ─ 5 plot area outer
   6 axis scaling ⇄ tick-label measurement (≤ MaxLayoutIterations passes) ─ 7 inner plot area
   8 family geometry (2D or 3D projection) ─ 9 data labels, trendlines, error bars ─ 10 ChartLayout
   ▼
ChartSceneEmitter → display-list commands in chart z-order ([03], via the scene builder of [24])
   ▼
Rendering, PDF, XPS, SVG, EMF, HTML backends; ChartSnapshotService; DeckView layout provider; vision marks
```

Every consumer (slide rendering, `GetActualLayout`, snapshots, DeckView layout fields, vision marks, rendering lint) uses the same `ChartLayoutEngine`, so numbers reported to callers and agents match what is drawn.

### 3.3 Public API sketch

```csharp
namespace PowerSharp.Rendering.Charts;

// Computed layout. Covers the inventoried Charts.IActualLayout. Coordinates are relative to the chart
// frame's top-left corner, in the frame's unrotated space.
public sealed class ChartLayout
{
    public long ModelVersion { get; }                 // Presentation.Version the layout was computed from
    public ChartBox ChartArea { get; }
    public ChartBox PlotAreaOuter { get; }
    public ChartBox PlotAreaInner { get; }
    public ChartTextLayout? Title { get; }            // null when no title is drawn
    public LegendLayout? Legend { get; }
    public ChartBox? DataTable { get; }
    public IReadOnlyList<AxisLayout> Axes { get; }
    public IReadOnlyList<SeriesLayout> Series { get; }
    public bool Converged { get; }                    // false when MaxLayoutIterations was reached (PS1701)
    public IReadOnlyList<ChartLayoutNote> Notes { get; } // non-fatal facts: hidden labels, truncated legend, skipped values
    public ChartHit? HitTest(Length x, Length y);     // topmost element at a point, with its ElementRef steps
}

public readonly record struct ChartBox(Length X, Length Y, Length Width, Length Height)
{
    public Length Right => X + Width;
    public Length Bottom => Y + Height;
}

public sealed record ChartTextLayout(ChartBox Bounds, Angle Rotation, string Text, int LineCount, bool Truncated);

public sealed record LegendLayout(
    ChartBox Bounds, LegendFlow Flow, int Columns, int Rows,
    IReadOnlyList<LegendEntryLayout> Entries,          // drawn entries in drawing order
    int DeletedEntryCount, int TruncatedEntryCount);
public enum LegendFlow { Vertical, Horizontal }
public sealed record LegendEntryLayout(
    int EntryIndex, LegendItemSource Source, int? SeriesIndex, int? PointIndex, int? TrendlineIndex,
    ChartBox Bounds, ChartBox KeyBounds, ChartTextLayout Text);
// LegendItemSource is [16]'s enum (PowerSharp.Charts, used by Legend.GetEntries()); this chapter also needs
// its Branch (treemap and sunburst branches) and ColorScale (region maps) members.

public sealed record AxisLayout(
    AxisRole Role, bool Deleted, AxisScale Scale,
    ChartBox? LineBounds, ChartBox BandBounds,
    IReadOnlyList<TickLabelLayout> TickLabels, int TickLabelSkip, int TickMarkSkip,
    Angle TickLabelRotation, int TickLabelLines, int HiddenTickLabelCount,
    ChartTextLayout? Title, ChartTextLayout? DisplayUnitsLabel);
// AxisRole is [16]'s enum (PowerSharp.Charts): PrimaryCategory, PrimaryValue, SecondaryCategory, SecondaryValue, Series.

public sealed record AxisScale(
    double Minimum, double Maximum, double MajorUnit, double MinorUnit,
    double? LogBase, bool Reversed, double CrossingValue,
    TimeUnit? BaseTimeUnit, TimeUnit? MajorTimeUnit, TimeUnit? MinorTimeUnit,
    double DisplayUnitDivisor, bool MinimumIsAuto, bool MaximumIsAuto, bool MajorUnitIsAuto, bool MinorUnitIsAuto);

public sealed record TickLabelLayout(int Index, int Level, double Value, string Text, ChartBox Bounds, Angle Rotation);

public sealed record SeriesLayout(
    int SeriesIndex,                                   // position in Chart.Series, as in the ref step series:N
    ChartGroupKind GroupKind, bool OnSecondaryAxis,
    IReadOnlyList<DataPointLayout> Points,
    IReadOnlyList<TrendlineLayout> Trendlines,
    ErrorBarLayout? XErrorBars, ErrorBarLayout? YErrorBars);

public sealed record DataPointLayout(
    int PointIndex, PointGeometryKind Kind, ChartBox Bounds,
    DataLabelLayout? Label, bool Clipped, bool NotPlotted);
public enum PointGeometryKind { Bar, Slice, RingSegment, Marker, Bubble, AreaVertex, Box, Tile, Region, Funnel, None }

public sealed record DataLabelLayout(
    ChartTextLayout Text, DataLabelPosition? EffectivePosition, // null for a label at a manual place
    bool IsManual, bool HasLeaderLine, bool Overlaps);

public sealed record TrendlineLayout(int TrendlineIndex, TrendlineFit? Fit, ChartTextLayout? Label)
{
    public ChartBox? Bounds { get; init; }             // around the drawn line; null when none is drawn
}
public sealed record ErrorBarLayout(IReadOnlyList<(int PointIndex, double Minus, double Plus)> Amounts)
{
    public ChartBox? Bounds { get; init; }             // around all bars of the direction
}

public sealed record ChartHit(IReadOnlyList<RefStep> Steps, ChartBox Bounds); // steps from chart to the element
public sealed record ChartLayoutNote(ChartLayoutNoteKind Kind, int Count, string? Code, string Message);
public enum ChartLayoutNoteKind
{
    NotConverged, ValuesOffLogarithmicAxis, TrendlineNotComputed, InputNormalized, KindNotDrawn, LimitReached,
    ValuesSkipped, ViewClamped, TickLabelsHidden, LegendTruncated, DataLabelsOverlap, MapNotDrawn, BinsClamped
}

public sealed record ChartLayoutOptions
{
    public FontOptions? Fonts { get; init; }                         // [12]; default provider when null
    public ChartRenderParameters Parameters { get; init; } = ChartRenderParameters.Default;
    public ChartStrings Strings { get; init; } = ChartStrings.Default;
    public ChartRenderLimits Limits { get; init; } = ChartRenderLimits.Default; // section 8.2
    public bool IncludePoints { get; init; } = true;                 // per-point boxes
    public bool IncludeLabels { get; init; } = true;                 // tick-label and data-label boxes
    public bool IncludeTrace { get; init; }                          // Enhancement: layout decision trace
}

public static class ChartLayoutExtensions
{
    public static ChartLayout GetActualLayout(this ChartFrame frame, ChartLayoutOptions? options = null, CancellationToken ct = default);
}
```

Statistics helpers are public but advanced so callers and agents can obtain the same numbers the renderer draws:

```csharp
[EditorBrowsable(EditorBrowsableState.Advanced)]
public static class ChartMath
{
    public static TrendlineFit? FitTrendline(ReadOnlySpan<double> x, ReadOnlySpan<double> y, TrendlineSpec spec);
    public static ErrorAmounts ComputeErrorAmounts(ReadOnlySpan<double> y, ErrorBarSpec spec);
    public static BoxStatistics ComputeBoxStatistics(ReadOnlySpan<double> values, QuartileMethod method);
    public static HistogramBins ComputeHistogramBins(ReadOnlySpan<double> values, HistogramBinningSpec spec);
    public static void Squarify(ReadOnlySpan<double> sizes, RectD bounds, Span<RectD> result);
}

public sealed record TrendlineSpec(TrendlineType Type);   // Order, Period, Forward, Backward, Intercept
public sealed record ErrorBarSpec(ErrorBarValueType ValueType, double Value = 1);   // Plus, Minus for custom amounts
public sealed record ErrorAmounts(IReadOnlyList<double> Plus, IReadOnlyList<double> Minus, double? Center);

public sealed record TrendlineFit(
    TrendlineType Type, IReadOnlyList<double> Coefficients, double? RSquared,
    double DomainStart, double DomainEnd, string EquationText, string? RSquaredText);
```

Tuning parameters are records with provisional defaults (section 6.1). They are advanced API so tests and calibration tools can vary them; normal callers never set them:

```csharp
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record ChartRenderParameters
{
    public static ChartRenderParameters Default { get; } = new();
    public AxisScalingParameters AxisScaling { get; init; } = new();
    public ChartLayoutParameters Layout { get; init; } = new();
    public ChartGeometryParameters Geometry { get; init; } = new();
}

[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record AxisScalingParameters
{
    public double ZeroBaselineRatio { get; init; } = 1.0 / 6.0;       // 16.667 % rule
    public double HeadroomFraction { get; init; } = 0.05;
    public double NarrowRangeExtension { get; init; } = 0.5;
    public double CoordinateRangeExtension { get; init; } = 0.05;     // scatter and bubble axes
    public IReadOnlyList<double> NiceMantissas { get; init; } = [1, 2, 5];
    public int MaxIntervals { get; init; } = 10;
    public int ReservedLabelHeights { get; init; } = 2;               // vertical value axes
    public double MinHorizontalSpacingEm { get; init; } = 4.2;        // horizontal value axes, down to MaxFractionWidthEm
    public double HorizontalSpacingPerDigitEm { get; init; } = 0.7;
    public double HorizontalSpacingOffsetEm { get; init; } = -0.1;
    public double HorizontalMarginEm { get; init; } = 1.5;
    public double MaxFractionWidthEm { get; init; } = 1.39;
    public int MinorDivisions { get; init; } = 5;
    public double MinDateSpacingEm { get; init; } = 1.34;             // date axes, down to MinDaysOfYearBase
    public double MinDateLabelEm { get; init; } = 1.15;
    public int DaysPerLabelForMonths { get; init; } = 15;
    public int SlotsPerLabelForYears { get; init; } = 181;
    public int DaysPerWeek { get; init; } = 7;
    public int MinDaysOfMonthBase { get; init; } = 28;
    public int MinDaysOfYearBase { get; init; } = 365;
}

public sealed record ChartStrings   // localizable default texts; English defaults
{
    public static ChartStrings Default { get; } = new();
    public string ChartTitle { get; init; } = "Chart Title";
    public string AxisTitle { get; init; } = "Axis Title";
    public string OtherSlice { get; init; } = "Other";
    public string Increase { get; init; } = "Increase";
    public string Decrease { get; init; } = "Decrease";
    public string Total { get; init; } = "Total";
    public string ParetoLine { get; init; } = "Pareto";
    public IReadOnlyDictionary<BuiltInDisplayUnit, string> DisplayUnits { get; init; } = DefaultDisplayUnitNames;
    public IReadOnlyDictionary<TrendlineType, string> TrendlineNames { get; init; } = DefaultTrendlineNames; // "Linear ({0})"
}
```

The snapshot service implements the core interface from [01](01-architecture.md) §3.2:

```csharp
public sealed class ChartSnapshotService : IChartSnapshotService
{
    public ChartSnapshot Render(ChartFrame frame, ChartSnapshotRequest request, CancellationToken ct = default);
}
public sealed record ChartSnapshotRequest(
    ChartSnapshotFormat Format = ChartSnapshotFormat.Png,   // Png, Emf, Svg
    double Dpi = 192, bool TransparentBackground = false, FontOptions? Fonts = null);
public sealed record ChartSnapshot(ChartSnapshotFormat Format, ReadOnlyMemory<byte> Bytes, int PixelWidth, int PixelHeight, long ModelVersion);
```

Enhancement API (sections 4.15 to 4.19):

```csharp
// Composed into the scene render options of [24] as RenderOptions.Charts (proposed).
public sealed record ChartRenderOptions
{
    public ChartAccessibilityOptions Accessibility { get; init; } = new();
    public bool ColorVisionSafe { get; init; }              // pattern, dash and marker overlays (render only)
    public bool ResolveLabelCollisions { get; init; }       // opt-in, exports only; PowerPoint never moves labels
}
public sealed record ChartAccessibilityOptions
{
    public HiddenDataTableMode DataTable { get; init; } = HiddenDataTableMode.Auto; // Auto: backends with StructureTags
    public bool UseSummaryAltText { get; init; } = true;   // ChartSummary candidate when descr is empty
    public int MaxDataTableCells { get; init; } = 2_000;
}
public enum HiddenDataTableMode { Off, Auto, Always }

public sealed partial class ChartLayout
{
    public IReadOnlyList<ChartLayoutDecision> Trace { get; }   // empty unless ChartLayoutOptions.IncludeTrace
}
public sealed record ChartLayoutDecision(
    ChartDecisionKind Kind, IReadOnlyList<string> RefSteps, string Reason,
    IReadOnlyDictionary<string, double> Measured);
public enum ChartDecisionKind
{
    ScaleRule, IntervalBudget, LabelStrategy, LabelHidden, LegendTruncated, LabelMoved,
    LayoutFallback, IterationSummary, LimitApplied, TrendlineSkipped
}

public static class ChartReadability
{
    public static ChartReadabilityScore Evaluate(ChartLayout layout, ChartReadabilityOptions? options = null);
}
public sealed record ChartReadabilityScore(int Score, IReadOnlyList<ReadabilityFactor> Factors);
public sealed record ReadabilityFactor(string Name, double Measured, double Penalty);

// Implements [16]'s hook; callers pass it as ChartRecommendationOptions.Readability.
public sealed class ChartReadabilityScorer : IChartReadabilityScorer
{
    public ChartReadabilityScorer(ChartLayoutOptions? options = null);
    public double Score(ChartSpec candidate, Size bounds);   // ChartReadabilityScore.Score / 100, in [0, 1]
}
```

Internally, each chart family implements `IChartFamilyRenderer` (`Measure`, `Layout`, `Emit`); the engine holds a static table indexed by `ChartGroupKind` and chartEx layout ID (no reflection, AP6).

### 3.4 Invariants

1. Layout is a pure function of (render input, fonts, parameters, strings). It never mutates the model and never writes caches back into it.
2. Every drawn element has exactly one box in `ChartLayout`, and every box in `ChartLayout` corresponds to drawn content or to an explicitly reported hidden element.
3. Series geometry never extends beyond the inner plot area; text and markers may.
4. Values that cannot be plotted (non-finite, non-positive on log axes, hidden) produce no geometry and are counted in `ChartLayout.Notes`.

## 4. Functional requirements

### 4.1 Pipeline and integration

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHR-001 | Scene construction MUST render every chart frame through `ChartLayoutEngine` and `ChartSceneEmitter` into the slide display list, never by drawing directly to a backend (AP4). | P0 | M4 | A |
| FR-CHR-002 | The render input MUST be built from the effective values of [16] only (formats, automatic colors, text properties, defaults); the engine MUST NOT re-implement chart inheritance or color rotation. | P0 | M4 | U |
| FR-CHR-003 | The render input MUST apply `c:plotVisOnly`, `c:dispBlanksAs` and `c16r3:dispNaAsBlank` before layout, so that hidden series, hidden points and blanks are resolved once for all consumers. | P0 | M4 | U |
| FR-CHR-004 | Layout and emission MUST be pure and deterministic: the same model version, fonts, parameters and strings MUST produce an identical `ChartLayout` and an identical debug-serialized display list on every platform. | P0 | M4 | U |
| FR-CHR-005 | The engine MUST support every one of the 82 `ChartType` presets of [16] and any combination of chart groups that [16] accepts, including primary and secondary axis groups in one plot area. | P0 | M4 | V |
| FR-CHR-006 | A chart group or chartEx layout the engine does not recognise MUST be skipped with `PS1705`; if the frame carries an `mc:Fallback` picture, that picture MUST be drawn instead of the chart. | P0 | M4 | U |
| FR-CHR-007 | Charts MUST render on slides, layouts, masters, notes pages and handouts, and in group shapes, using the composed transform of the frame from [24]. | P0 | M4 | V |
| FR-CHR-008 | Rendering MUST honour cancellation between series and between chart elements, and MUST report the chart frame in progress when one is supplied by the caller. | P1 | M4 | U |
| FR-CHR-009 | A chart whose frame has zero width or height MUST produce no drawing commands and no error. | P1 | M4 | U |

### 4.2 Layout engine

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHR-010 | The engine MUST compute the chart area as the frame rectangle and inset it by `ChartAreaPadding` before placing elements. | P0 | M4 | U |
| FR-CHR-011 | When a title is shown and has no manual layout, the engine MUST center it horizontally at the top of the chart area, wrap it at `TitleMaxWidthFraction` of the chart width, and reserve its height plus `ElementGap` unless `c:overlay` is true. | P0 | M4 | V |
| FR-CHR-012 | Title presence and text MUST be [16]'s effective title text (its §6.7 rules: explicit title, automatic title for single-series charts unless `c:autoTitleDeleted`); a null text MUST draw no title and reserve no space. | P0 | M4 | V |
| FR-CHR-013 | Automatic title texts (series name, "Chart Title") MUST be taken from [16] and only localized at render time through `ChartStrings.ChartTitle`; the renderer MUST NOT apply other title defaults. | P0 | M4 | U |
| FR-CHR-014 | The legend MUST be placed at its effective position (`r`, `l`, `t`, `b`, `tr`) with the flows and size limits of section 6.4, and MUST reserve its band plus `ElementGap` unless `c:overlay` is true. | P0 | M4 | V |
| FR-CHR-015 | A legend with a manual layout MUST be placed at its manual rectangle; as PowerPoint does, it MUST still reserve the space of its automatic place unless `c:overlay` is true. | P0 | M4 | V |
| FR-CHR-016 | A data table MUST reserve a band below the inner plot area sized by section 6.2.4 and MUST replace the category tick labels of the axis it aligns with. | P1 | M4 | V |
| FR-CHR-017 | The outer plot area MUST be the rectangle left after title, legend and data-table bands, inset by `PlotAreaPadding`. | P0 | M4 | U |
| FR-CHR-018 | The inner plot area MUST be found by the iterative pass of section 6.2.3: scale every axis, measure its tick labels and titles, subtract the axis bands, and repeat until no edge moves by more than 0.25 pt or `MaxLayoutIterations` (default 4) passes ran. | P0 | M4 | U |
| FR-CHR-019 | When iteration stops at `MaxLayoutIterations` without converging, the engine MUST use the last pass, set `ChartLayout.Converged` to false and report `PS1701`. | P1 | M4 | U |
| FR-CHR-020 | Manual layouts MUST be evaluated with the `xMode`, `yMode`, `wMode` and `hMode` rules of section 6.2.2 for the plot area, legend, title, axis titles, display-units labels, data labels and trendline labels. | P0 | M4 | U |
| FR-CHR-021 | A plot-area manual layout with `layoutTarget` inner MUST fix the inner plot area and place axis bands outside it; with `layoutTarget` outer it MUST fix the outer plot area and derive the inner area by the iterative pass. | P0 | M4 | V |
| FR-CHR-022 | Chart and axis title manual layouts MUST use only `x` and `y`; `w` and `h` MUST be ignored for titles, as PowerPoint does. | P1 | M4 | U |
| FR-CHR-023 | A manual rectangle that reaches out of the chart area MUST be moved back into it; a layout that section 6.2.2 calls invalid, or whose size is not positive, MUST fall back to automatic layout with `PS1704`. | P1 | M4 | U |
| FR-CHR-024 | Pie, doughnut and of-pie plot areas MUST use the largest centered square (of-pie: the two-plot bounding box of section 6.9.6) inside the inner plot area. | P0 | M4 | V |
| FR-CHR-025 | Radar plot areas MUST reserve space for category labels around the web and use the largest centered circle that remains. | P0 | M4 | V |
| FR-CHR-026 | 3D charts MUST fit the projected bounding box of the 3D scene, including axis labels, into the inner plot area while preserving the projection's aspect ratio (section 6.10.5). | P0 | M4 | V |

### 4.3 Axis scaling

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHR-030 | Automatic value-axis scaling MUST implement section 6.3 with every constant taken from `AxisScalingParameters`; constants are observed PowerPoint behaviour and MUST be confirmed by TR-CHR-020. | P0 | M4 | U |
| FR-CHR-031 | When the minimum is automatic and all plotted values are non-negative, the axis minimum MUST be zero if the data range exceeds `ZeroBaselineRatio` (1/6) of the data maximum, and otherwise MUST be the data minimum less `NarrowRangeExtension` (1/2) of the range, or less `CoordinateRangeExtension` (5%) on both axes of scatter and bubble charts, floored to the major unit. | P0 | M4 | U |
| FR-CHR-032 | The mirror rule MUST apply to all non-positive data: the axis maximum MUST be zero if the range exceeds 1/6 of the absolute data minimum, otherwise the data maximum plus the extension of FR-CHR-031, ceiled to the major unit. | P0 | M4 | U |
| FR-CHR-033 | An automatic maximum on the positive side MUST be the data maximum plus `HeadroomFraction` (5%) of the distance from the data maximum to the unrounded axis minimum (section 6.3.2), ceiled to the major unit; an automatic minimum on the negative side MUST be computed symmetrically. The radius axis of a radar chart and percent-stacked axes MUST have no headroom. | P0 | M4 | U |
| FR-CHR-034 | An automatic major unit MUST be the smallest value m·10^k with m in `NiceMantissas` ({1, 2, 5}) for which the unrounded axis range has no more major intervals than the interval budget, which is derived from the axis length and the label font and is at most `MaxIntervals` (10) (section 6.3.3). | P0 | M4 | U |
| FR-CHR-035 | The minimum and maximum MUST be rounded to the major unit once; the major unit MUST NOT be recomputed when rounding adds an interval beyond the budget. | P0 | M4 | U |
| FR-CHR-036 | An automatic minor unit MUST be the major unit divided by `MinorDivisions` (5). | P0 | M4 | U |
| FR-CHR-037 | Fixed `c:min`, `c:max`, `c:majorUnit` and `c:minorUnit` MUST be honoured; with only one bound fixed the other MUST be a whole number of major units away from it; a fixed minor unit larger than the automatic major unit MUST replace that unit; a fixed minimum not below a fixed maximum MUST be reported with `PS1704` and both treated as automatic. | P0 | M4 | U |
| FR-CHR-038 | Degenerate data MUST be scaled as section 6.3.4 states: no plotted values gives 0 to 1.2; all values equal and positive gives 0 to the headroom-ceiled value; all zero gives 0 to 1; all equal and negative gives the mirror. | P0 | M4 | U |
| FR-CHR-039 | Stacked groups MUST scale on all per-category partial sums, where bars add positive and negative values separately and lines and areas add them together; percent-stacked groups MUST scale on the partial sums of the shares, without headroom. | P0 | M4 | U |
| FR-CHR-040 | Display units MUST divide tick-label values by the unit's divisor (built-in or `c:custUnit`) without changing the scale, and MUST show the display-units label when `c:dispUnitsLbl` is present. | P0 | M4 | V |
| FR-CHR-041 | Logarithmic axes MUST scale by whole powers of `logBase` (2 to 1000) that enclose the smallest and largest positive values and 1, MUST ignore non-positive values with `PS1702`, and MUST treat a major unit as a multiplicative factor (default: the smallest power of `logBase` that fits the interval budget). | P0 | M4 | U |
| FR-CHR-042 | Date axes MUST choose an automatic base unit (days, months or years) from the smallest distance of the plotted dates, an automatic major unit from the axis length and the label size, and automatic bounds equal to the first and last date, as section 6.3.6 states. | P0 | M4 | U |
| FR-CHR-043 | A category axis with `c:auto` true whose categories are all dates MUST be laid out as a date axis; otherwise it MUST be laid out as a text axis. | P0 | M4 | U |
| FR-CHR-044 | Category positions MUST follow `c:crossBetween`: `between` centers category i in slot i of n equal slots; `midCat` places category i on tick i of n − 1 equal intervals (one category is centered). Without the element an axis is `midCat` when all its groups are area groups, else `between` (measured). | P0 | M4 | U |
| FR-CHR-045 | `c:orientation maxMin` MUST reverse the axis direction for scale, categories, tick labels and the side on which the crossing axis meets it. | P0 | M4 | V |
| FR-CHR-046 | Axis crossing MUST implement `autoZero`, `min`, `max` and `c:crossesAt` for value and category axes as section 6.3.8 states, including clamping a crossing value outside the scale to the nearer bound. | P0 | M4 | U |
| FR-CHR-047 | Secondary axes MUST scale independently from the series of secondary-axis groups; a deleted secondary category axis MUST still position the secondary series using the primary categories. | P0 | M4 | V |
| FR-CHR-048 | Scatter and bubble x axes MUST use the value-axis algorithm on x values; when any x value of a series is non-numeric, that series MUST use the 1-based point index as x. | P0 | M4 | U |
| FR-CHR-049 | Tick values MUST be generated as integer multiples of the major unit from the minimum and rounded to 15 significant digits before formatting, so no floating-point residue (such as 0.30000000000000004) appears in labels. | P0 | M4 | U |

### 4.4 Axis labels and titles

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHR-050 | Value tick labels MUST be formatted with the axis number format, or, when `sourceLinked` is true, the source format of the first plotted series on the axis, through the number-format engine of [16]; percent-stacked axes without an explicit format MUST use `0%`. | P0 | M4 | U |
| FR-CHR-051 | Category tick labels MUST show the effective category text; numeric and date categories MUST be formatted with the axis format or their source format. | P0 | M4 | U |
| FR-CHR-052 | Horizontal category labels without explicit rotation MUST be fitted by the ordered strategy of section 6.5.2: for every label, then for every second one and so on, one line or lines that break between words, rotation −45°, rotation −90°. Measured in PowerPoint 16.0 build 20625. | P0 | M4 | V |
| FR-CHR-053 | An explicit `a:bodyPr rot` on axis text MUST be used as the label angle with no automatic rotation; automatic skipping MUST still apply when `c:tickLblSkip` is absent. | P0 | M4 | V |
| FR-CHR-054 | An explicit `c:tickLblSkip` or `c:tickMarkSkip` MUST be used as given, even when labels then overlap. | P0 | M4 | U |
| FR-CHR-055 | Vertical category axes (bar charts) MUST keep labels horizontal, wrap them within `MaxCategoryBandFraction` of the outer plot area as far as the lines fit in the slot, end a longer text with an ellipsis, and skip labels when a line is higher than the slot. | P0 | M4 | V |
| FR-CHR-056 | Value-axis labels MUST never be skipped automatically; when they cannot fit, the major unit of FR-CHR-034 MUST be larger instead (section 6.3.3). | P0 | M4 | U |
| FR-CHR-057 | Multi-level category axes MUST draw one label row per level, innermost next to the axis, with outer labels centered over the span of their child categories and divider lines between groups, as section 6.5.3 states. | P0 | M4 | V |
| FR-CHR-058 | With `c:noMultiLvlLbl` true, a multi-level category axis MUST draw a single row with the text of the innermost level, and below it, on lines of their own, the texts of the outer groups at the first category of each group (measured). | P2 | M4 | U |
| FR-CHR-059 | `c:lblAlgn` (`ctr`, `l`, `r`) and `c:lblOffset` (0 to 1000, percent of the default gap) MUST position category labels. | P1 | M4 | U |
| FR-CHR-060 | `c:tickLblPos` MUST place tick labels next to the axis line (`nextTo`), at the low or high end of the crossing axis (`low`, `high`), or not at all (`none`). | P0 | M4 | V |
| FR-CHR-061 | Axis titles MUST be placed outside the tick labels, centered on the axis band, MUST show `ChartStrings.AxisTitle` when they have no `c:tx`, and vertical-axis titles MUST default to −90° rotation unless their `a:bodyPr` states otherwise. A title stays at the side of its axis when `c:tickLblPos` puts the labels at the other one, and the title of a deleted axis is drawn (measured). | P0 | M4 | V |
| FR-CHR-063 | The display-units label MUST be placed between the value axis labels and the axis title (`DisplayUnitGap` away from it), at the upper or right end of the axis, rotated like a vertical-axis title, with text from `c:dispUnitsLbl/c:tx` or the `ChartStrings.DisplayUnits` name of the unit. | P1 | M4 | V |
| FR-CHR-064 | End tick labels that would extend beyond the chart area MUST enlarge the corresponding axis band instead of being clipped. | P1 | M4 | V |
| FR-CHR-065 | Radar category labels MUST be placed outside the web at each spoke, aligned away from the center; radar value labels MUST be drawn along the first spoke. | P0 | M4 | V |
| FR-CHR-066 | Series-axis labels of 3D charts MUST show the effective series names along the depth axis, with `c:tickLblSkip` honoured. | P1 | M4 | V |

### 4.5 Legend

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHR-070 | The legend MUST draw the items returned by [16]'s `Legend.GetEntries()`, keeping their content, order, text and entry index ([16] §6.6), and MUST NOT build its own entry list. | P0 | M4 | U |
| FR-CHR-071 | Series items MUST be drawn by chart group in the order of section 6.4.1, reversed for the groups whose series lie above each other so that they read like the chart, without changing entry indices. | P0 | M4 | V |
| FR-CHR-072 | Automatic item texts from [16] (series names, trendline names such as "Linear (Series1)", band ranges) MUST only be localized at render time through `ChartStrings`, never recomposed. | P0 | M4 | U |
| FR-CHR-073 | Items flagged `IsDeleted` MUST NOT be drawn and MUST be counted in `LegendLayout.DeletedEntryCount`. | P0 | M4 | U |
| FR-CHR-074 | Vertical legends (`l`, `r`, `tr`) MUST stack entries in one column whose width is bounded by `LegendMaxWidthFraction`, wrapping entry text that is wider. | P0 | M4 | V |
| FR-CHR-075 | Horizontal legends (`t`, `b`) MUST arrange entries in a row-major grid with equal column widths, as many columns as fit, and a height bounded by `LegendMaxHeightFraction`. | P0 | M4 | V |
| FR-CHR-076 | Entries that do not fit the legend bounds MUST be omitted from drawing and counted in `LegendLayout.TruncatedEntryCount`. | P0 | M4 | U |
| FR-CHR-077 | Legend keys MUST be drawn per series kind as section 6.4.3 states (fill swatch, line with optional marker, bubble, band swatch, gradient bar), using the effective series or point formatting. | P0 | M4 | V |
| FR-CHR-078 | Per-entry text formatting from `c:legendEntry/c:txPr` MUST override the legend text format for that entry. | P1 | M4 | V |

### 4.6 Data labels

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHR-080 | Data-label text MUST be composed from the enabled fields in the fixed order value-from-cells, series name, category name (x value for scatter and bubble), value (y value), percentage, bubble size, joined by the effective separator. | P0 | M4 | U |
| FR-CHR-081 | The value field MUST use the label's number format when it is not source-linked, otherwise the point's source format, otherwise `General`; the percentage field MUST default to `0%`. | P0 | M4 | U |
| FR-CHR-082 | Percentages MUST be computed only for pie, doughnut and of-pie groups, as the point value with its sign divided by the sum of absolute plotted values of the series; in the format `0%` the percentages of a series MUST be rounded so that their sizes add up to 100 (largest remainders first); percentage requests on other groups MUST be ignored. | P0 | M4 | U |
| FR-CHR-083 | Rich-text labels (`c:tx/c:rich`) MUST be drawn with their own runs, and field runs (`a:fld` of types VALUE, SERIESNAME, CATEGORYNAME, PERCENTAGE, BUBBLESIZE, CELLRANGE, CELLREF) MUST be replaced with the current computed field text. | P0 | M4 | V |
| FR-CHR-084 | Value-from-cells text MUST come from the `c15:dlblRangeCache` entry for the point, and MUST be empty when the cache has no entry; its separator stays before the other fields, as in PowerPoint (", 6"). | P1 | M4 | U |
| FR-CHR-085 | `showLegendKey` MUST draw the series or point legend key before the label text, sized to the label's first line. A label without a text MUST NOT draw its key. | P1 | M4 | V |
| FR-CHR-086 | Labels MUST be placed by the position rules of section 6.6 for every `c:dLblPos` value valid for the chart family; an invalid position MUST be replaced by the family default with `PS1704`. | P0 | M4 | V |
| FR-CHR-087 | Pie `bestFit` labels MUST be placed inside the slice when the whole label box fits in the slice sector, and otherwise outside with the collision resolution of section 6.6.4. | P0 | M4 | V |
| FR-CHR-088 | Labels outside pie and doughnut groups MUST NOT be moved to avoid collisions, matching PowerPoint; overlaps MUST be recorded in `DataLabelLayout.Overlaps` for lint. | P0 | M4 | U |
| FR-CHR-089 | Manually positioned labels (`c:dLbl/c:layout`) MUST be offset from their default position by the factor-mode rules of section 6.2.2, and `c15:layout` sizes MUST set the label box size with text wrapped inside it. | P0 | M4 | V |
| FR-CHR-090 | Leader lines MUST be drawn for pie and of-pie labels unless `c:showLeaderLines` is false, and for other groups only when `c15:showLeaderLines` is true, when the label was moved farther than `LeaderLineMinDistance` from its point. | P0 | M4 | V |
| FR-CHR-091 | Labels whose shape is a callout preset (`c15:spPr` geometry) MUST adjust the callout pointer so its tip touches the label anchor of section 6.6.5. | P1 | M4 | V |
| FR-CHR-092 | Labels of points above the maximum or below the minimum of the axis MUST be hidden when `c:showDLblsOverMax` is effectively false; labels of blank or not-plotted points MUST NOT be drawn. | P0 | M4 | U |
| FR-CHR-093 | Deleted labels (`c:dLbl/c:delete`) MUST not be drawn while the other labels of the series keep their settings. | P0 | M4 | U |
| FR-CHR-094 | Surface charts MUST NOT draw data labels, as PowerPoint does not support them. | P2 | M4 | U |

### 4.7 Trendlines

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHR-100 | Linear, exponential, logarithmic, power, polynomial (order 2 to 6) and moving-average (period 2 to n − 1) trendlines MUST be fitted with the formulas of section 6.7. | P0 | M4 | U |
| FR-CHR-101 | Category-based series MUST use x = 1, 2, …, n (category index); scatter and bubble series MUST use their x values in data order. | P0 | M4 | U |
| FR-CHR-102 | A set intercept (`c:intercept`) MUST constrain linear, exponential and polynomial fits as section 6.7.2 states and MUST be ignored for logarithmic, power and moving-average trendlines. | P0 | M4 | U |
| FR-CHR-103 | Exponential and power fits MUST require positive y values and logarithmic and power fits positive x values; when the data violates this the trendline MUST NOT be drawn and `PS1703` MUST be reported. | P0 | M4 | U |
| FR-CHR-104 | Polynomial fits MUST be computed on centered and scaled x with Householder QR, without fused or vector operations, so that every platform gives the same digits. With fewer than order + 1 distinct x values the order MUST be lowered to their number less one, as in PowerPoint; with fewer than two there is no trendline and `PS1703` MUST be reported. | P0 | M4 | U |
| FR-CHR-105 | `c:forward` and `c:backward` MUST extend the drawn domain in x units (category units for category-based series), and MUST add categories without a label to a category axis as section 6.7.5 states. | P0 | M4 | V |
| FR-CHR-106 | R² MUST be computed as section 6.7.3 states, as the squared correlation of the values with the line in the units of the values; moving averages MUST NOT show R². | P0 | M4 | U |
| FR-CHR-107 | The equation and R² label MUST be formatted as section 6.7.4 states, with superscript exponents, the trendline label number format, and the equation above R² when both are shown. | P0 | M4 | V |
| FR-CHR-108 | Curved trendlines MUST be drawn as polylines sampled at most every 1 pt of plot width (at most 2,000 samples) and clipped to the inner plot area. A curve whose values are all equal MUST NOT be drawn, only its label, as in PowerPoint; a level straight line is drawn. | P0 | M4 | V |

### 4.8 Error bars

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHR-110 | Error amounts MUST be computed for `fixedVal`, `percentage`, `stdDev`, `stdErr` and `cust` with the formulas of section 6.8. | P0 | M4 | U |
| FR-CHR-111 | `stdDev` error bars MUST be centered on the series mean for every point, as PowerPoint draws them; the other kinds MUST be centered on each point's value. | P0 | M4 | V |
| FR-CHR-112 | `c:errBarType` MUST select both, plus or minus directions, and `c:noEndCap` MUST suppress the caps of length `ErrorBarCapLength`. | P0 | M4 | V |
| FR-CHR-113 | `c:errDir` x and y MUST be honoured for scatter and bubble series; other families MUST draw only value-direction bars, horizontal for bar charts. | P0 | M4 | V |
| FR-CHR-114 | Custom error amounts MUST be read per point from `c:plus` and `c:minus`; a single amount is that of every point, and a missing amount MUST draw no bar in that direction. | P0 | M4 | U |
| FR-CHR-115 | Error bars MUST be clipped to the inner plot area. On a logarithmic axis a side that ends at 0 or below MUST be drawn only as a cap at its point, as in PowerPoint. | P1 | M4 | V |

### 4.9 ChartEx families

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHR-120 | Treemaps MUST lay out each level with the squarified algorithm of section 6.11.1 inside the parent rectangle, with children sorted by aggregated size descending and ties kept in data order. | P0 | M4 | U |
| FR-CHR-121 | Treemap parent labels MUST follow `cx:parentLabelLayout`: `banner` reserves a strip at the top of each parent of the top level, `overlapping` draws the parent label over its children, `none` draws no parent labels. | P0 | M4 | V |
| FR-CHR-122 | Treemap and sunburst colors MUST be assigned per top-level branch from the automatic palette of [16], with point overrides (`cx:dataPt`) applied per node. | P0 | M4 | V |
| FR-CHR-123 | Sunbursts MUST draw one ring per hierarchy level, innermost for the top level, with angles proportional to aggregated sizes starting at 12 o'clock and proceeding clockwise, as section 6.11.2 states. | P0 | M4 | V |
| FR-CHR-124 | Hierarchy aggregation MUST sum leaf sizes upward, MUST ignore non-positive and non-finite sizes with `PS1710`, and MUST treat a ragged hierarchy's short branches as leaves at their own depth. | P0 | M4 | U |
| FR-CHR-125 | Histogram bins MUST be computed by section 6.11.3 from `cx:binning`: explicit bin size, explicit bin count, or automatic width by Scott's normal reference rule, with `intervalClosed` right by default. | P0 | M4 | U |
| FR-CHR-126 | Histogram underflow and overflow bins MUST collect values at or below the underflow value and above the overflow value, labelled "≤ u" and "> o"; the automatic limits (`auto`) MUST be the mean minus and plus three standard deviations, and MUST add a bin only when values lie beyond them. | P0 | M4 | U |
| FR-CHR-127 | Histogram bin labels MUST read "[a, b]" for the first bin and "(a, b]" for later bins when intervals are closed on the right (mirrored when closed on the left), with bounds in the General format, whatever the format of the axis and of the values. | P0 | M4 | U |
| FR-CHR-128 | Histogram aggregation by category (`cx:aggregation`) MUST sum values per distinct category text in first-occurrence order. | P1 | M4 | U |
| FR-CHR-129 | The number of histogram bins MUST be limited to `MaxHistogramBins` (default 10,000); excess MUST be clamped by widening the bins, with `PS1712`. | P0 | M4 | U |
| FR-CHR-130 | Pareto charts MUST sort the column values descending and draw the `paretoLine` series as the cumulative percentage on a secondary value axis fixed at 0% to 100%. | P0 | M4 | V |
| FR-CHR-131 | Box-and-whisker statistics MUST be computed per series and category with the quartile method from `cx:statistics` (exclusive by default) as section 6.11.4 states. | P0 | M4 | U |
| FR-CHR-132 | Whiskers MUST extend to the most extreme values within 1.5 × IQR of the box, and values beyond MUST be outliers drawn only when `cx:visibility outliers` is true. | P0 | M4 | V |
| FR-CHR-133 | Mean markers, mean lines and inner (non-outlier) points MUST be drawn when their `cx:visibility` flags are true. | P0 | M4 | V |
| FR-CHR-134 | Waterfall bars MUST float from the running total by each point's value, and points listed in `cx:subtotals` MUST be drawn from the axis to their own value and reset the running total to it. | P0 | M4 | V |
| FR-CHR-135 | Waterfall connector lines MUST be drawn between consecutive bars at the running total when `cx:visibility connectorLines` is true. | P0 | M4 | V |
| FR-CHR-136 | Waterfall increase, decrease and total bars MUST use the effective kind colors of [16] and appear as the three legend entries of FR-CHR-070. | P0 | M4 | V |
| FR-CHR-137 | Funnels MUST draw one centered horizontal bar per category in data order from top to bottom, with widths proportional to the value over the maximum value. | P0 | M4 | V |
| FR-CHR-138 | Region maps MUST be drawn only from cached geometry in `cx:geoCache`; no geographic data may be fetched or bundled. | P0 | M4 | A |
| FR-CHR-139 | When the region-map geometry cannot be decoded, the engine MUST draw the frame's `mc:Fallback` picture if present, otherwise a placeholder with the chart title and a note, and MUST report `PS1706`. | P0 | M4 | U |
| FR-CHR-140 | Decoded region-map polygons MUST be filled from the sequential or diverging color scale of `cx:valueColors` and `cx:valueColorPositions`, and labelled by `cx:regionLabelLayout`. | P2 | M4 | V |

### 4.10 Computed layout API

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHR-150 | `ChartFrame.GetActualLayout(options)` MUST return the `ChartLayout` produced by the same engine and fonts as rendering, for the current model version. | P0 | M4 | U |
| FR-CHR-151 | `ChartLayout` MUST report boxes for the chart area, outer and inner plot area, title, legend and each drawn legend entry, axis lines, axis bands, tick labels, axis titles, display-units labels, data table, every plotted point and every drawn data label. | P0 | M4 | U |
| FR-CHR-152 | `AxisLayout.Scale` MUST report the actual minimum, maximum, major and minor units, log base, time units, display divisor, crossing value and which of them were automatic. | P0 | M4 | U |
| FR-CHR-153 | `ChartLayout.HitTest` MUST return the topmost drawn chart element at a point together with its `ElementRef` steps from [16]. | P1 | M4 | U |
| FR-CHR-154 | Layout results MUST be cached per (chart, model version, options) and invalidated by any model mutation; `IncludePoints` false and `IncludeLabels` false MUST skip per-point and label boxes without changing any other box. | P1 | M4 | U |

### 4.13 Public API shape

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-CHR-001 | `ChartLayout` and its records MUST be public, sealed and immutable in `PowerSharp.Rendering.Charts`, use `Length` and `Angle` for geometry and `IReadOnlyList<T>` for collections, and never return null collections (API2 to API5). | P0 | M4 | A |
| IR-CHR-002 | `GetActualLayout` MUST be an extension method in `PowerSharp.Rendering` (AP6) taking at most one options record, `ChartLayoutOptions`, which validates itself. | P0 | M4 | A |
| IR-CHR-003 | `ChartRenderParameters`, `AxisScalingParameters`, `ChartLayoutParameters`, `ChartGeometryParameters` and `ChartMath` MUST carry `[EditorBrowsable(EditorBrowsableState.Advanced)]`; `ChartStrings` MUST be ordinary public API. | P1 | M4 | A |
| IR-CHR-004 | `ChartSnapshotService`, `ChartSnapshotRequest` and `ChartSnapshot` MUST be public, and `RenderingLayoutServices.Default` MUST expose the service as its `IChartSnapshotService`. | P0 | M4 | A |
| IR-CHR-005 | Family renderers MUST be internal and selected from a static table; 1.0 MUST NOT expose a public extension point for custom chart families. | P1 | M4 | A |
| IR-CHR-006 | `ChartRenderOptions` and `ChartAccessibilityOptions` MUST be sealed records composed into the render and export options of [24] (one `Charts` property), never separate method parameters (API8). | P1 | M4 | A |
| IR-CHR-007 | `ChartReadability`, `ChartReadabilityScore`, `ChartLayoutDecision` and `ChartDecisionKind` MUST be public in `PowerSharp.Rendering.Charts`, with decision and factor names stable across releases because agents read them. | P1 | M4 | A |

### 4.11 Snapshot service

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHR-160 | `ChartSnapshotService` MUST implement `IChartSnapshotService`, whose member `RenderPicture(ChartFrame frame, int dotsPerInch, CancellationToken cancellationToken)` gives the PNG bytes that the PPTX writer needs (empty when the chart cannot be drawn, and 192 dpi in a save) without the core library knowing the types of this chapter, and be provided by `RenderingLayoutServices.Default` for writers that need chart pictures. | P0 | M4 | U |
| FR-CHR-161 | Snapshots MUST be rendered through the chart layout engine and a display-list backend: PNG through [25], EMF and SVG through [29]. | P0 | M4 | U |
| FR-CHR-162 | Snapshot pixel size MUST be the frame extents times `Dpi` / 72 per point, rounded to whole pixels, with a transparent background only when requested. | P0 | M4 | U |
| FR-CHR-163 | Snapshot bytes MUST be identical for identical model version, request and fonts. | P0 | M4 | R |
| FR-CHR-164 | The chartEx writer of [16] MUST be able to request a fallback picture for every chartEx frame through this service; without the service, it keeps the existing fallback as [16] specifies. | P0 | M4 | U |
| FR-CHR-165 | The snapshot service MUST honour the resource limits of section 8 and cancellation, and MUST fail with `ResourceLimitExceededException` rather than produce a partial image. | P0 | M4 | U |

### 4.12 AI surface

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHR-170 | `ChartLayoutViewProvider` MUST add the computed `chart.layout` object of section 12.1 to `DeckView` at detail level `Layout` and above when rendering services are supplied to `Describe`. | P0 | M4 | U |
| FR-CHR-171 | `ChartLayoutViewProvider` MUST add effective rendered series and point colors (theme slot name and hex) to `DeckView` at detail level `Style` and above. | P1 | M4 | U |
| FR-CHR-172 | Without rendering services, `Describe` MUST omit `chart.layout` and set `chart.layoutAvailable` to false instead of failing. | P0 | M4 | U |
| FR-CHR-173 | Vision renders with `MarkScope.ChartElements` MUST place marks on the plot area, title, legend, each axis, each series and (up to `MaxPointMarks`, default 24) each point, with refs from the chart steps of [16]. | P1 | M4 | V |
| FR-CHR-174 | `RenderForVision` with `Crop` set to a chart element ref MUST crop to that element's `ChartLayout` box plus padding, and MUST fail with `PSA1701` when the element is not drawn. | P1 | M4 | U |
| FR-CHR-175 | Rendering lint MUST implement rules PSL1701 to PSL1713 with the checks, thresholds and suggested operations of section 12.4, configurable through `LintOptions`. | P0 | M4 | U |
| FR-CHR-176 | Every chart lint finding MUST carry the chart frame ref and the most specific chart element ref, measured values and, where section 12.4 lists them, `suggestedOps` that clear or reduce the finding when applied. | P0 | M4 | U |
| FR-CHR-177 | Chart rendering lint MUST use the same `ChartLayout` as rendering (FR-AIX-051), so measured values match the drawn chart. | P0 | M4 | V |
| FR-CHR-178 | Chart-internal text MUST be checked by PSL1706 and PSL1707 and MUST be excluded from the generic PSL3823 and PSL3824 rules to avoid duplicate findings. | P1 | M4 | U |
| FR-CHR-179 | `ChartMath` results (trendline equations and R², box statistics, histogram bins) MUST be exposed in `chart.layout` so agents can quote the numbers drawn on the slide. | P2 | M4 | U |

### 4.14 Limits and robustness

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHR-185 | The engine MUST enforce the limits of section 8.2 through `ChartRenderLimits` and MUST report the diagnostics of section 8.1 once per chart and code, with counts, slide, shape ID and chart element ref. | P0 | M4 | U |
| FR-CHR-186 | The engine MUST apply the robustness rules of section 8.3: non-finite and out-of-range values excluded, no input-dependent recursion, and numeric failures confined to the affected element. | P0 | M4 | F |

### 4.15 Standards revisions

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHR-190 | Chart rendering MUST follow ADR-0008 (latest-standards policy): ECMA-376-1:2016 and the latest revisions of [MS-ODRAWXML], [MS-OI29500] and the c14, c15, c16 and chartex extension documentation are normative, and charts written against older editions MUST render with the same engine. | P0 | M4 | A |
| FR-CHR-191 | The revisions of [MS-ODRAWXML] and [MS-OI29500] that sections 5 and 6 follow MUST be recorded with revision number and date in `docs/standards/README.md`, the index owned by FR-GEN-005, and updated in the same change that moves this chapter to a newer revision. | P1 | M4 | M |

### 4.16 Accessible chart output

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHR-195 | Enhancement: when a non-decorative chart frame has no alt text and `UseSummaryAltText` is true, the `Figure` tag MUST carry `ChartSummary.AltText` from [16]'s `chart.CreateSummary()` and the chart title as its title attribute, and `ChartLayout.Notes` MUST record that the alt text was generated. | P1 | M4 | C |
| FR-CHR-196 | Enhancement: with `DataTable` set to `Always`, or `Auto` on a backend that declares `StructureTags`, the emitter MUST add `ChartSummary.Table` right after the chart's `Figure` in reading order as `Table`, `TR`, `TH` and `TD` tags whose text is emitted as glyph runs with no fill and no stroke, so that it is announced but not visible. | P1 | M4 | C |
| FR-CHR-197 | Enhancement: the hidden data table MUST use `ChartSummary.Table.Header` as column headers and the first cell of each row as its row header, keep the summary's cell texts, stop at `MaxDataTableCells` with a final row stating how many values were omitted, and MUST be ignored by backends without structure-tag support; raster output drops it before drawing, so that it changes no pixel. | P1 | M4 | U |
| FR-CHR-198 | Enhancement: vision renders that mark a chart or crop to a chart element MUST attach `ChartSummary.AltText` and the text of `ChartSummary.Table` to the chart's mark entry, so an agent can compare the image with the data. | P1 | M4 | U |

### 4.17 Readability score

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHR-200 | Enhancement: `ChartReadability.Evaluate` MUST compute a deterministic score from 0 to 100 with a per-factor breakdown from the `ChartLayout` measurements used by PSL1701 to PSL1709, with the factors and weights of section 6.16. | P1 | M4 | U |
| FR-CHR-201 | Enhancement: `ChartReadabilityScorer` MUST implement [16]'s `IChartReadabilityScorer` (`double Score(ChartSpec candidate, Size bounds)`, passed as `ChartRecommendationOptions.Readability`) by laying out the candidate on a scratch render input at the given bounds and returning the section 6.16 score divided by 100, without mutating any model. | P2 | M4 | U |
| FR-CHR-202 | Enhancement: the score and its factors MUST appear in `DeckView` as `chart.layout.readability` at detail level `Layout`, and rule PSL1713 MUST report charts scoring below the configured threshold. | P1 | M4 | U |

### 4.18 Optional rendering modes

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHR-205 | Enhancement: with `ColorVisionSafe` set, the renderer MUST overlay series and point area fills with distinct patterns, give line series distinct dash styles and marker symbols, in legend order, per section 6.18, without changing the model or the series colors. | P2 | M4 | V |
| FR-CHR-206 | Enhancement: color-vision-safe overlays MUST also apply to legend keys, data-table keys and data-label keys, and MUST be deterministic; persisting them into the deck MUST be possible through `setSeriesFormat` of [16]. | P2 | M4 | V |
| FR-CHR-207 | Enhancement: with `ResolveLabelCollisions` set, overlapping data labels of non-pie families MUST be moved by the greedy search of section 6.19 to the nearest free valid position, with leader lines for moved labels; the default MUST stay off because PowerPoint never moves these labels. | P2 | M4 | V |

### 4.19 Layout trace and vector output

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHR-210 | Enhancement: with `IncludeTrace` set, `ChartLayout.Trace` MUST record every automatic decision of the kinds in section 6.17 with the element's ref steps, a reason and the measured values that led to it. | P1 | M4 | U |
| FR-CHR-211 | Enhancement: the trace MUST be exposed as `chart.layout.trace` at `DeckView` detail level `Full`, and chart lint findings MUST cite the trace decision behind them (for example the label strategy behind PSL1702). | P1 | M4 | U |
| FR-CHR-212 | Enhancement: recording the trace MUST NOT change any layout result, and slide rendering MUST NOT record it unless asked. | P1 | M4 | U |
| FR-CHR-215 | Enhancement: every chart family, including 3D solids, surfaces, contour bands, treemaps, sunbursts and region maps, MUST be emitted as vector paths and glyph runs; raster content MUST be limited to source pictures (picture fills, picture markers, fallback pictures) and to raster islands for effects a backend lacks ([03] §5.2). | P1 | M4 | V |
| FR-CHR-216 | The renderer MUST draw the user shapes of a chart (`Chart.UserShapes`) above all chart elements, placed by their anchors in the chart space (SR-CHM-111). They are clipped to the chart, belong to the structure element of the chart (no tag of their own) and appear in no layout metrics. | P1 | M4 | V |

## 5. Serialization mapping

This chapter reads and writes no chart XML; [16] maps every element to the model and resolves defaults and [MS-OI29500] deviations. The rows below fix how each element, as surfaced by the model, drives layout and drawing (the rendering interpretation), and what the snapshot service emits. "Effective" means the value after [16]'s resolver, including defaults for absent elements.

### 5.1 Chart space, title, legend, plot area

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CHR-001 | `c:chartSpace/c:spPr` MUST fill and outline the chart area; `c:roundedCorners` true MUST round the outline and fill with radius `RoundedCornerRadius` (measured: 9 pt). Without `c:spPr` the chart area has neither fill nor outline. | P0 | M4 | V |
| SR-CHR-002 | `c:chart/c:title`, `c:autoTitleDeleted`, `c:title/c:tx`, `c:title/c:overlay` and `c:title/c:txPr` MUST drive title presence, text, space reservation and text formatting as FR-CHR-011 to FR-CHR-013 state. | P0 | M4 | V |
| SR-CHR-003 | `c:legend/c:legendPos`, `c:overlay`, `c:spPr`, `c:txPr` and `c:legendEntry` (`c:idx`, `c:delete`, `c:txPr`) MUST drive the legend as section 6.4 states. | P0 | M4 | V |
| SR-CHR-004 | `c:manualLayout` children (`c:layoutTarget`, `c:xMode`, `c:yMode`, `c:wMode`, `c:hMode`, `c:x`, `c:y`, `c:w`, `c:h`) MUST be interpreted by section 6.2.2 for the element that owns the `c:layout`; an empty `c:layout` MUST mean automatic layout. | P0 | M4 | U |
| SR-CHR-005 | `c:plotArea/c:spPr` MUST fill and outline the inner plot area (the data area), not the outer one, as PowerPoint draws it. | P0 | M4 | V |
| SR-CHR-006 | `c:dTable` (`c:showHorzBorder`, `c:showVertBorder`, `c:showOutline`, `c:showKeys`, `c:spPr`, `c:txPr`) MUST drive the data-table band of section 6.2.4. | P1 | M4 | V |
| SR-CHR-007 | `c:dispBlanksAs` (`gap`, `span`, `zero`), `c:plotVisOnly` and `c16r3:dispNaAsBlank` MUST be applied by the render input as FR-CHR-003 states; `span` MUST connect lines across blanks and MUST behave as `zero` for area and column groups. | P0 | M4 | U |
| SR-CHR-008 | `c:showDLblsOverMax` MUST control hiding of labels for points beyond the axis bounds (FR-CHR-092). | P1 | M4 | U |

### 5.2 Axes

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CHR-010 | `c:delete` on an axis MUST suppress its line, ticks, labels and title while the axis still scales and positions its series. | P0 | M4 | V |
| SR-CHR-011 | `c:scaling` (`c:orientation`, `c:min`, `c:max`, `c:logBase`) MUST be applied by section 6.3. | P0 | M4 | U |
| SR-CHR-012 | `c:axPos` MUST be used only to choose the side of an axis whose crossing axis is deleted or absent; otherwise the axis line position MUST come from the crossing rules (observed PowerPoint behaviour). | P1 | M4 | V |
| SR-CHR-013 | `c:majorGridlines` and `c:minorGridlines` MUST draw gridlines at major and minor ticks with their `c:spPr`; category gridlines MUST be drawn at slot boundaries for `between` and at categories for `midCat`. | P0 | M4 | V |
| SR-CHR-014 | `c:majorTickMark` and `c:minorTickMark` (`cross`, `in`, `out`, `none`) MUST draw ticks of `MajorTickLengthAscents` and `MinorTickLengthAscents` (measured with five fonts at 8 to 20 pt: a third and a quarter of the ascent of the label font) across, inside or outside the axis line. They do not move the labels. | P0 | M4 | V |
| SR-CHR-015 | `c:numFmt` (`formatCode`, `sourceLinked`), `c:tickLblPos`, `c:spPr` and `c:txPr` (including `a:bodyPr rot` and `vert`) MUST drive tick labels as section 6.5 states. | P0 | M4 | V |
| SR-CHR-016 | `c:crossAx`, `c:crosses`, `c:crossesAt` and `c:crossBetween` MUST drive crossing and category positions as FR-CHR-044 and FR-CHR-046 state. | P0 | M4 | U |
| SR-CHR-017 | `c:majorUnit` and `c:minorUnit` MUST fix the units; when absent the units MUST be automatic. | P0 | M4 | U |
| SR-CHR-018 | `c:dispUnits` (`c:builtInUnit` hundreds to trillions, `c:custUnit`, `c:dispUnitsLbl` with `c:layout`, `c:tx`, `c:spPr`, `c:txPr`) MUST drive display units (FR-CHR-040, FR-CHR-063). | P1 | M4 | V |
| SR-CHR-019 | `c:catAx` children `c:auto`, `c:lblAlgn`, `c:lblOffset`, `c:tickLblSkip`, `c:tickMarkSkip` and `c:noMultiLvlLbl` MUST drive category labels as section 6.5 states. | P0 | M4 | U |
| SR-CHR-020 | `c:dateAx` children `c:baseTimeUnit`, `c:majorUnit` with `c:majorTimeUnit`, `c:minorUnit` with `c:minorTimeUnit`, `c:auto` and `c:lblOffset` MUST drive date scaling (section 6.3.6). | P0 | M4 | U |
| SR-CHR-021 | `c:serAx` children `c:tickLblSkip` and `c:tickMarkSkip` MUST drive series-axis labels of 3D charts. | P1 | M4 | V |
| SR-CHR-022 | `c:title` on an axis MUST drive the axis title as FR-CHR-061 states. | P0 | M4 | V |

### 5.3 Chart groups and series

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CHR-030 | Bar groups: `c:barDir`, `c:grouping`, `c:varyColors`, `c:gapWidth`, `c:overlap`, `c:serLines`, `c:gapDepth` and `c:shape` MUST drive geometry by section 6.9.1 and 6.10. | P0 | M4 | V |
| SR-CHR-031 | Line groups: `c:grouping`, `c:varyColors`, `c:marker` (group flag; as measured it has no effect, only `c:symbol` with `none` hides markers), `c:dropLines`, `c:hiLowLines`, `c:upDownBars` (`c:gapWidth`, `c:upBars`, `c:downBars`) and series `c:smooth` MUST drive geometry by section 6.9.2. | P0 | M4 | V |
| SR-CHR-032 | Area groups: `c:grouping`, `c:varyColors` and `c:dropLines` MUST drive geometry by section 6.9.3. | P0 | M4 | V |
| SR-CHR-033 | Pie, doughnut and of-pie groups: `c:firstSliceAng`, `c:holeSize`, `c:ofPieType`, `c:gapWidth`, `c:splitType`, `c:splitPos`, `c:custSplit/c:secondPiePt`, `c:secondPieSize`, `c:serLines`, `c:varyColors` and series and point `c:explosion` MUST drive geometry by section 6.9.4 to 6.9.6. | P0 | M4 | V |
| SR-CHR-034 | Radar groups: `c:radarStyle` (`standard`, `marker`, `filled`) MUST drive geometry by section 6.9.7. | P0 | M4 | V |
| SR-CHR-035 | Scatter groups: `c:scatterStyle`, series `c:xVal`, `c:yVal` and `c:smooth` MUST drive geometry by section 6.9.8; the style MUST be treated as a hint and series line and marker formats MUST decide what is drawn. | P0 | M4 | V |
| SR-CHR-036 | Stock groups: series order (high, low, close; or open, high, low, close), `c:hiLowLines` and `c:upDownBars` MUST drive geometry by section 6.9.9. | P0 | M4 | V |
| SR-CHR-037 | Surface groups: `c:wireframe` and `c:bandFmts/c:bandFmt` (`c:idx`, `c:spPr`) MUST drive bands by section 6.9.10. | P0 | M4 | V |
| SR-CHR-038 | Bubble groups: `c:bubble3D`, `c:bubbleScale`, `c:showNegBubbles`, `c:sizeRepresents` and series `c:bubbleSize` MUST drive geometry by section 6.9.11. | P0 | M4 | V |
| SR-CHR-039 | Series and point formatting (`c:spPr`, `c:dPt` with `c:invertIfNegative`, `c:marker`, `c:bubble3D`, `c:explosion`, `c:pictureOptions`), series `c:invertIfNegative` and `c14:invertSolidFillFmt` MUST be drawn as RR-CHR-010 and RR-CHR-024 state. | P0 | M4 | V |
| SR-CHR-040 | `c:marker` (`c:symbol`, `c:size` 2 to 72, `c:spPr`) MUST drive markers by section 6.9.12. | P0 | M4 | V |
| SR-CHR-041 | `c:dLbls` and `c:dLbl` children (`c:idx`, `c:delete`, `c:layout`, `c:tx`, `c:numFmt`, `c:spPr`, `c:txPr`, `c:dLblPos`, `c:showLegendKey`, `c:showVal`, `c:showCatName`, `c:showSerName`, `c:showPercent`, `c:showBubbleSize`, `c:separator`, `c:showLeaderLines`, `c:leaderLines`) and their `c15` extensions MUST drive data labels by section 6.6. | P0 | M4 | V |
| SR-CHR-042 | `c:trendline` children (`c:name`, `c:spPr`, `c:trendlineType`, `c:order`, `c:period`, `c:forward`, `c:backward`, `c:intercept`, `c:dispRSqr`, `c:dispEq`, `c:trendlineLbl`) MUST drive trendlines by section 6.7. | P0 | M4 | V |
| SR-CHR-043 | `c:errBars` children (`c:errDir`, `c:errBarType`, `c:errValType`, `c:noEndCap`, `c:plus`, `c:minus`, `c:val`, `c:spPr`) MUST drive error bars by section 6.8. | P0 | M4 | V |
| SR-CHR-044 | `c:view3D` (`c:rotX`, `c:rotY`, `c:hPercent`, `c:depthPercent`, `c:rAngAx`, `c:perspective`), `c:floor`, `c:sideWall` and `c:backWall` (`c:thickness`, `c:spPr`, `c:pictureOptions`) MUST drive 3D rendering by section 6.10. | P0 | M4 | V |
| SR-CHR-045 | `c:pictureOptions` (`c:applyToFront`, `c:applyToSides`, `c:applyToEnd`, `c:pictureFormat` `stretch`, `stack`, `stackScale`, `c:pictureStackUnit`) MUST drive picture fills of bars, walls and floors (RR-CHR-172). | P1 | M4 | V |

### 5.4 ChartEx

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CHR-050 | `cx:series@layoutId` values `clusteredColumn`, `paretoLine`, `boxWhisker`, `waterfall`, `funnel`, `treemap`, `sunburst` and `regionMap` MUST select the family renderer; `cx:series@hidden` MUST exclude the series; other layout IDs MUST follow FR-CHR-006. | P0 | M4 | U |
| SR-CHR-051 | `cx:layoutPr` children `cx:parentLabelLayout`, `cx:regionLabelLayout`, `cx:visibility` (`meanLine`, `meanMarker`, `nonoutliers`, `outliers`, `connectorLines`), `cx:aggregation`, `cx:binning` (`intervalClosed`, `underflow`, `overflow`, `cx:binSize`, `cx:binCount`), `cx:statistics@quartileMethod`, `cx:subtotals/cx:idx` and `cx:geography` MUST drive the algorithms of section 6.11. | P0 | M4 | U |
| SR-CHR-052 | `cx:axis` (`hidden`, `cx:catScaling@gapWidth`, `cx:valScaling` `max`, `min`, `majorUnit`, `minorUnit`, `cx:title`, `cx:units`, `cx:majorGridlines`, `cx:minorGridlines`, `cx:majorTickMarks`, `cx:minorTickMarks`, `cx:tickLabels`, `cx:numFmt`, `cx:spPr`, `cx:txPr`) MUST be laid out with the same axis engine as classic charts. | P0 | M4 | V |
| SR-CHR-053 | `cx:dataLabels` (`pos`, `cx:numFmt`, `cx:visibility` `seriesName`, `categoryName`, `value`, `cx:separator`, `cx:dataLabel`, `cx:dataLabelHidden`) MUST be composed and placed with the data-label engine of section 6.6. | P0 | M4 | V |
| SR-CHR-054 | `cx:title` and `cx:legend` (`pos`, `align`, `overlay`) MUST be placed with the layout engine of section 6.2, `align` choosing the start, center or end along the edge. | P0 | M4 | V |
| SR-CHR-055 | `cx:dataPt` (`idx`, `cx:spPr`), `cx:valueColors` (`cx:minColor`, `cx:midColor`, `cx:maxColor`) and `cx:valueColorPositions` MUST drive per-point and color-scale fills. | P0 | M4 | V |

### 5.5 Snapshot output

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CHR-060 | PNG snapshots MUST be 8-bit RGBA encoded by the deterministic PNG encoder of [25], with a pHYs chunk carrying the requested DPI. | P0 | M4 | C |
| SR-CHR-061 | EMF snapshots MUST be produced by the EMF writer of [29] with the frame size as the picture frame in 0.01 mm units and text as glyph outlines or EMF text per that writer's options. | P1 | M4 | C |
| SR-CHR-062 | SVG snapshots MUST be produced by the SVG writer of [29] with a `viewBox` in points equal to the frame size. | P2 | M4 | C |
| SR-CHR-063 | Snapshot metadata MUST carry the model version so writers can tell whether an existing fallback picture is stale. | P1 | M4 | U |

## 6. Behaviour and algorithms

### 6.1 Provisional constants

Values come from observing PowerPoint renders of team-made files (clean-room rule 5). Each is a named parameter; calibration tasks in E17 compare layouts against the reference renders of the chart corpus and update the defaults here in the same change.

| Parameter | Record | Initial value | Used by |
|---|---|---|---|
| `ZeroBaselineRatio` | AxisScaling | 1/6 | 6.3.2 |
| `HeadroomFraction` | AxisScaling | 0.05 | 6.3.2 |
| `NarrowRangeExtension` | AxisScaling | 0.5 | 6.3.2 |
| `CoordinateRangeExtension` | AxisScaling | 0.05 | 6.3.2 (scatter and bubble axes) |
| `NiceMantissas` | AxisScaling | 1, 2, 5 | 6.3.3 |
| `MaxIntervals` | AxisScaling | 10 | 6.3.3 |
| `ReservedLabelHeights` | AxisScaling | 2 | 6.3.3 (vertical value axes) |
| `MinHorizontalSpacingEm`, `HorizontalSpacingPerDigitEm`, `HorizontalSpacingOffsetEm` | AxisScaling | 4.2 em, 0.7 em, −0.1 em | 6.3.3 (horizontal value axes) |
| `HorizontalMarginEm`, `MaxFractionWidthEm` | AxisScaling | 1.5 em, 1.39 em | 6.3.3 (label collisions) |
| `MinorDivisions` | AxisScaling | 5 | 6.3.3 |
| `MinDateSpacingEm`, `MinDateLabelEm` | AxisScaling | 1.34 em, 1.15 em | 6.3.6 |
| `BubbleHeadroomPerScale`, `BubbleHeadroom` | AxisScaling | 0.15, 0 | 6.3.2 (bubble axes) |
| `DaysPerLabelForMonths`, `SlotsPerLabelForYears`, `DaysPerWeek` | AxisScaling | 15, 181, 7 | 6.3.6 |
| `MinDaysOfMonthBase`, `MinDaysOfYearBase` | AxisScaling | 28, 365 | 6.3.6 |
| `ChartAreaPadding` | Layout | 6 pt (measured) | 6.2 |
| `ElementGap` | Layout | 6 pt (measured) | 6.2 |
| `PlotAreaPadding` | Layout | 5 pt (measured) | 6.2 |
| `TitleMaxWidthFraction` | Layout | 0.8 | 6.2.1 |
| `TitlePadding`, `TitleSidePadding` | Layout | 3 pt, 6 pt (measured) | 6.2.1 (box of a title over its text, in height and in width) |
| `AutomaticTitleScale` | Layout | 1.2 (measured) | 6.2.1 |
| `LegendMaxWidthFraction` | Layout | 1/3 | 6.4.2 |
| `LegendMaxRowWidthFraction` | Layout | 0.9 (measured) | 6.4.2 |
| `LegendMaxHeightFraction` | Layout | 0.65 (measured) | 6.4.2 |
| `LegendKeyLineHeights` (fill keys) | Layout | 0.45 of the line height (measured) | 6.4.3 |
| `LegendLineKeyLength`, `LegendLineKeySlot` | Layout | 20 pt, 24 pt (measured) | 6.4.3 |
| `LegendRowGap`, `LegendRowSpaceFraction`, `LegendSidePadding` | Layout | 6 pt, 0.2, 6 pt (measured) | 6.4.2 |
| `LegendGap`, `LegendSideInset`, `LegendEndPadding` | Layout | 6 pt, 1.5 pt, 0 pt | 6.4.2 |
| `PlotEdgeMargin`, `AxisLabelGap`, `SecondaryAxisInset`, `AxisTitleGap` | Layout | 0 pt each; other values for extended charts | 6.2.3 |
| `ConvergenceTolerance` | Layout | 0.25 pt | 6.2.3 |
| `PieLabelRoomFraction` | Layout | 1/16 (measured) | 6.9.4 |
| `AxisBandOverhang` | Layout | 6 pt (measured) | 6.2.3 |
| `AxisLabelPadding`, `HorizontalAxisLabelGapAscents`, `VerticalAxisLabelGapAscents`, `VerticalAxisLabelGapDescents` | Layout | 1.5 pt, 2/3, 5/6, 1/2: shares of the ascent and the descent of the label font (measured with Arial, Calibri, Times New Roman, Verdana and Segoe UI at 8 to 20 pt) | 6.2.3 |
| `DataTableNamePadding`, `DataTableRowPadding`, `DataTableLeftInset` | Layout | 4.5 pt, 3.37 pt, 12 pt (measured) | 6.2.4 |
| `RadarSideGapEm`, `RadarSideOverhang`, `RadarVerticalGapEm`, `RadarVerticalOverhang` | Layout | 0.573 em, 3 pt, 0.318 em, 5.26 pt (measured) | FR-CHR-025 |
| `MaxLayoutIterations` | Layout | 4 | 6.2.3 |
| `LabelOffsetGapLineHeights` | Layout | 0.25 of ascent and descent, the part of the label gap that `c:lblOffset` scales (measured) | 6.5.1 |
| `LabelLevelPadding` | Layout | 0.75 pt | 6.5.3 |
| `DisplayUnitGap` | Layout | 6 pt | FR-CHR-063 |
| `RadarLabelGapFraction`, `RadarLabelWidthFraction` | Layout | 0.04 of the radius, 0.25 (measured) | FR-CHR-065 |
| `MaxCategoryBandFraction` | Layout | 0.5 of the outer plot area | 6.5.2 |
| `MajorTickLengthAscents`, `MinorTickLengthAscents` | Layout | 1/3, 1/4 of the ascent (measured) | SR-CHR-014 |
| `DataLabelGap` | Layout | 3 pt (measured) | 6.6 |
| `LeaderLineMinDistance` | Layout | 5 pt (measured) | 6.6.4 |
| `DataLabelMaxWidthFraction` | Layout | 0.2 of the width of the chart (measured) | 6.6.3 |
| `ErrorBarCapLength` | Geometry | 4.5 pt (measured) | 6.8 |
| `SmoothingTension` | Geometry | 1/6 | 6.9.2 |
| `BubbleMargin`, `BubbleScaleOffset` | Geometry | 12 pt, 10/3 (measured) | 6.9.11 |
| `RibbonThicknessFraction` | Geometry | 0.003 of the length of the axis of categories (measured, ± 0.0003) | 6.10.4 |
| `CylinderSegments` | Geometry | 48 | 6.10.4 |
| `AmbientLight`, `DiffuseLight` | Geometry | 0.4, 0.7476 (measured) | 6.10.6 |
| `Pie3DThicknessFraction` | Geometry | 0.12 of the diameter at `hPercent` 100 (measured) | 6.10.7 |
| `SunburstHoleRings` | Geometry | 1 | 6.11.2 |
| `TreemapBannerPadding` | Geometry | 3.6 pt | 6.11.1 |
| `CategoryLabelLengthFraction` | Layout of extended charts | 0.375 of the outer plot height (estimate) | 6.11.8 |
| `StaggeredLabelFraction` | Layout of extended charts | 1.35 (estimate) | 6.11.8 |
| `StaggeredRowLineHeights` | Layout of extended charts | 1.08 | 6.11.8 |
| `TurnedLabelFraction` | Layout of extended charts | 1.54 (estimate) | 6.11.8 |
| `TrendlineNumberLength`, `TrendlineLabelGap` | Layout | 6 characters, 6 pt (measured) | 6.7.4 |
| `RoundedCornerRadius` | Layout | 9 pt, whatever the size of the frame (measured) | SR-CHR-001 |

Values marked "measured" were read in PowerPoint 16.0 build 20625 through the positions its object model reports (steps of 0.01 pt) and exported pictures, from about 190 charts made for this purpose.

### 6.2 Layout pipeline

All rectangles are in points relative to the frame's top-left corner. W and H are the frame width and height.

1. Chart area A = (0, 0, W, H). Content rectangle R = A inset by `ChartAreaPadding`.
2. Title (6.2.1). If not overlaid: R.top += height of the title at its automatic place + `ElementGap`.
3. Legend (6.4). If not overlaid: reserve its width (`l`, `r`) or height (`t`, `b`) at its automatic place plus `ElementGap`. `tr` takes its width with `ElementGap` and also its height, without a gap.
   A title or legend with a manual layout still takes the space of its automatic place, as measured in PowerPoint; `c:overlay` is what frees it.
4. Data table (6.2.4): reserve its height at the bottom of R.
5. Outer plot area O = R inset by `PlotAreaPadding`, unless a manual layout fixes it. Around pies and rings with labels it is smaller (6.9.4).
6. Iterative pass (6.2.3) gives the inner plot area I.
7. Family geometry, labels, trendlines and error bars are computed in I (2D) or in the projected 3D scene (6.10).

#### 6.2.1 Titles

- Presence and text: [16]'s effective title text (its §6.7: explicit title; automatic title showing the series name for single-series charts unless `c:autoTitleDeleted`; "Chart Title" for `c:title` without `c:tx` on several series). Null means no title. Automatic texts are localized through `ChartStrings`. TR-CHR-021 confirms the rendered result.
- Default position: centered horizontally in R, top-aligned; maximum width `TitleMaxWidthFraction` × W − `TitleSidePadding` (measured), word-wrapped. The box is `TitleSidePadding` wider and `TitlePadding` higher than the text.
- Default size and weight (measured in PowerPoint 16.0 build 20625):
  - Rich text whose first paragraph has no `a:defRPr`: all its paragraphs are 18 pt, not bold, whatever the chart's `c:txPr` says. This holds for axis titles too.
  - Rich text whose first paragraph has `a:defRPr`, even an empty one, and automatic text: 10 pt bold (the chart title in a file of Office 2007, see [16] §5.14.1, and in one with `c14:style`: 18 pt bold, measured) when the chart has no size in `c:txPr`; else `AutomaticTitleScale` times that size, with the weight of the chart's text. Axis titles are the same without the scale.
- Axis titles use the same text rules with `ChartStrings.AxisTitle`; their default position is centered on the axis band, outside the tick labels.

#### 6.2.2 Manual layout

For an element with default (automatic) rectangle D, `c:x`, `c:y`, `c:w`, `c:h` as fractions:

| Mode attribute | `factor` (default) | `edge` |
|---|---|---|
| `xMode` | left = D.x + x × W | left = x × W |
| `yMode` | top = D.y + y × H | top = y × H |
| `wMode` | width = w × W | width = w × W − left |
| `hMode` | height = h × H | height = h × H − top |

- The plot area uses all four values; `layoutTarget` says whether the rectangle is I (`inner`) or O (`outer`, default).
- Legends use all four; titles, axis titles and display-units labels use only x and y (FR-CHR-022).
- Data labels and trendline labels use x and y in factor mode as offsets from their default position; `c15:layout` with `w` and `h` sets their size.
- When w or h is absent, the element keeps its automatic size. A plot area without w takes the whole width of the chart less its bands and ignores x; without h the same holds for the height and y.
- For the plot area, factor offsets start from the centered position of a rectangle of the given size.
- A layout with an `edge` position below 0, or with w or h negative or above 1, is ignored as a whole (PS1704). A valid rectangle that reaches out of the chart is moved back and keeps its size.

#### 6.2.3 Iterative inner plot area

```
I ← O (or the manual inner rectangle, which is then fixed)
repeat pass = 1 … MaxLayoutIterations:
    for each axis: scale ← Scale(axis, length of I along the axis, label extent from the previous pass)  // 6.3
                   labels ← Format and fit tick labels (6.5) in I
                   band ← label extent + AxisLabelPadding + gap from the ascent and the descent of the label font (HorizontalAxisLabelGapAscents, or VerticalAxisLabelGapAscents and VerticalAxisLabelGapDescents) + title extent
    I' ← O, extended by AxisBandOverhang into the padding, minus the bands on each side, enlarged on a side when an end label overhangs (FR-CHR-064)
    if every edge of I' is within 0.25 pt of I: I ← I'; stop
    I ← I'
```

Tick marks make no difference to the bands (measured). An axis that crosses inside the plot area needs a band only for what reaches out of it. With a manual inner target the bands at the left and at the top must stay in the chart: the rectangle is moved until they do, and made smaller when it does not fit. Below, the labels may reach out of the chart as long as their text starts inside: the rectangle is moved up, until the whole band is inside, only when the space below it is less than the gap of the labels and 1.5 pt (measured with text of 10 and 20 pt in charts 300 and 460 pt high). At the right 0.9 and 5 pt of overflow were kept and 6.9 pt moved the rectangle; the limit there is 6 pt. With an axis title or a data table below, the limit of 6 pt is assumed.

Pie, doughnut, of-pie, radar, treemap, sunburst, funnel and region-map charts have no axis bands; one pass suffices.

#### 6.2.4 Data table

- Rows: one header row of category labels plus one row per plotted series in legend order; each row is one text line high plus `DataTableRowPadding`. The table ends `PlotAreaPadding` above the end of the space that is left for it.
- Columns align with the category slots of the primary category axis; a left column holds series names and, with `c:showKeys`, legend keys; its width is the widest series name plus `DataTableNamePadding`, or with keys plus the slot of the keys (6.4.3) and half of `LegendSidePadding`. Names wrap at `LegendMaxWidthFraction` × W, and the key stands beside the first line.
- Borders: `showHorzBorder` draws lines between rows, `showVertBorder` between columns, `showOutline` around the table.

### 6.3 Axis scaling

#### 6.3.1 Inputs

The rules of this section are measured: about 8,000 generated charts were opened in PowerPoint 16.0 build 20625 and their axes read through the object model. `AxisScalingCorpusTests` keeps a part of the readings.

For each value axis: the plotted finite values of all visible series of the chart groups bound to it (for stacked and percent-stacked groups, the partial sums of FR-CHR-039; for stock up/down bars and hi-low lines, all series values; for bubble charts, x or y values only), the fixed bounds and units, the length L, the size em of the label font and, for vertical axes, its line height h.

L is the length of the plot area together with its axis labels: the chart area less a margin of 11 pt on each side, the title and the legend. The category labels and a manual layout do not change it. For a date axis L is the length of the axis itself.

#### 6.3.2 Automatic bounds (linear)

Let dmin and dmax be the data minimum and maximum, r = dmax − dmin, H = `HeadroomFraction`, X = `NarrowRangeExtension` (`CoordinateRangeExtension` for scatter and bubble charts), Z = `ZeroBaselineRatio`. The targets tmin and tmax are:

| Case | tmin | tmax |
|---|---|---|
| dmin ≥ 0 and r > Z × dmax | 0 | dmax + H × dmax |
| dmin ≥ 0 and r ≤ Z × dmax | dmin − X × r | dmax + H × (dmax − tmin) |
| dmax ≤ 0 and r > Z × abs(dmin) | dmin − H × abs(dmin) | 0 |
| dmax ≤ 0 and r ≤ Z × abs(dmin) | dmin − H × (tmax − dmin) | dmax + X × r |
| dmin < 0 < dmax | dmin − H × r | dmax + H × r |

In the two narrow cases of scatter and bubble charts the headroom is H × r. The axes of a bubble chart have the room (H + 0.15 × s) × q beyond the data on both sides instead, where s = `bubbleScale` / 100 and q is r in the two narrow cases, else the range of the data and zero; zero stays the bound of data on one side of it unless that room reaches beyond (measured with 12 charts and scales from 10 to 300). H is 0 for the radius of a radar chart and for percent-stacked axes. The bounds are floor(tmin) and ceil(tmax) to a multiple of the major unit (6.3.3).

A fixed bound replaces the data bound and the target on its side, and the headroom of the other side is measured from it. The automatic bound is then the fixed one plus or minus the smallest whole number of major units that reaches its target (data 10 to 87 with a fixed minimum of 13: 13 to 93).

#### 6.3.3 Major and minor units

1. Interval budget N, at least 1: floor(L / h) − `ReservedLabelHeights` for vertical axes; floor(L / S) for horizontal value axes, where S = max(`MinHorizontalSpacingEm`, `HorizontalSpacingPerDigitEm` × d + `HorizontalSpacingOffsetEm`) × em and d is the number of integer digits of the target with the larger magnitude.
2. Raw step s0 = (tmax − tmin) / min(N, `MaxIntervals`).
3. Major unit u = smallest m × 10^k ≥ s0 with m in `NiceMantissas` (Heckbert-style nice numbers; k may be negative), or the fixed minor unit if that is larger.
4. Round the bounds with u once. This may add an interval (−1 to 87 gives −10 to 100 in steps of 10).
5. Minor unit = u / `MinorDivisions`.
6. On a horizontal axis with an automatic u: while (L − `HorizontalMarginEm` × em − w / 2) × u / (max − min) < w and u ≤ max − min, double u, where w is the width of the widest label; of a fraction at most `MaxFractionWidthEm` counts. Bounds and minor unit stay.
7. Tick values are min + i × u computed as (i × mantissa + start) × 10^k in integer arithmetic where possible, then rounded to 15 significant digits.

#### 6.3.4 Degenerate data

No plotted values: 0 to 1.2, as for the value 1. All values equal to v: v > 0 gives 0 to ceil(v × (1 + `HeadroomFraction`)); v = 0 gives 0 to 1; v < 0 gives floor(v × (1 + `HeadroomFraction`)) to 0. A fixed bound always wins. If all data lies beyond a fixed minimum m, the target of the maximum is 2 × m for m > 0, 0 for m < 0 and 1 for m = 0; a fixed maximum is the mirror.

#### 6.3.5 Logarithmic axes

- Base b = `logBase` (2 to 1000). Plotted values ≤ 0 are dropped (PS1702).
- Automatic minimum b^min(0, floor(log_b(min))), maximum b^max(0, ceil(log_b(max))), so that the axis contains 1; equal exponents give a maximum of minimum × b.
- Major unit is a factor: major ticks at min × u^i. The automatic one is b^k with k = ceil(p / N), where p is the number of powers between the bounds and N the interval budget of 6.3.3 without `MaxIntervals`. The automatic minor unit equals the major unit. Automatic minor ticks at j × b^n for integers j = 2 … b − 1 when b ≤ 10 and is an integer, none otherwise; an explicit minor unit equal to b is the same, other explicit minor units are approximated by linear subdivision of each major interval (open question 3).
- `autoZero` crossing on a log axis crosses at 1, clamped to the bounds.

#### 6.3.6 Date axes

- Values are date serials in the workbook's date system ([16]).
- Automatic base unit, from the smallest distance of two distinct dates: years from `MinDaysOfYearBase` days, months from `MinDaysOfMonthBase` days, else days. A fixed major unit in a finer time unit makes that unit the base.
- Automatic bounds: the first and last date, truncated to the base unit (no headroom).
- Automatic major unit: n is the number of slots, K = floor(L / max(w, `MinDateLabelEm` × em)) the number of labels that fit side by side, with w the width of the widest line that a label can have in this format, and M = max(1, floor(L / (`MinDateSpacingEm` × em))) the number of rotated labels. If K ≥ 1 and n ≥ `SlotsPerLabelForYears` × K, the unit is ceil(years / M) years. Otherwise, with a base of days, if K ≥ 1 and n ≥ `DaysPerLabelForMonths` × K, it is ceil(months / M) months, else 1 day, 2 days or the smallest multiple of `DaysPerWeek` days for which n / unit ≤ M; with a base of months or years it is ceil(n / M) base units. Years and months are the days between the bounds divided by 365.25 and 30.4375. The automatic minor unit is one of the major time unit.
- Slots are one base unit wide; bars are centered on their date; categories with equal dates share a slot.

#### 6.3.7 Category axes

n categories (the longest category list of the series on the axis). `between`: slot width L / n, category i centered at (i + 0.5) × L / n. `midCat`: category i at i × L / (n − 1); n = 1 centers it. Tick marks are at slot boundaries (`between`) or at categories (`midCat`), every `tickMarkSkip`-th.

#### 6.3.8 Crossing

The position where axis A meets its crossing axis B is a value on B's scale:

| `c:crosses` on A | B is a value axis | B is a category axis |
|---|---|---|
| `autoZero` | 0 when min ≤ 0 ≤ max; else min when min > 0; else max; on a log axis 1, clamped to the bounds | the first category boundary (`between`) or first category (`midCat`) |
| `min` | B's minimum | the first category edge |
| `max` | B's maximum | the last category edge |
| `c:crossesAt` v | v clamped to [min, max] | category number v (1-based) clamped to [1, n] |

With `maxMin` orientation on B, "first" and "last" are reversed on screen. Category series in bar and area groups grow from the crossing value (the base line), not from the axis minimum.

### 6.4 Legend

#### 6.4.1 Entry list

The items, their order, texts and entry indices come from [16]'s `Legend.GetEntries()` ([16] §6.6: point-based, series-based, trendline, surface-band and chartEx rules). The renderer only:

1. drops items flagged `IsDeleted` (counted in `DeletedEntryCount`);
2. orders the items as PowerPoint 16 does (measured with 58 charts; indices unchanged, TR-CHR-024): series by chart group in the order of the file and in a group by `c:order`; then surface bands, points and the others; then trendlines in the order of their series. These groups are reversed: stacked and percent-stacked columns, areas and lines when the legend flow is vertical; clustered horizontal bars in every flow, unless their category axis is reversed. Stacked horizontal bars are not reversed, and neither a reversed value axis nor reversed categories of columns change anything. Surface bands start with the highest one in a vertical flow and with the lowest one in a horizontal flow. The points of a series with varied colors are never reversed;
3. localizes automatic texts through `ChartStrings`;
4. draws `Point` items of of-pie charts for the points of both plots (the "Other" slice has no item), `Branch` items with their branch swatch, and the `ColorScale` item as a gradient bar with the text "minimum – maximum" (assumed, not measured).

#### 6.4.2 Flow and size

- Vertical flow (`l`, `r`, `tr`): one column. Width = min(widest entry + `LegendSidePadding`, `LegendMaxWidthFraction` × W); entry text wraps to the width and is left-aligned. All rows are as high as the highest entry plus `LegendRowGap`; entries below the available height are truncated.
- Horizontal flow (`t`, `b`): one row of 1 + `LegendRowSpaceFraction` times the sum of the entry widths when that is at most `LegendMaxRowWidthFraction` × W, with the spare space shared evenly. Otherwise equal columns: column width = min(widest entry, available width); columns = max(1, floor(available width / column width)); rows = ceil(entries / columns), filled row-major; height ≤ `LegendMaxHeightFraction` × H; rows beyond are truncated.
- Manual size: the flow follows the position attribute; entries wrap and truncate within the manual rectangle.
- Placement: `r` and `l` are vertically centered in R; `t` and `b` horizontally centered; `tr` is at the top-right corner of R.

#### 6.4.3 Keys

| Series kind | Key |
|---|---|
| Bar, column, area, pie, doughnut, of-pie, surface band, treemap, sunburst, histogram, funnel, waterfall kind | Square of `LegendKeyLineHeights` times the line height, filled and outlined with the series, point or band format |
| Line, scatter with lines, radar standard and marker, stock series with lines, Pareto line, trendline | `LegendLineKeyLength` line segment with the line format, plus the marker centered when markers are drawn. The marker has its own size, but at most that of a square key (measured). A trendline has its line without a marker |
| Scatter without lines (the line of the series has `a:noFill`) | Marker only, in the slot of a square key; nothing when the series has no marker either |
| Surface band of a wireframe | Square without a fill, outlined in the color of the band |
| Bubble | Circle of the size of a square key, with the bubble format |
| Radar filled | Filled square; PowerPoint also draws a small marker in it, which is not done |
| Region map | Gradient bar |

The text starts after the slot of the key, which is twice as wide as a square key and `LegendLineKeySlot` wide for lines. When one entry has a line key, every entry gets the slot of the line, and square keys are drawn as wide as `LegendLineKeyLength`. The key stands beside the first line of a wrapped text. When the points of a line series vary, each key has the line color and the marker of its point.

### 6.5 Tick labels

#### 6.5.1 Value labels

Text = format(tick ÷ display divisor, effective format) with the number-format engine of [16]. For `General`, the engine's chart rule applies (at most 10 significant digits, exponent form when the magnitude needs it). A value below 0.0001 is written with all its places, not with an exponent (measured at 0.000004). Labels are centered on their tick. They are `HorizontalAxisLabelGapAscents` (two thirds of the ascent) from a horizontal axis and 5/6 of the ascent and half of the descent (`VerticalAxisLabelGapAscents`, `VerticalAxisLabelGapDescents`) from a vertical one, whether tick marks are drawn or not; `LabelOffsetGapLineHeights` (a quarter of ascent and descent) of both are multiplied with `c:lblOffset` ÷ 100. The band is the extent of the labels plus this gap plus `AxisLabelPadding` (1.5 pt).

Ends (measured): horizontal labels keep to the outer plot area. A label at 0° reaches half of its width over its end, one that is turned by θ its width × cos θ at the side to which it goes from its tick and its height × cos θ at the other; from both, half of (outer length + 12 pt) ÷ n is taken for `between`. The labels of a vertical value axis reach half of their box minus 6 pt over an end, which is not added to the band of a title. A label turned other than by ±90° has the end that is next to the axis at its tick. Labels of a horizontal value axis with display units reserve the ends of the undivided numbers.

#### 6.5.2 Category label fitting

Slot s = L / n for `between` and L / (n − 1) for `midCat`. Let w_max be the widest label width on one line and h the line height.

Measured in PowerPoint 16.0 build 20625 with 215 charts, of which the inner plot area of 208 is reproduced within 1.5 pt. For k = 1, 2, 3 and so on, with labels at every k-th category from the first, the first that fits is taken:

1. If the widest word is at most k × s wide: horizontal, broken between words into as many lines as needed. Dates do not break.
2. Else if k × s ≥ h × √2: rotated by −45° (text rising to the right), with its end at the tick.
3. Else if k × s ≥ h: rotated by −90°.

The slot is that of the plot area before the space for the ends of labels is taken. The band is at most `MaxCategoryBandFraction` × (length of the outer plot area across the axis + 6 pt); a longer text is cut and ends with an ellipsis. Rotated labels never wrap. An explicit `c:tickLblSkip` fixes k. An explicit rotation θ replaces the steps; k is the smallest for which k × s ≥ min(w |cos θ| + h |sin θ|, h ÷ |sin θ| × max(1, |cot θ|)) (the last factor is measured at 30° only).

Vertical category axes: k is the smallest for which k × s ≥ h; labels are horizontal and wrap within the band into at most floor(k × s ÷ h) lines, else they are cut.

#### 6.5.3 Multi-level labels

Levels are laid out from the innermost (level 0, next to the axis) outward. Level 0 uses 6.5.2 without step 2; an explicit rotation applies to it only. The row of a level is as high as its labels plus the label gap plus `LabelLevelPadding`. Each outer level label is centered over the union of its child slots and wraps within that span; outer levels are horizontal on horizontal axes and rotated by −90° on vertical ones. Divider lines are drawn at both ends of each group, from the axis line to the end of the row of its level, with the axis line format; with major tick marks other than `none` there are also lines between the categories to the end of the first row. Empty outer labels leave their span blank but have their lines. Measured.

### 6.6 Data labels

#### 6.6.1 Text composition

```
parts = []
if showValueFromCells (c15): parts += rangeCacheText(point)
if showSerName:  parts += effective series name
if showCatName:  parts += category text (scatter, bubble: formatted x value)
if showVal:      parts += format(value, labelFormat or sourceFormat or General)
if showPercent and family in {pie, doughnut, ofPie}: parts += format(v / sum(abs(v_i)), labelFormat or "0%")
if showBubbleSize and family is bubble: parts += format(size, sourceFormat)
text = join(parts, effective separator)      // separator may contain a line break
```

Rich-text labels replace this with their runs; field runs are substituted per FR-CHR-083. An empty text draws nothing, also with `showLegendKey`. Beside a percentage the value has the format of its data, because the format of the label is that of the percentage.

#### 6.6.2 Valid positions and defaults

| Family | Valid `c:dLblPos` | Default |
|---|---|---|
| Clustered bar and column | `ctr`, `inBase`, `inEnd`, `outEnd` | `outEnd` |
| Stacked and percent-stacked bar and column | `ctr`, `inBase`, `inEnd` | `ctr` |
| Line, scatter, stock | `ctr`, `l`, `r`, `t`, `b` | `r` |
| Bubble | `ctr`, `l`, `r`, `t`, `b` | `r` |
| Pie, of-pie | `bestFit`, `ctr`, `inEnd`, `outEnd` | `bestFit` |
| Doughnut, area, radar | none (fixed placement) | fixed |
| Histogram, Pareto, waterfall | `ctr`, `inBase`, `inEnd`, `outEnd` | `outEnd` |
| Treemap | `inEnd` (fixed) | `inEnd` |
| Sunburst, funnel | `ctr` (fixed) | `ctr` |
| Box and whisker | `r` (fixed) | `r` |

A fixed layout that names another position keeps its place, and PS1704 is reported. The bars of a bar-of-pie have centered labels. The fixed positions of the extended charts come from knowledge of PowerPoint files; they were not measured.

#### 6.6.3 Geometry

- Box: the text with 3 pt at the left and right and 1.5 pt above and below. Without a size of its own it is at most `DataLabelMaxWidthFraction` wide, with the text wrapped, and it is moved into the chart. A legend key adds 0.9 line heights and 3 pt before the text.
- Bars (vertical; horizontal bars swap axes): `ctr` centers the box on the bar; `inEnd` puts the box's end-side edge `DataLabelGap` inside the bar end; `inBase` puts its base-side edge `DataLabelGap` inside the base; `outEnd` puts its base-side edge `DataLabelGap` beyond the bar end (below the bar for negative values). A manual offset of a negative bar is mirrored in the direction of its values.
- Markers: `t`, `b`, `l`, `r` put the box's facing edge at marker radius + `DataLabelGap` from the point, with a radius of 2.5 pt where there is no marker; `ctr` centers on the point. Bubbles: the facing edge is 5.5 pt outside of the bubble.
- Areas: centered at the category position, halfway between the band's base and top.
- Pie: anchor at angle θ (slice bisector). `ctr` centers the box at 0.5 r along θ; `inEnd` places it so that the bisector through its center leaves the box at 26/27 r; `outEnd` places its nearest edges at 1.0505 r in the horizontal and 1.04 r in the vertical part of the direction; `bestFit` per FR-CHR-087, inside when no corner is farther out than 26/27 r and the box fits between the sides of the slice.
- Doughnut: centered at the ring's mid radius on θ. Radar: centered 0.2 of the radius of the web farther out than the point, along its spoke. ChartEx: treemap labels as section 6.11.1 says (leaves at the bottom left); sunburst labels centered in the segment and rotated along the bisector when the segment is narrower than the text; histogram, Pareto, waterfall, funnel and box-and-whisker labels at the bar end or box median.

#### 6.6.4 Pie outside-label collision resolution

1. Split outside labels into right (θ in the right half-plane) and left halves; keep each label's x on its anchor side.
2. Sort each half by the y of its ideal position; sweep top to bottom, moving each label down until it no longer overlaps the previous one (with `DataLabelGap`).
3. If the last label passes the chart area bottom, sweep bottom to top moving labels up by the excess, stopping at the chart area top.
4. A label moved by more than `LeaderLineMinDistance` gets a leader line from its point (for a slice the edge at θ) to the middle of the nearest side of its box, with a bend 4.5 pt before a box at its left or right (when leader lines are enabled).

#### 6.6.5 Callouts and anchors

Label anchor: bar end center, marker center, slice edge at θ, ring mid-radius, area band center. For callout presets the pointer adjust values are solved in the shape's guide coordinates so the pointer tip lands on the anchor; the shape geometry itself comes from the preset engine of [09](09-shapes-geometry.md).

### 6.7 Trendlines

#### 6.7.1 Fits

x and y are the plotted (x, y) pairs of FR-CHR-101, n pairs.

| Type | Model | Fit |
|---|---|---|
| Linear | y = a + b x | ordinary least squares |
| Exponential | y = c e^(b x) | least squares of ln y = ln c + b x |
| Logarithmic | y = a + c ln x | least squares of y on ln x |
| Power | y = c x^b | least squares of ln y = ln c + b ln x |
| Polynomial order k | y = Σ a_j x^j, j = 0 … k | least squares on u = (x − x̄) / s_x by Householder QR, coefficients mapped back to x |
| Moving average period p | ŷ_i = mean(y_(i−p+1) … y_i) for i ≥ p − 1 | drawn from the p-th point, in data order |

#### 6.7.2 Set intercept

- Linear: a = c fixed, b = Σ x (y − c) / Σ x².
- Exponential: c fixed, b = Σ x (ln y − ln c) / Σ x².
- Polynomial: a_0 = c fixed; fit a_1 … a_k on y − c without a constant term.
- An exponential line with the intercept 0 has the slope of c = 1, and PowerPoint draws it at 0 and writes "y = 0e^…". A power line whose factor is below the smallest number is drawn at 0 as well.

#### 6.7.3 R²

R² is the square of the correlation between the values y and the values of the line at their x, for every type and also with a set intercept, all in the units of y; PowerPoint does not use ln y. The one exception is a straight line with the intercept 0: R² = 1 − Σ (y − ŷ)² / Σ y². With equal values y there is no R², and the label shows "R² = #N/A"; a line at 0 has the R² 0. Measured with 88 labels in PowerPoint 16.0 build 20625 (TR-CHR-023).

#### 6.7.4 Label text

- Equation: "y = " then terms; coefficient format from `c:trendlineLbl/c:numFmt`. `General` has at most `TrendlineNumberLength` characters without the sign and at most 4 decimals, without zeros at the end; from 1,000,000 on and below 0.0001 it is one digit with an exponent ("1E+06", "2E-05"). Terms with negative coefficients use " - " with the absolute value; terms with the coefficient 0 and a coefficient of 1 are omitted.
- Shapes: linear "y = bx + a"; exponential "y = ce" with superscript "bx"; logarithmic "y = c ln(x) + a", written "y = 3.6881ln(x) + 1.4736"; power "y = cx" with superscript "b"; polynomial terms highest power first with superscript exponents. Superscripts are raised by 30 %.
- R²: "R² = " plus the value with the same format. Equation line first, R² line second.
- Default position: the right edge `TrendlineLabelGap` before the end of the line and the middle at its height, but at least `TrendlineLabelGap` below the top of I and not below its bottom; manual layout offsets per 6.2.2.
- PowerPoint shows rounding errors of its own fit for exact data ("y = 2x - 3E-14"); they are not reproduced. Two labels of trendlines that touch are moved apart by about 5 pt in PowerPoint; the rule is not determined, and they are not moved.

#### 6.7.5 Longer lines

On a category axis that is not a date axis, a line that ends f units after and starts b units before the points of its series adds categories without a name: f rounded to the nearest whole number, a half down, at the end, counted from the last point of the series, and the whole part of b at the start. The largest numbers of all trendlines hold. The labels keep their categories; an interval between labels or tick marks counts from the first category with points.

### 6.8 Error bars

For a series with plotted values y_1 … y_n (n ≥ 1), mean M, and setting value v:

| `c:errValType` | Minus amount | Plus amount | Center |
|---|---|---|---|
| `fixedVal` | v | v | y_i |
| `percentage` | y_i × v / 100, so plus leads away from 0 | same | y_i |
| `stdDev` | v × sqrt(Σ (y − M)² / (n − 1)) | same | M |
| `stdErr` | sqrt(Σ (y − M)² / (n (n − 1))) | same | y_i |
| `cust` | `c:minus` value of point i | `c:plus` value of point i | y_i |

The sums run over the points of one series. y is the plotted value, in stacked groups the sum up to the point; in percent-stacked groups `fixedVal` and `cust` amounts are divided by the sum of the category. n = 1 gives no bar for `stdDev` and `stdErr`. Bars in x are drawn before those in y. Caps are `ErrorBarCapLength` long, centered on the bar end, perpendicular to it. Measured in PowerPoint 16.0 build 20625.

### 6.9 Family geometry (2D)

#### 6.9.1 Bar and column

- Slot width S along the category axis (6.3.7). Let k = number of series in the group, g = `gapWidth` / 100, o = `overlap` / 100. As measured in PowerPoint, stacked groups use the same k and the overlap of the file: their bars are in one column only when the file says `overlap` 100, which is what PowerPoint writes for them.
- Bar width w = S / (k − (k − 1) o + g). Cluster width = w (k − (k − 1) o). Bar j (0-based, in series order) starts at slot start + g w / 2 + j w (1 − o).
- Clustered bars extend from the base line (6.3.8) to the value. Stacked: positive values stack upward from 0 in series order, negative values downward, separately; the crossing of the axes does not move them. Percent-stacked: each value is divided by the category's sum of absolute values before stacking.
- Horizontal bars (`barDir bar`): category axis vertical, first category nearest the crossing point (bottom with `minMax`), first series at the bottom of each cluster.
- Series lines (`c:serLines`, stacked groups): for each pair of adjacent categories, a line from the end of series i's segment at the far side of its bar in category c to the same end at the near side of its bar in category c + 1, over categories without a value. The lines of a series are drawn directly after its bars; without a format they are 0.5 pt in the text color.
- Inverted fills (`invertIfNegative`): the bars that run from the base line towards the smaller values, whatever their sign. Only solid and automatic fills are inverted, a gradient is not. The fill is the `c14:invertSolidFillFmt` color when the series declares a solid fill itself, else white. A white bar without a line gets one of 0.75 pt in the text color; one with a line keeps it. In a `c:dPt` that does not have the element it counts as true.
- Zero-height bars draw nothing; bars beyond the scale are clipped to I. On a date axis every bar is centered in the base-unit slot of its date.

#### 6.9.2 Line

- Points at category positions (date positions on date axes); stacked lines add values of earlier series per category; percent-stacked lines normalize as bars do. On a date axis the points are joined in the order of their dates.
- Blanks: `gap` breaks the polyline, `zero` plots 0, `span` connects neighbours. In stacked and percent-stacked lines a blank counts as 0 in every mode. Values that a logarithmic axis does not have break the line.
- The part of a line that ends at a point has the line format of that point.
- The line is clipped to I; markers are not, but the marker of a point outside I is not drawn. Order: line and then markers of each series that has a line; drop lines, hi-low lines, up bars, down bars; markers of the series without a line.
- Smoothing: each segment P_i → P_(i+1) is a cubic Bézier with control points P_i + t (P_(i+1) − P_(i−1)) and P_(i+1) − t (P_(i+2) − P_i), t = `SmoothingTension`. When the longer of the two control vectors is longer than half of the segment, both are multiplied with the same factor so that it is half of the segment. The missing neighbour of the first and last point of the series is the mirror image of the other neighbour (P_(−1) = 2 P_0 − P_1); at a blank it is the point itself. With `span` the neighbours are the plotted ones. PowerPoint draws these control points within the 0.12 pt that its PDF output resolves (TR-CHR-031).
- Drop lines: one per category, over all its points and the category axis line. Hi-low lines: per category, from the highest to the lowest value of all series in the group. Up/down bars: per category between the first and last series' values, width S / (1 + `upDownBars gapWidth` / 100), up-bar format when last > first, down-bar format otherwise; none where one of the two is blank, and moved inside I at its edges. Hi-low lines and bars need two series. Without a format, lines are 0.5 pt in the text color, up bars that color with 97.6 % luminance offset (F9F9F9 for black) and down bars with 24.7 % (3F3F3F), both outlined as the lines.

#### 6.9.3 Area

Polygon per series along its points, closed back along the base (the base line for standard areas and for the first series of a stack, the previous series' top for the others). Areas default to `midCat` positions. In standard areas `gap` divides the area into one polygon for each run of points (a single point draws nothing), `zero` and `span` plot 0; in stacked areas a blank is 0. Drop lines as for lines, after all areas.

#### 6.9.4 Pie

- Center c and radius r: the largest square in I; r = half its side ÷ (1 + explosion of the series / 100). The explosion of a point does not change r. Only the first series of the group is drawn.
- Angles: start at 12 o'clock plus `firstSliceAng` degrees clockwise; slice i spans 360° × abs(v_i) / Σ abs(v); zero values give zero-width slices (labels still placed); non-finite values are skipped.
- Explosion e% (point overrides series, also with 0): the slice moves e% × r outward along its bisector. When it would leave the chart, e is the largest whole percent with which it does not.
- Room for labels (measured; pie, 3D pie, doughnut, pie-of-pie and bar-of-pie): with an automatic layout the outer plot area is inset by `PieLabelRoomFraction` of the width and of the height of the space that the title and the legend leave, margins included, at each side, before `PlotAreaPadding`. It does not depend on the size of the labels. The condition is a series that shows a label with text and has no label at `ctr` or `inEnd`, neither by its own setting nor by one of a point that is not deleted; one such series is enough, and in a doughnut any label is. A 500 × 300 chart gives 415.5 × 240.5, one of 160 × 120 gives 118 × 83. A manual layout is not inset.

#### 6.9.5 Doughnut

Rings from the inside out in series order. Hole radius = r × `holeSize` / 100; ring thickness = (r − hole radius) / series count; angles as for pie with each ring normalized to its own series sum. Only the outer ring (the last series) explodes: r = half the side of the square ÷ (1 + its explosion / 100), and its parts move outward by e% × r. PowerPoint ignores explosion in the other rings.

#### 6.9.6 Pie-of-pie and bar-of-pie

- Split, of n points (blanks included): `pos` puts the last `splitPos` points in the secondary plot (3 when absent); `val` puts points whose absolute value is below `splitPos` (0 when absent, so none); `percent` puts points below `splitPos` percent of the total (10 when absent); `cust` puts the points listed in `c:custSplit`, and without a list the first ⌊n / 3⌋ + 1 points; `auto`, which files express by leaving out `c:splitType` (PowerPoint refuses a file with `val="auto"`), puts the last ⌈n / 3⌉ points. Measured for n = 1 to 15 (TR-CHR-022).
- The primary pie gets one "Other" slice (sum of the secondary points, label `ChartStrings.OtherSlice`, point index n, automatic color n of n + 1) rotated so its bisector points at 3 o'clock toward the secondary plot. It is drawn last; the other slices follow its lower edge clockwise. Without points in the secondary plot there is a pie alone that starts at 3 o'clock.
- Sizes, with s = `secondPieSize` / 100, g = `gapWidth` / 100 and I of W × H. Pie-of-pie: r1 = min(H / 2, H / (2 s), W / (2 + 2 s + g)), r2 = s r1, gap g r1. Bar-of-pie: r1 = min(H / 2, W / (2 + s + g / 2)), a bar of width s r1 and height 2 s r1, gap g r1 / 2; when that bar is higher than I, r1 = H / 4 and s = 2. Both plots are vertically centered and the pair is centered in I.
- Explosion is that of 6.9.4 in both pies, each by its own radius, with the centers unchanged; bars do not explode.
- Pie-of-pie: the secondary pie starts at the same angle as the primary one, and at 3 o'clock when it has every point. Bar-of-pie: segments proportional, first point at the top.
- Series lines are behind the slices. They run from the primary pie at the angle ±min(half of the Other slice, the angle at which the line touches the pie) to the secondary pie, which they touch, or to the corners of the bar.

#### 6.9.7 Radar

Center and radius from FR-CHR-025. Category k (0-based of n) lies on the spoke at 90° − k × 360° / n (12 o'clock, clockwise). The value scale maps the axis minimum to the center and the maximum to radius r. Major gridlines are polygons through the spokes at each major tick, also when the axis is deleted; the spokes have the line and the tick marks of the value axis (measured: marks on every spoke, across it) and are drawn when the axis is not deleted, before the series of lines but after filled ones. `standard` draws lines, `marker` lines with markers, `filled` closed polygons. A blank opens a line; in a filled polygon it lies in the center, or is left out with `c:dispBlanksAs` span. Filled polygons ignore `c:dPt`.

#### 6.9.8 Scatter

Each point at (x, y) on the two value axes; lines connect points in data order; smoothing, blanks, clipping and order as 6.9.2. A point with a blank x has no place and breaks the line. Without x values, or with text, x is 1, 2, 3 and so on. PowerPoint draws the same for every `c:scatterStyle`.

#### 6.9.9 Stock

- High-low-close: hi-low lines per category from high to low; close drawn with the close series' marker.
- Open-high-low-close: up/down bars between open and close, hi-low lines between high and low.
- Lines, markers and drawing order are those of 6.9.2; a series without a marker format has the automatic one.
- Volume variants: the volume series is a column group on the primary axis; the stock group is on the secondary axis.

#### 6.9.10 Surface and contour

- Grid: categories × series of values z(c, s). Bands: from the value-axis minimum, one band per major unit; band b uses `c:bandFmt` b, else the fill and the line of the first series when it has any, else the automatic band colors of [16] (measured).
- Contour (top view, 2D): each grid cell is split into two triangles along the diagonal whose corners have the larger sum; each triangle is clipped against band boundaries (marching triangles) and filled per band; wireframe contour draws only the band boundary lines. Blanks are 0; one series draws nothing.
- A contour is a 3D surface seen from above (`rotX` 90, no perspective): its box has the width, depth and height of section 6.10.1 and the light of surfaces of section 6.10.6.
- Measured: the grid keeps the ratio of categories to series and is centered in I, with the first series at the bottom. The names of the series are at its right, those of the categories below it, and the values one above the other at its lower left corner; a grid that fills more than 95 % of the room (estimated: PowerPoint changes between 87.7 % and 97.4 %) has the values outside. A logarithmic axis gives one band for each decade.
- 3D surface: grid quads projected (6.10), split into triangles at the band boundaries, filled per band and drawn back to front; wireframe draws the grid lines and band boundaries only.

#### 6.9.11 Bubble

- Largest bubble diameter D = (min(W, H) + `BubbleMargin`) × s / (s + `BubbleScaleOffset`), where s = `bubbleScale` / 100 and W and H are the sides of the outer plot area, not those of I. Measured with scales from 1 to 300.
- Diameter of bubble i: `sizeRepresents area` → D × sqrt(abs(s_i) / s_max); `w` → D × abs(s_i) / s_max, where s_max is the largest absolute size in the group.
- Negative sizes are drawn only with `showNegBubbles`, with the inverted fill of a negative value (6.9.1) and the series line, and count for s_max only then; zero sizes draw nothing.
- `bubble3D` fills with a radial gradient from the lightened color at the upper-left highlight to the series color.
- Bubbles are drawn in data order (later on top) and clipped to I.

#### 6.9.12 Markers

Marker of size m points (effective symbol and size from [16]) centered on the point, using the marker's fill and line:

| Symbol | Geometry |
|---|---|
| `circle` | ellipse m × m |
| `square` | square m × m |
| `diamond` | square m × m rotated 45° to fit m × m |
| `triangle` | isosceles triangle, apex up, base m |
| `x` | two diagonal strokes of length m |
| `plus` | horizontal and vertical strokes of length m |
| `star` | asterisk: `x` plus a vertical stroke |
| `dash` | rectangle m × m / 5 |
| `dot` | rectangle m / 2 × m / 5 from the center to the right |
| `picture` | the marker's blip fill in an m × m square |
| `none` | nothing |

### 6.10 3D projection

#### 6.10.1 Model space

x along categories (width B = 1), y up along values, z away from the viewer along series; horizontal bars swap x and y. Measured in PowerPoint, with n categories, k = n (n − 1 when the value axis crosses at the middle of a category, and for surfaces), m series, d = `depthPercent` / 100, and the gaps g = `gapWidth` / 100 and e = `gapDepth` / 100:

- Depth D: clustered bars d (1 + e) / ((m + g) n), stacked bars the same with m = 1; standard bars, lines, areas and surfaces d m / n; stacked lines and areas d / n. In a row, a bar has the depth row / (1 + e) and is centered.
- Height Hm = h × `hPercent` / 100 or, when `hPercent` is absent, h × the height of I / its width. h is 1 for clustered and stacked bars, floor((k + m) / 2) / n for charts with rows of series, and k / n for stacked areas.

#### 6.10.2 View

Rotation R = Rx(`rotX`) × Ry(`rotY`) about the scene center, angles in degrees (`rotX` −90 to 90, `rotY` 0 to 360). Values outside the schema ranges are clamped with `PS1711`; the reader already clamps those of a file.

A chart without `c:view3D` is drawn with `rotX` 15, `rotY` 20, `rAngAx` 0 and `perspective` 30, a pie with `rotX` 15 and `rotY` 0. When the element is there, also an empty one, what it leaves out is `rotX` 0, `rotY` 0 and `rAngAx` 1; a pie never has right angles. Measured. The model tells the two apart by `View3D.IsDeclared` ([16](16-charts-model-data.md)).

Measured defaults: a `c:view3D` without `c:rotX` or `c:rotY` has 0 for it, one without `c:rAngAx` has right angles, and one without `c:perspective` has 30. Without `c:view3D`, the view is `rotX` 15, `rotY` 20 (0 for a pie), `perspective` 30 and no right angles. A pie ignores `c:rAngAx`.

#### 6.10.3 Projection

- `rAngAx` false: perspective projection with the field of view `perspective` / 2 degrees over the height of I (0 means orthographic); the camera is on the view axis at the least distance from which every projected corner is inside 35/36 of the width and of the height of I (measured).
- `rAngAx` true: oblique projection p' = (x + z sin `rotY`, y + z sin `rotX`); x and y axes stay horizontal and vertical and are not foreshortened; `perspective` is ignored. The scene fits I less 6 pt of its width and 4 pt of its height (measured).

#### 6.10.4 Bar shapes

`box` cuboid; `cylinder` prism with `CylinderSegments` facets; `cone` apex at the value; `coneToMax` frustum cut from a cone whose apex is at the largest value of the series, or at the largest total of a stacked group (measured; not the axis maximum); `pyramid` square pyramid; `pyramidToMax` frustum of a pyramid with the same apex. Negative bars use the least value. A stack of cones or pyramids is one solid that is cut at the values. Values beyond the axis are cut at the box; the points of a surface are moved to its end.

#### 6.10.5 Fitting

The projected bounding box of the box, the slabs of floor and walls and the exploded slices is scaled uniformly and centered to fit I. The labels take their room from the outer plot area before that, in the iterative pass (6.2.3), because their sizes are fixed in points.

Measured room of the labels with automatic layout: at the left, the labels of a vertical axis as in a flat chart, and none when that axis is at the right; for an axis whose labels are beside it, their width and 1.07 em (names of series: 0.74 em) at that side; for series names below, their line and 0.8 em. The largest of them counts at each side. The major unit of the value axis follows from the length that its edge has in the plot area less the titles, before the labels take their room. Seen from above (`rotX` 90, without rotation and perspective: a contour) that edge has no length, and there is room for floor(7.6 × (k + m) / 2 / n) major units, whatever the size of the chart and of the font (measured with 3 series and 4 to 7 categories, which need a factor between 7.5 and 7.7); the labels of the categories then always take their band below, also when the values cross them at zero.

Measured places of the axes: the value axis is on the outermost edge of a wall; the category and series axes are on the lower edges in front, on the outer side of the slabs. Labels of an axis whose slope |dy / dx| is at most 0.625 are below it, others beside it at a distance of (0.64 + 0.44 |dx / dy|) em. Tick marks point to the labels. A title is next to the middle of its edge, beyond the labels; the title of the series axis is upright. Seen from below, neither the floor nor the category and series axes are drawn.

#### 6.10.6 Visibility and shading

- Faces are convex planar polygons. Bars are drawn in grid order: depth rows far to near, categories far side to near side according to the view direction sign, and within a bar its back-facing faces first; other faces (ribbons, surface triangles, walls) are sorted by view-space centroid depth, far first, ties broken by (row, category, face kind).
- Face color = base color × min(1, `AmbientLight` + `DiffuseLight` × max(0, n · l)) + 0.2027 max(0, n · h)^30, where h is between l and the direction to the viewer, computed in sRGB components and clamped (measured). Bars, lines, areas and walls have the light l = (0.3197, 0.4775, −0.8184) in the space of the chart, mirrored in x and z so that it is on the side of the viewer; pies (−1, 1, −1) / √3 and surfaces (1, 1, −1) / √3 in the space of the viewer. PowerPoint lights the cuts between exploded slices from behind.
- Gradient fills are shaded by modulating each stop color. A picture gets a gray, partly transparent path over it that has the same result; it needs no layer and no effect, so shading stays vector (FR-CHR-215).
- Lines of a 3D chart have 0.75 of their declared width, at least 0.75 pt (measured).

#### 6.10.7 3D pie

The pie is a cylinder of thickness `Pie3DThicknessFraction` × diameter × `hPercent` / 100 viewed at elevation `rotX` (ellipse ratio sin(rotX)). Draw order: the sides of the slices sorted by depth, far first, then the caps. Exploded slices move in the base plane; the radius and the thickness shrink by 1 / (1 + the largest explosion), so that the pie keeps its place (measured). `rotY` is the angle of the first slice.

#### 6.10.8 Walls and floor

Back wall at z = D, side wall at x = 0 or x = B (whichever faces the viewer after rotation), floor at the value-axis minimum. `c:thickness` gives the slab thickness as a percentage of the shorter of the width and the height of the box (measured; 0 draws a plane); the slabs are outside the box, and the back wall and the floor go on behind the side wall. Gridlines of the value axis are drawn on the back and side walls, those of the category axis on the back wall and the floor, those of the series axis on the side wall and the floor. A picture on a face is mapped affinely, also under perspective.

### 6.11 ChartEx algorithms

#### 6.11.1 Treemap (squarified)

```
Layout(node, rect):
    children ← node.children with size > 0, sorted by size descending (stable)
    if node is of the top level and a parent, and parentLabelLayout = banner: rect.top += banner height (label line + 2 × TreemapBannerPadding)
    Squarify(children, rect):
        row ← []; while children not empty:
            c ← next child; side ← shorter side of the remaining rect
            if row empty or worst(row + c, side) ≤ worst(row, side): row += c; continue
            lay row along side (strip area = Σ row sizes × area factor); shrink rect; row ← []
        lay the last row
    recurse into every child with its tile
worst(row, side) = max over r in row of max(side² r_max / s², s² / (side² r_min)), s = Σ row (Bruls et al. 2000)
```

Area factor = rect area / node size. Tiles are inset by half the tile outline width so outlines do not overlap. Labels: leaf labels at the tile's bottom-left (measured, PowerPoint 16.0 build 20625) inset by `TreemapBannerPadding`, wrapped, hidden when the tile is smaller than one text line; parent labels per FR-CHR-121.

#### 6.11.2 Sunburst

Ring thickness t = r / (depth of the hierarchy + `SunburstHoleRings`): the hole is as wide as one ring (measured, PowerPoint 16.0 build 20625). A node at level d spans [r_hole + (d − 1) t, r_hole + d t] radially and an angle proportional to its aggregated size within its parent's angle; the root's children share 360° starting at 12 o'clock clockwise. Leaves shallower than the maximum depth keep their own ring only. Labels per 6.6.3.

#### 6.11.3 Histogram

1. Values x_1 … x_n finite. min, max over values, excluding values at or below an explicit underflow and above an explicit overflow.
2. Bin width w: `cx:binSize`; or (max − min) / `cx:binCount`; or automatic w = 3.5 × σ × n^(−1/3) rounded to two significant digits (σ = sample standard deviation; after Scott 1979); if σ = 0 or n < 2, one bin of width 5 that starts at the value (measured, PowerPoint 16.0 build 20625).
3. Bins start at min: bin j covers (min + j w, min + (j + 1) w], the first bin also including min (`intervalClosed r`); with `intervalClosed l` bins are [a, b) and the last also includes max.
4. Count per bin (or sum when aggregating by category, FR-CHR-128); underflow and overflow bins prepend and append.
5. Bars touch unless `cx:catScaling gapWidth` is non-zero.

#### 6.11.4 Box and whisker

For sorted values v_1 ≤ … ≤ v_n and p in {0.25, 0.5, 0.75}:

- Exclusive (Hyndman and Fan definition 6): h = (n + 1) p.
- Inclusive (definition 7): h = (n − 1) p + 1.
- Q(p) = v_floor(h) + (h − floor(h)) (v_floor(h)+1 − v_floor(h)), with h clamped to [1, n].

Box from Q1 to Q3 with a line at the median; IQR = Q3 − Q1; whiskers to the smallest value ≥ Q1 − 1.5 IQR and the largest ≤ Q3 + 1.5 IQR, with caps; outliers are the remaining values; mean marker is an `x` marker at the mean; the mean line connects the means of consecutive categories of one series; inner points are markers at every non-outlier value. Boxes of several series in one category are placed side by side as clustered columns.

#### 6.11.5 Waterfall

```
running ← 0
for each point i:
    if i in subtotals: bar from base line to v_i (kind Total); running ← v_i
    else: bar from running to running + v_i (kind Increase when v_i ≥ 0, Decrease otherwise); running ← running + v_i
connector i → i+1 at the bar's end value (running after i), from bar i's right edge to bar i+1's left edge
```

The value axis scales on all bar ends and the base line.

#### 6.11.6 Funnel

Bar height = slot height on the vertical category axis with `gapWidth`; bar width = I.width × v_i / v_max, centered horizontally; non-positive values draw nothing.

#### 6.11.7 Region map

The engine decodes the `cx:clear` form of `cx:geoCache`, which [MS-ODRAWXML] describes, into region polygons with cached identifiers; the `cx:binary` form has no public description and is not decoded (open question 1). Regions without data are gray (D9D9D9), names stand in the middle of the largest ring, the automatic view shows all cached regions, and text color categories (`cx:colorStr`) are not colored; none of these was measured. If decoding succeeds, regions are projected with `cx:geography@projectionType` (mercator, miller, robinson, albers; automatic means mercator), fitted to I, filled from the color scale (two-color sequential min → max, or three-color diverging through the mid position) and labelled per `cx:regionLabelLayout` (`none`, `bestFitOnly`, `showAll`). If it fails, FR-CHR-139 applies.

#### 6.11.8 Frame of extended charts

The engine of section 6.2 lays out extended charts with its own parameters (`ChartRenderParameters.ExtendedLayout`), all (measured, PowerPoint 16.0 build 20625):

- Text, gridlines and lines take their size and format from the style part of the chart (`cs:chartStyle`), 8 pt text and no gridline format when it says nothing. The chart area of the style part is not drawn.
- Category labels stand in one row when the longest one and a small gap fit in the distance of two categories; else in two rows, the first label in the lower one, up to `StaggeredLabelFraction` times that distance; else turned by 30, 60 and at last 90 degrees, their ends at the tick, an angle being taken when the label needs at most `TurnedLabelFraction` times the distance. A label longer than `CategoryLabelLengthFraction` is cut after a word and ends with an ellipsis. The limits are estimates between measured cases.
- The percent unit of the axis of a Pareto line is not applied in addition to its percent format.
- Mean minus and plus three standard deviations are the automatic limits of a histogram. Boxes of several series share a category without a gap.
- PowerPoint gives a legend at the top with `align` `min` or `max` the row of the title; the engine places it below the title.

### 6.12 Drawing order, clipping and tags

1. Chart area fill and outline.
2. 3D only: back wall, side wall, floor (slabs), then wall gridlines.
3. Inner plot area fill and outline (2D).
4. Minor gridlines, then major gridlines (2D), per axis in the order category, value, secondary value.
5. Series, clipped to I (2D) or the projected scene (3D): primary-axis groups before secondary-axis groups; within each, area, surface, bar and column, stock bars and lines, line, radar, scatter, bubble, then chartEx families; series by `c:order`, points by index (provisional order, TR-CHR-024).
6. Drop lines, hi-low lines, up/down bars, series lines.
7. Error bars, then trendlines (clipped to I).
8. Axis lines and tick marks, then tick labels and multi-level dividers, axis titles and display-units labels.
9. Data labels with leader lines and callouts, then trendline labels.
10. Data table, legend, chart title.

The whole chart is wrapped in one `Figure` structure tag with the frame's alt text ([03] §4.8); nothing inside it is tagged separately. Text is emitted as glyph runs from [12] layout. Effects on chart elements use the layer and effect services of [24] and [10].

### 6.13 Snapshot service

`Render(frame, request)`: take a render session snapshot of the model version, run the layout engine with the request's fonts, build a page-sized display list containing only the chart (background from the chart area or transparent), and hand it to the backend for the requested format. The request's DPI applies to PNG; EMF and SVG are vector. Writers decide when to call it: the chartEx writer of [16] for `mc:Fallback` pictures, [22] for OLE presentation pictures, [23] for chart replacement images when ODF chart objects are not written.

### 6.14 Caching

`ChartLayout` instances are cached in a `ConditionalWeakTable` keyed by the `Chart` node with the model version, the options' parameter identity and the font provider identity; any mutation increments the version (FR-ARC-031) and stale entries are recomputed on demand.

### 6.15 Accessible chart output (enhancement)

1. (`ChartLayout.Notes` records a generated text as `AltTextGenerated`; the `DeckView` leaves this note out, because its `altText` says the same.) Alt text of the chart `Figure`: the frame's `descr`; if empty, the frame is not decorative and `UseSummaryAltText` is true, `ChartSummary.AltText` from `chart.CreateSummary()` ([16]). The title attribute is the effective chart title text.
2. Hidden data table, when enabled (FR-CHR-196): after `EndTag(Figure)`, emit `BeginTag(Table)`; one `TR` of `TH` cells from `ChartSummary.Table.Header`; then one `TR` per row of `ChartSummary.Table.Rows`, its first cell as `TH` (row header) and the rest as `TD`, with the summary's texts. Each cell's text is a glyph run with no fill and no stroke, placed inside the frame bounds in reading order, so tag-aware backends expose it and nothing is painted.
3. Truncation: after `MaxDataTableCells` cells the table ends with one `TR` whose single `TD` reads "n more values" (localizable through `ChartStrings`); the text is `ChartStrings.MoreValues`. Every row before it has the same number of cells; the table takes as many series as fit with one value each, then as many categories as fit. The table is only in the output of formats with structure tags: SVG, EMF, XPS and the slide pictures of HTML leave it out for `Always` too. With an explicit reading order it has the index after its figure.
4. Vision: chart mark entries and chart crops carry `ChartSummary.AltText` and the text of `ChartSummary.Table` (a line for each row, cells joined by " | ") in `MarkMapEntry.Summary`, cut to `VisionRenderOptions.MaxSummaryLength` characters (1,000 by default, 0 for none) with an ellipsis. With `MarkScope.ChartElements` the first listed part of each chart has it.

### 6.16 Readability score (enhancement)

Score = clamp(100 − Σ penalties, 0, 100), rounded to an integer. Provisional weights, calibrated with the agent evaluation set and TR-CHR-041:

| Factor | Measured value | Penalty |
|---|---|---|
| `labelOverlap` | overlapping drawn data labels ÷ drawn data labels | 25 × value |
| `hiddenCategoryLabels` | hidden ÷ total category labels | 20 × value |
| `labelRotation` | strongest automatic rotation | 5 at −45°, 10 at −90° |
| `legendTruncation` | truncated ÷ total legend entries | 15 × value |
| `colorDistinctness` | 1 when any pair fails PSL1705, else 0 | 15 |
| `smallText` | 1 when any chart text is below `MinChartTextSize`, else 0 | 10 |
| `textContrast` | 1 when any chart text fails PSL1707 against the nearest plain fill behind it (label, point, plot area, chart area, slide), else 0; without a plain fill the text is not judged | 10 |
| `plotAreaFraction` | inner plot area ÷ chart area | 10 × max(0, (0.3 − value) ÷ 0.3) |

`ChartReadabilityScorer.Score(ChartSpec candidate, Size bounds)` implements [16]'s `IChartReadabilityScorer`: it builds a scratch render input from the candidate at `bounds`, runs the layout engine, and returns the score divided by 100 (0 to 1; 1 for a candidate without data, 0 when the data do not fit the type or the bounds are empty), which [16]'s `ChartRecommender` multiplies into each recommendation score when passed as `ChartRecommendationOptions.Readability`; nothing is written to any model.

### 6.17 Layout trace (enhancement)

Decisions are appended in the order they are made:

| Kind | Recorded when | Measured values |
|---|---|---|
| `ScaleRule` | an automatic bound is chosen | row of the 6.3.2 table, dmin, dmax, range, threshold |
| `IntervalBudget` | a major unit is chosen | axis length, label extent, budget N, raw step, chosen unit |
| `LabelStrategy` | category labels are fitted | step of 6.5.2 used, slot, widest part of a label that has to stay on one line, line height, skip, rotation |
| `LabelHidden` | a data label is not drawn | rule of FR-CHR-092 that hid it |
| `LegendTruncated` | legend entries are cut | needed size, available size, entries cut |
| `LabelMoved` | a pie or opt-in collision move happens | distance moved, leader line drawn |
| `LayoutFallback` | PS1704 normalization happens | the input value and the value used |
| `IterationSummary` | the iterative pass ends | passes run, converged |
| `LimitApplied` | a section 8.2 limit truncates | limit name, limit, actual count |
| `TrendlineSkipped` | PS1703 happens | reason, offending count |

### 6.18 Color-vision-safe overlays (enhancement)

Series in legend order (points for varied single-series charts) take, cyclically:

- area fills: no overlay, then the [10] preset patterns `wdUpDiag`, `dkHorz`, `wdDnDiag`, `dkVert`, `diagCross`, `smGrid`, `dotDmnd`, drawn over the series fill in the series color darkened by 40% (lightened by 40% when the fill is darker than 50% luminance);
- lines: `solid`, `dash`, `sysDot`, `dashDot`, `lgDash`, `lgDashDot`, `sysDash`, `lgDashDotDot`;
- markers (where markers are drawn): `circle`, `square`, `triangle`, `diamond`, `x`, `star`, `plus`, `dash`.

### 6.19 Optional label collision resolution (enhancement)

For non-pie families with `ResolveLabelCollisions`: process drawn labels in drawing order; when a label overlaps an already placed label or chart text, try the family's other valid positions (6.6.2), then offsets of 1 to 4 × `DataLabelGap` away from the anchor perpendicular to the value direction; take the first candidate that overlaps nothing and stays inside the chart area; otherwise keep the default and flag the overlap. Moved labels farther than `LeaderLineMinDistance` get leader lines. Every move is recorded in the trace.

## 7. Rendering rules

### 7.1 General

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-CHR-001 | Chart content MUST be emitted in the order of section 6.12 inside the frame's transform; rotation and flips on a chart frame MUST be ignored, as PowerPoint does, with `PS1708`. | P0 | M4 | V |
| RR-CHR-002 | Series geometry, error bars and trendlines MUST be clipped to the inner plot area (2D) or the projected scene bounds (3D); gridlines (whose outer half of the line is visible at the edge, measured), markers, labels, titles and the legend MUST NOT be clipped by the plot area. | P0 | M4 | V |
| RR-CHR-003 | All chart content MUST be clipped to the chart area. | P0 | M4 | V |
| RR-CHR-004 | Fills, lines and effects of every chart element MUST be drawn with the shared fill, line and effect renderers of [24] and [10], including gradients relative to the element's bounds and soft edges, glow and shadows as layers. | P0 | M4 | V |
| RR-CHR-005 | Chart text MUST be laid out by the paragraph engine of [12] with the effective chart text properties and emitted as glyph runs carrying source text for search and accessibility. | P0 | M4 | V |
| RR-CHR-006 | Rotated chart text MUST rotate about the center of its box; `vert` values other than `horz` MUST stack or rotate text as [11] defines for `a:bodyPr`. | P1 | M4 | V |
| RR-CHR-007 | The chart MUST be tagged as one `Figure` with the frame's alt text, and a decorative frame MUST be emitted as an artifact. | P0 | M4 | C |
| RR-CHR-008 | A click hyperlink on the chart frame MUST be emitted as one `Link` region covering the frame. | P1 | M4 | U |
| RR-CHR-009 | Deleted or hidden elements (axes with `c:delete`, deleted legend entries and labels, hidden series) MUST emit no drawing commands. | P0 | M4 | U |
| RR-CHR-010 | Point formats MUST override series formats property by property as [16] resolves them; automatic colors MUST be the effective colors of [16]. | P0 | M4 | V |
| RR-CHR-011 | Identical paths, paints and strokes within a chart (gridlines, markers, keys) MUST be interned by the display-list builder so backends can reuse them. | P1 | M4 | U |
| RR-CHR-012 | Outlines MUST be drawn centered on the element geometry, except that bar and tile outlines MUST NOT change the bar's value extent. | P1 | M4 | V |

### 7.2 Bars, lines and areas

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-CHR-020 | Bars MUST be drawn as rectangles positioned by section 6.9.1 for clustered, stacked and percent-stacked, vertical and horizontal groups. | P0 | M4 | V |
| RR-CHR-021 | Negative overlap MUST leave gaps between bars of a cluster and positive overlap MUST draw later series over earlier ones. | P0 | M4 | V |
| RR-CHR-022 | Bars on date axes MUST be centered on their dates with a width derived from the base-unit slot. | P1 | M4 | V |
| RR-CHR-023 | Series lines of stacked bar and column groups MUST be drawn per section 6.9.1 with the `c:serLines` format. | P1 | M4 | V |
| RR-CHR-024 | With `invertIfNegative`, negative bars MUST use the `c14:invertSolidFillFmt` color when present and white otherwise, keeping the outline, by the rules of section 6.9.1. | P1 | M4 | V |
| RR-CHR-040 | Lines MUST be stroked polylines through the plotted points, broken at gaps per `dispBlanksAs`. | P0 | M4 | V |
| RR-CHR-041 | Smoothed lines MUST be drawn as the Bézier spline of section 6.9.2. | P0 | M4 | V |
| RR-CHR-042 | Drop lines, hi-low lines and up/down bars MUST be drawn per section 6.9.2 with their own formats. | P0 | M4 | V |
| RR-CHR-043 | Line series without a line format MUST still draw their markers; lines with `a:noFill` MUST draw nothing but markers and labels. | P0 | M4 | V |
| RR-CHR-060 | Areas MUST be filled closed polygons per section 6.9.3, stacked groups filling between consecutive series. | P0 | M4 | V |
| RR-CHR-061 | Area outlines MUST stroke the whole polygon, including the base edge, as PowerPoint draws them. | P1 | M4 | V |

### 7.3 Pie, doughnut and of-pie

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-CHR-070 | Pie slices MUST be drawn as sectors with arcs converted to Béziers within the error bound of [03] §4.2, starting at `firstSliceAng` clockwise from 12 o'clock. | P0 | M4 | V |
| RR-CHR-071 | Exploded slices MUST be offset along their bisector and the pie radius reduced to fit, per section 6.9.4. | P0 | M4 | V |
| RR-CHR-072 | Slice outlines MUST be stroked per slice, so adjacent slices share no single stroke. | P1 | M4 | V |
| RR-CHR-073 | Doughnut rings MUST be drawn as annular sectors with the hole size and ring order of section 6.9.5. | P0 | M4 | V |
| RR-CHR-074 | Pie-of-pie and bar-of-pie MUST draw the primary pie with the Other slice, the secondary plot and series lines per section 6.9.6. | P0 | M4 | V |
| RR-CHR-075 | Groups with `varyColors` true MUST color each point with its effective automatic color, and in line groups also give it the automatic marker of its index; groups with `varyColors` false MUST use the series color for all points. | P0 | M4 | V |

### 7.4 Radar, scatter, stock, surface, bubble, markers

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-CHR-090 | Radar charts MUST draw polygon gridlines, spokes, value labels on the first spoke and series per style per section 6.9.7. | P0 | M4 | V |
| RR-CHR-100 | Scatter series MUST draw lines and markers per their effective formats, connecting points in data order. | P0 | M4 | V |
| RR-CHR-110 | Stock charts MUST draw hi-low lines, up/down bars and close markers per section 6.9.9, and volume columns on the primary axis for volume variants. | P0 | M4 | V |
| RR-CHR-120 | Contour charts MUST fill band regions computed by marching triangles over the value grid, with band boundaries continuous across cells. | P0 | M4 | V |
| RR-CHR-121 | Wireframe surfaces and wireframe contours MUST draw only grid and band boundary lines with the band line formats. | P0 | M4 | V |
| RR-CHR-122 | 3D surfaces MUST fill projected band triangles back to front with the shading of section 6.10.6. | P0 | M4 | V |
| RR-CHR-130 | Bubbles MUST be circles sized per section 6.9.11, drawn in data order and clipped to the inner plot area. | P0 | M4 | V |
| RR-CHR-131 | Negative bubbles MUST be drawn, with the inverted fill of negative values and the series outline, only when `showNegBubbles` is true. | P1 | M4 | V |
| RR-CHR-132 | 3D bubbles MUST be filled with the radial highlight gradient of section 6.9.11. | P2 | M4 | V |
| RR-CHR-140 | Markers MUST be drawn with the geometry table of section 6.9.12, centered on the point, after the series line. | P0 | M4 | V |
| RR-CHR-141 | Stroke-only markers (`x`, `plus`, `star`) MUST be drawn with the marker line format. A declared marker fill MUST be drawn as an m × m square behind the strokes, outlined in its own color with the width of the marker line. | P0 | M4 | V |
| RR-CHR-142 | Picture markers MUST draw the marker blip fill scaled to the marker square. | P2 | M4 | V |

### 7.5 3D

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-CHR-150 | 3D charts MUST project with the perspective or oblique projection of section 6.10.3 selected by `rAngAx`. | P0 | M4 | V |
| RR-CHR-151 | 3D bar shapes MUST be drawn as the solids of section 6.10.4, including frustums for `coneToMax` and `pyramidToMax`. | P0 | M4 | V |
| RR-CHR-152 | Faces MUST be ordered by section 6.10.6 so that, for non-intersecting solids viewed within the schema angle ranges, no nearer face is covered by a farther one. | P0 | M4 | V |
| RR-CHR-153 | Faces MUST be shaded with the lighting model of section 6.10.6. | P0 | M4 | V |
| RR-CHR-154 | 3D line charts MUST draw each series as a ribbon of depth equal to its row depth and of the thickness `RibbonThicknessFraction` × the length of the axis of categories across its direction, with mitered corners; 3D area charts as extruded areas. | P0 | M4 | V |
| RR-CHR-155 | 3D pies MUST draw side and top faces in the order of section 6.10.7. | P0 | M4 | V |
| RR-CHR-156 | Axis labels, gridlines and titles of 3D charts MUST be placed on the projected axes and walls, with text kept upright (not projected). | P0 | M4 | V |
| RR-CHR-157 | Bevels and materials from a series `a:sp3d` MUST be approximated by the face shading only, without bevel geometry (open question 5). | P2 | M4 | V |

### 7.6 Walls, floor and picture fills

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-CHR-170 | Back wall, side wall and floor MUST be drawn as slabs or planes per section 6.10.8 with their formats. | P0 | M4 | V |
| RR-CHR-171 | Wall gridlines MUST be drawn on the back and side walls at the major and minor ticks of the value axis. | P0 | M4 | V |
| RR-CHR-172 | Picture fills with `stretch` MUST stretch the picture over each face; `stack` MUST tile it along the value direction at its natural aspect; `stackScale` MUST tile it so one picture spans `pictureStackUnit` value units; `applyToFront`, `applyToSides` and `applyToEnd` MUST select the faces. | P1 | M4 | V |

### 7.7 Axes, legend, labels, trendlines, error bars, data table

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-CHR-180 | Axis lines MUST be drawn at the crossing position with the axis line format; tick marks MUST be drawn per SR-CHR-014. | P0 | M4 | V |
| RR-CHR-181 | Tick labels MUST be drawn at their `TickLabelLayout` boxes with the axis text format and rotation. | P0 | M4 | V |
| RR-CHR-182 | Multi-level divider lines MUST be drawn per section 6.5.3 with the axis line format. | P1 | M4 | V |
| RR-CHR-190 | The legend MUST draw its box fill and outline, then keys and texts at their entry boxes per section 6.4.3. | P0 | M4 | V |
| RR-CHR-200 | Data labels MUST draw their box fill and outline (or callout shape), legend key, and text at their final position. | P0 | M4 | V |
| RR-CHR-201 | Leader lines MUST be drawn with the leader-line format (`c:leaderLines` or `c15:leaderLines`) from the anchor side of section 6.6.4 to the label box. | P0 | M4 | V |
| RR-CHR-210 | Trendlines MUST be stroked with their line format over the domain of section 6.7, with equation and R² labels as section 6.7.4 states. | P0 | M4 | V |
| RR-CHR-211 | Error bars MUST be stroked with their line format, with caps unless `noEndCap`. | P0 | M4 | V |
| RR-CHR-220 | The data table MUST draw its grid, keys and texts per section 6.2.4, aligned with the category slots. | P1 | M4 | V |

### 7.8 ChartEx

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-CHR-230 | Treemap tiles MUST be filled rectangles per section 6.11.1 with leaf and parent labels clipped to their tiles. | P0 | M4 | V |
| RR-CHR-231 | Sunburst segments MUST be annular sectors per section 6.11.2 with labels inside segments that fit them. | P0 | M4 | V |
| RR-CHR-232 | Histogram and Pareto bars MUST be drawn as columns on a category axis of bin labels, and the Pareto line, which has no markers (measured, PowerPoint 16.0 build 20625), on the secondary percentage axis. | P0 | M4 | V |
| RR-CHR-233 | Box-and-whisker glyphs MUST draw the box, median line, whiskers with caps, mean marker, mean line, inner points and outliers per section 6.11.4. | P0 | M4 | V |
| RR-CHR-234 | Waterfall bars and connector lines MUST be drawn per section 6.11.5. | P0 | M4 | V |
| RR-CHR-235 | Funnel bars MUST be drawn centered per section 6.11.6 with category labels on the vertical axis. | P0 | M4 | V |
| RR-CHR-236 | Region maps MUST draw decoded region polygons with the color scale and the color-scale legend, or the fallback of FR-CHR-139. | P2 | M4 | V |

## 8. Errors, limits and security

### 8.1 Diagnostics

| Code | Severity | When |
|---|---|---|
| PS1701 | info | Inner plot-area iteration did not converge within `MaxLayoutIterations` |
| PS1702 | warning | Non-positive values on a logarithmic axis were not plotted (`count`) |
| PS1703 | warning | A trendline could not be computed (non-positive data for its type, too few distinct x values, singular fit) |
| PS1704 | info | An invalid layout input was normalized (`reason`): manual rectangle clamped or ignored, data-label position replaced, fixed axis bounds inconsistent |
| PS1705 | warning | Unknown chart group or chartEx layout ID; skipped or replaced by its fallback picture |
| PS1706 | warning | Region-map geometry unavailable; fallback picture or placeholder drawn |
| PS1707 | warning | A rendering limit of section 8.2 truncated the chart (limit name and value reported) |
| PS1708 | info | Rotation or flip on a chart frame ignored |
| PS1709 | info | The frame's fallback picture was drawn instead of the chart |
| PS1710 | info | Non-finite values or non-positive hierarchy sizes skipped (count reported) |
| PS1711 | info | 3D view parameters clamped to their schema ranges |
| PS1712 | warning | Histogram bin count clamped to `MaxHistogramBins` |

Each diagnostic carries the slide, the frame's shape ID and the chart element ref where one applies. Repeated diagnostics of one code for one chart are reported once with a count.

### 8.2 Limits

Limits extend the resource limits of [05](05-diagnostics-limits-resources.md) and are configurable through `RenderOptions.ChartLimits`, `ChartLayoutOptions.Limits` and `ChartSnapshotRequest.Limits`, all of the type `ChartRenderLimits`. `MaxLayoutIterations` is not in it: it is a member of `ChartLayoutParameters`.

| Limit | Default | Exceeded |
|---|---|---|
| `MaxPlottedPointsPerChart` | 1,048,576 | Points beyond the limit, in series order, are not drawn; PS1707 |
| `MaxSeriesPerChart` | 4,096 | Later series are not drawn; PS1707 |
| `MaxSurfaceCells` | 1,000,000; 40,000 for a 3D surface, whose cells are shapes of their own | Surface drawn on a decimated grid (every k-th row and column); PS1707 |
| `MaxHierarchyNodes` | 100,000 | Treemap or sunburst drawn with the first nodes in data order only, so that the rest is never read; PS1707 |
| `MaxHierarchyDepth` | 64 | Deeper levels merged into their ancestor at the limit; PS1707 |
| `MaxHistogramBins` | 10,000 | FR-CHR-129; PS1712 |
| `MaxDataLabels` | 100,000 | Later labels not drawn; PS1707 |
| `MaxLegendEntries` | 10,000 | Later entries treated as truncated |
| `MaxLabelTextLength` | 2,048 UTF-16 code units | Label text cut at the limit with an ellipsis; formatted text that is too long is drawn as plain text; PS1707 |
| Columns of a data table (fixed) | 256 | Later categories are not in the table; PS1707 |
| `MaxTrendlineSamples` | 2,000 | FR-CHR-108 |
| Trendlines, and error bars, of one series (fixed) | 64 | Later ones are not drawn; PS1707 |
| `MaxLayoutIterations` | 4 | FR-CHR-019 |

### 8.3 Robustness and security

- Rendering never opens external workbooks, linked files or network resources; external data is used only through the caches of [16].
- Non-finite values (NaN, ±∞) and values whose magnitude exceeds 1e307 are excluded from scaling and drawing (PS1710); range arithmetic uses scaled differences so that dmax − dmin cannot overflow.
- Hierarchies, multi-level categories and sorting use iterative algorithms with explicit stacks; no recursion depends on input size.
- Every algorithm in section 6 is O(n log n) or better in its input size except the polynomial fit (O(n k²), k ≤ 6) and the painter sort (O(f log f) in faces); all inputs are bounded by section 8.2.
- Numeric failures inside one element (singular matrices, empty bins) drop that element with a diagnostic and never abort the slide.
- Cancellation is checked between series, between chart elements and every 4,096 points.

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-CHR-001 | Layout plus display-list emission of a typical chart (clustered column, 4 series × 12 categories, title, legend, value labels) MUST take under 2 ms after warm-up on the reference CI runner. | P1 | M4 | B |
| NFR-CHR-002 | A line chart with 10,000 points MUST lay out and emit in under 8 ms; a scatter chart with 100,000 points in under 60 ms. | P1 | M4 | B |
| NFR-CHR-003 | A 3D clustered column chart with 10 series × 10 categories MUST lay out and emit in under 6 ms; a 50 × 50 3D surface in under 15 ms. | P1 | M4 | B |
| NFR-CHR-004 | A treemap or sunburst with 10,000 leaves MUST lay out in under 20 ms; a histogram of 1,000,000 values MUST bin in under 80 ms. | P2 | M4 | B |
| NFR-CHR-005 | A typical chart MUST allocate under 256 KB during layout and emission and produce under 2,000 display-list commands. | P1 | M4 | B |
| NFR-CHR-006 | Repeated `GetActualLayout` calls on an unchanged chart MUST return the cached layout in under 5 µs. | P2 | M4 | B |
| NFR-CHR-007 | A 1280 × 720 PNG snapshot of a typical chart MUST render in under 40 ms with the managed backend. | P2 | M4 | B |
| NFR-CHR-008 | Chart layout and rendering MUST be safe to run concurrently for different pages of an unmodified presentation (FR-ARC-070) with no shared mutable state outside the version-stamped caches. | P0 | M4 | U |
| NFR-CHR-009 | Chart rendering code MUST be NativeAOT and trim compatible with zero warnings and no reflection-based family registration. | P0 | M4 | C |
| NFR-CHR-010 | Chart rendering MUST NOT allocate per-point objects on hot paths; point geometry MUST use pooled spans and struct records. | P1 | M7 | B |
| NFR-CHR-011 | Rendering a 50-slide deck in which every slide holds one typical chart MUST spend under 15% of total render time in chart layout. | P2 | M7 | B |
| NFR-CHR-012 | Layout MUST be culture-invariant: number and date labels depend only on the format code, the workbook date system and `ChartStrings`, never on the host culture (C7). | P0 | M4 | U |
| NFR-CHR-013 | Enhancement: recording the layout trace MUST add under 5% to the layout time of the typical chart of NFR-CHR-001, and computing the readability score from an existing layout MUST take under 0.2 ms. | P2 | M4 | B |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-CHR-001 | The chart visual corpus MUST contain at least three team-made files per `ChartType` preset (82 presets), covering styles, legend positions, data labels, axes options and 3D views, each with a PowerPoint reference render (S36.04 harness). | P0 | M4 | V |
| TR-CHR-002 | Chart crops of the visual corpus MUST reach median SSIM ≥ 0.95 at M4 and ≥ 0.97 with p05 ≥ 0.92 at M7 against the reference renders, per G3. | P0 | M4–M7 | V |
| TR-CHR-003 | Every family renderer MUST have display-list snapshot tests on synthetic charts using the debug serializer of [03] §9. | P0 | M4 | U |
| TR-CHR-004 | A determinism test MUST render the chart corpus on every Tier 1 RID and compare display-list and PNG hashes. | P0 | M4 | U |
| TR-CHR-010 | Layout tests MUST compare `ChartLayout` boxes of corpus charts with boxes measured on the reference renders: plot-area edges within 1.5 pt, title and legend boxes within 2 pt. | P0 | M4 | V |
| TR-CHR-020 | An axis-scaling table of at least 300 cases (signs, magnitudes 1e−6 to 1e12, stacked, percent-stacked, log, date, chart heights 120 to 540 pt) MUST compare computed scales with the minimum, maximum and major unit read from PowerPoint's object model on team-made files. | P0 | M4 | U |
| TR-CHR-021 | Corpus files MUST confirm the automatic-title rule, title and legend space reservation, overlay and manual-layout modes. | P0 | M4 | V |
| TR-CHR-022 | Corpus files MUST confirm of-pie automatic split, Other-slice orientation and secondary plot geometry. | P1 | M4 | V |
| TR-CHR-023 | Trendline and error-bar tests MUST check coefficients and R² against independently computed reference values (relative error ≤ 1e−9) and equation and R² label text against PowerPoint renders of team-made files. | P0 | M4 | U |
| TR-CHR-024 | Corpus files MUST confirm the drawing order of combination charts and the legend entry order rules. | P1 | M4 | V |
| TR-CHR-025 | Quartile tests MUST match Hyndman–Fan definitions 6 and 7 reference tables; histogram bin edges and labels MUST match PowerPoint renders for automatic, size, count, underflow and overflow cases. | P0 | M4 | U |
| TR-CHR-026 | Property tests MUST show that treemap tiles partition their parent within 1e−6 of the area, never overlap and are deterministic, and that sunburst angles sum to 360°. | P0 | M4 | U |
| TR-CHR-027 | Category-label fitting tests MUST cover each step of section 6.5.2 with synthetic label widths, explicit rotations and explicit skips. | P0 | M4 | U |
| TR-CHR-028 | Data-label tests MUST cover every valid position per family, rich-text field substitution, callout pointers and pie collision resolution with no remaining overlaps when space allows. | P0 | M4 | U |
| TR-CHR-029 | 3D tests MUST cover projection matrices, oblique and perspective modes, a 12-view rotation grid, all six bar shapes and painter ordering cases. | P0 | M4 | V |
| TR-CHR-030 | Snapshot tests MUST verify PNG, EMF and SVG validity (decoded by [14] and [29] readers), sizes and byte determinism. | P0 | M4 | C |
| TR-CHR-031 | Smoothed lines MUST stay within 1 px at 96 DPI of the PowerPoint reference render path on the smoothing corpus. | P1 | M4 | V |
| TR-CHR-032 | A fuzz harness MUST feed hostile render inputs (non-finite values, extreme magnitudes, deep hierarchies, huge counts) and show no crash, no hang beyond 1 s per chart and memory within the limits of section 8.2. | P0 | M4 | F |
| TR-CHR-033 | Benchmarks MUST cover NFR-CHR-001 to NFR-CHR-007 and NFR-CHR-011 with trend storage in the nightly workflow. | P1 | M4 | B |
| TR-CHR-034 | Every chart lint rule MUST have positive and negative fixtures and verified suggested operations (TR-AIX-004). | P0 | M4 | U |
| TR-CHR-035 | `DeckView` snapshot tests MUST cover `chart.layout` at Layout and Style levels for the golden deck set. | P0 | M4 | U |
| TR-CHR-036 | A marks test MUST verify that every `ChartLayout` box and every chart vision mark contains the pixels drawn for its element. | P1 | M4 | V |
| TR-CHR-037 | The chart corpus MUST be part of the rasterizer parity corpus of [03] §7. | P1 | M7 | V |
| TR-CHR-038 | When a new revision of [MS-ODRAWXML] or [MS-OI29500] is published (ADR-0008 quarterly check), a review MUST recheck every rendering-relevant default and deviation in sections 5 and 6 against the new revision, rerun the chart corpus, and record the outcome with the revision in `docs/standards/README.md`. | P1 | M4–M7 | M |
| TR-CHR-039 | A test MUST export every corpus chart without effects to SVG and PDF and assert that the output contains no raster images other than the chart's source pictures (FR-CHR-215). | P1 | M4 | C |
| TR-CHR-040 | Accessibility tests MUST validate PDF/UA-2 output of charts with generated alt text and hidden data tables against the PDF/UA validator of [27](27-pdf-export.md), and check the tag tree order Figure then Table. | P1 | M4 | C |
| TR-CHR-041 | Readability tests MUST show that the score falls monotonically as each factor is degraded on fixtures and that it ranks the corpus pairs labelled by reviewers in the same order in at least 80% of cases. | P1 | M4 | U |
| TR-CHR-042 | Visual tests MUST cover the color-vision-safe mode and opt-in label collision resolution on the chart corpus, and assert that the default mode output is unchanged by their presence. | P2 | M4 | V |

Exit criteria for E17:

1. All P0 rows of this chapter are implemented and their tests pass on Tier 1 RIDs.
2. TR-CHR-002 meets the M4 threshold for every chart family, and every provisional constant has been calibrated or confirmed against the corpus.
3. `GetActualLayout`, the snapshot service, `chart.layout` in `DeckView`, chart vision marks and the PSL17xx rules are available and documented.
4. Benchmarks for NFR-CHR-001 to NFR-CHR-005 are within budget.

## 11. Feature coverage matrix

Chart model, data, workbook and number-format types are mapped in [16](16-charts-model-data.md). This chapter covers the computed-layout surface.

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `Charts.IActualLayout` | `ChartLayout` from `ChartFrame.GetActualLayout(ChartLayoutOptions?)`: `ChartBox` for chart area, plot area outer and inner, title, legend and entries, axes, tick labels, data labels, data points; `AxisLayout.Scale` for actual axis values | FR-CHR-150..154, FR-CHR-018, FR-CHR-030 | P0 | Boxes are `Length` values relative to the frame, computed by the rendering engine; also exposed to agents as `chart.layout` in `DeckView` (FR-CHR-170) |

## 12. AI surface

### 12.1 DeckView fields

`DeckView` lives in the core package; chart layout needs the rendering engine. `PowerSharp.Rendering` therefore supplies the field through the layout provider of [38], `DescribeOptions.Layout`: `ILayoutProvider.DescribeChart(ChartFrame, DetailLevel, CancellationToken)`, which has a default that gives nothing. `RenderingLayoutProvider` implements it with the internal `ChartLayoutViewProvider`. Without it, `chart.layoutAvailable` is false (FR-CHR-172).

| Detail level | Field (under the chart object of [16]) | Content |
|---|---|---|
| `Layout` | `layoutAvailable` | `true` when computed |
| `Layout` | `layout.converged` | FR-CHR-019 |
| `Layout` | `layout.plotArea.inner`, `layout.plotArea.outer` | `{x, y, w, h}` in EMU relative to the slide, plus `{xPct, yPct, wPct, hPct}` of the frame, one decimal |
| `Layout` | `layout.title`, `layout.legend` | `box`; title `lines`; legend `flow`, `entries`, `truncated`, `deleted` |
| `Layout` | `layout.axes[]` | `ref`, `role`, `min`, `max`, `majorUnit`, `minorUnit`, `logBase`, `reversed`, `crossesAt`, `displayUnit`, `auto` flags, `labelRotation` (degrees), `labelSkip`, `labelLines`, `hiddenLabels` |
| `Layout` | `layout.dataLabels` | `drawn`, `hidden`, `overlapping` counts |
| `Layout` | `layout.series[]` | `ref`, `plotted`, `notPlotted`, `trendlines[]` with `ref`, `drawn`, `equation`, `rSquared` and the `text` of its label |
| `Layout` | `layout.notes[]` | `kind`, `count` and, where there is one, the diagnostic `code` (`PS1702`, `PS1703`, …) |
| `Layout` | `layout.readability` | Enhancement: `score` (0 to 100) and `factors[]` with `name`, `measured`, `penalty` (FR-CHR-202) |
| `Full` | `layout.trace[]` | Enhancement: layout decisions with `kind`, `ref`, `reason`, `measured` (FR-CHR-211) |
| `Style` | `layout.colors.series[]` | `ref`, effective rendered fill and line as `{slot, hex}` (slot null for literal colors) |
| `Style` | `layout.colors.points[]` | Same per point when colors vary by point, at most 50 points per series |
| `Full` | `layout.statistics` | `boxes[]`: box-and-whisker quartiles, means and outlier counts; `histogram`: `binWidth` and `bins[]` with edges and counts; `waterfall[]`: running totals; at most 1,000 entries, then `truncated` is `true` |

Numbers are rounded deterministically: EMU as integers, percentages to one decimal, scale values to 15 significant digits.

### 12.2 Refs and marks

- No new ref steps: chart element refs use the chart steps of [16] (`chart`, `series:N`, `point:N`, `axis:category`, `axis:value`, `axis:secondaryValue`, `axis:series`, `axis:secondaryCategory`, `title`, `legend`, `legendEntry:N`, `dataLabels`, `trendline:N`, `errorBars:x`, `errorBars:y`, `plotArea`, `dataTable`, `floor`, `backWall`, `sideWall`, `upBars`, `downBars`). The data steps `workbook`, `sheet:N` and `cell:rRcC` are not drawn; crop and mark requests for them fail with PSA1702.
- `ChartLayout.HitTest` maps a point to the most specific of these refs (FR-CHR-153).
- Marks: the `MarkScope.ChartElements` value of `VisionRenderOptions` ([38] §8) marks, in this order, the plot area, title, legend and its entries, axes (category, value, secondary value, series, secondary category) each with its title, then series, then points up to `VisionRenderOptions.MaxPointMarks` (default 24) for each chart in series-major order. Mark bounds are the `ChartLayout` boxes (FR-CHR-173). What is not drawn has no mark, and neither has a chart that is shown as the picture in the file.
- `Crop` accepts chart element refs (FR-CHR-174). Floor and walls of a 3D chart and up and down bars have no box of their own: the crop shows the plot area. Errors are a `ChartElementException` with `Code`, `Found` and `Expected`.
- Enhancement: chart mark entries and chart crops carry the `ChartSummary` alt-text candidate and data-table text (FR-CHR-198), proposed for [38] as an optional `summary` field of `MarkMap` entries.

### 12.3 Operations and errors

Chart editing operations are owned by [16]. This chapter adds no mutating operations; its typed API is read-only and maps to agent reads:

| Typed API | Agent equivalent |
|---|---|
| `ChartFrame.GetActualLayout` | `Describe` at `Layout`, field `chart.layout` |
| `ChartSnapshotService.Render` | `RenderForVision` with `Crop` = chart ref; `export_presentation` ([39]) |
| `ChartMath` results | `chart.layout.series[].trendlines`, `chart.layout.statistics` |
| `ChartReadability.Evaluate` | `chart.layout.readability`; PSL1713 |
| `ChartLayout.Trace` | `chart.layout.trace` at `Full` |
| `ChartRenderOptions` (`ColorVisionSafe`, `ResolveLabelCollisions`, `Accessibility.DataTable`) | Optional `charts` object on `VisionRenderOptions` ([38]) and on the export tool options ([39]) with the same three members (proposed) |

| Code | Name | When |
|---|---|---|
| PSA1701 | `ChartElementNotDrawn` | A crop or mark request targets a chart element that exists but is not drawn (deleted axis, hidden legend, truncated legend entry); `found` names the reason |
| PSA1702 | `ChartElementNotApplicable` | A chart ref step is valid but does not apply to the chart family (`axis:value` on a pie, `legendEntry:9` beyond the entry count); `expected` lists the valid steps |

### 12.4 Lint rules

All rules are in the rendering package, use `ChartLayout` (FR-CHR-177), and are configurable through `LintOptions`: `maxOverlap` (PSL1701), `minSkip` (PSL1702), `maxLines` (PSL1703), `minChartTextSize` (PSL1706), the contrasts of PSL1707 and PSL1708, `minShare` and `minSide` (PSL1709) and the color differences of PSL1705. An operation is suggested only when it helps: bars only when every category has room for its label, another side of the legend only when a trial layout there shows more entries. Suggested operations use the operations and parameters of [16] §12. Lint findings are also emitted as SARIF, see chapter 40.

| Rule | Severity | Checks (default threshold) | Suggested operations |
|---|---|---|---|
| PSL1701 | warning | Two drawn data labels overlap by more than 15% of the smaller label's area, or a data label overlaps a title, tick label or legend by the same share | Pie: `setDataLabels` position `bestFit`; others: `setDataLabels` with fewer fields or another valid position; `setChartText` for data labels with size reduced by 2 pt but not below 9 pt |
| PSL1702 | info | Category labels skipped automatically (skip ≥ 2), with the hidden count | `setChartType` to the bar orientation of the same grouping; `setChartText` axis size −2 pt (not below 9 pt) |
| PSL1703 | info | Category labels rotated to −90° or wrapped to 3 lines or more | `setChartType` to the bar orientation; `setAxis` with an explicit `labelRotation` of −45 |
| PSL1704 | warning | Legend entries truncated (count) | `setLegend` position `r` for horizontal legends or `b` for vertical ones; `setChartText` legend size −2 pt (not below 9 pt) |
| PSL1705 | warning | Two drawn series (or points of a varied series) have CIEDE2000 ΔE00 below 10, or below 6 under protanopia or deuteranopia simulation (Machado et al., severity 1.0) | `setSeriesFormat` with the next unused theme accent; `setChartStyle` with a colorful palette |
| PSL1706 | info | Chart text below `MinChartTextSize` (9 pt) at slide scale | `setChartText` for the element with size 9 pt |
| PSL1707 | warning | Chart text contrast against its effective background below 4.5:1 (3:1 at 18 pt, or 14 pt bold, and above) | `setChartText` color set to whichever of the theme's dark 1 and light 1 passes |
| PSL1708 | info | Bar, area or slice fill against the plot or chart background below 3:1 with no outline (WCAG 1.4.11) | `setSeriesFormat` adding an outline in the theme's dark 1 or light 1 |
| PSL1709 | warning | Inner plot area below 30% of the chart area, or below 72 pt in width or height | `setChartLayout` reset to automatic; `setLegend` position `b`; `setAxis` removing axis titles |
| PSL1710 | warning | Plotted values outside fixed axis bounds are clipped (count) | `setAxis` with automatic minimum and maximum |
| PSL1711 | warning | Values not plotted on a logarithmic axis (count) | `setAxis` with linear scale |
| PSL1712 | info | A chart element was not drawn (PS1703, PS1705, PS1706, PS1707), with the reason | Trendlines: `setTrendline` type `linear` or `removeTrendline`; others: none |
| PSL1713 | info | Enhancement: readability score below `MinReadabilityScore` (60), with the factor breakdown | The fix of the highest-penalty factor's rule; `setChartType` to the top alternative of [16]'s `ChartRecommender` when it scores at least 15 points higher |

## 13. Open questions

1. Region-map geometry: `cx:geoCache` has two forms. `cx:clear` is described by [MS-ODRAWXML] and is decoded; `cx:binary` has no public description. Proposed default: keep `cx:binary` opaque and draw the frame's fallback picture or the placeholder (FR-CHR-139). Which of the two PowerPoint writes was not checked. Decides: owner, with E17. Tracked as D-037.
2. Reference renderer for calibration of provisional constants. Used so far: PowerPoint 16.0 build 20625 (Office Home & Business 2019, 32-bit), 1280 × 720 pixels, which `corpus/charts/README.md` records. Decides: owner. Tracked as D-038.
3. Explicit minor units on logarithmic axes. Proposed default: linear subdivision of each major interval. Decides: E17 after TR-CHR-020 observations.
4. Closed by measurement: the sums of `stdDev` and `stdErr` run over the points of one series (section 6.8). Not measured: categories that a trendline adds to a date axis or to a secondary category axis; none are added.
5. Bevel geometry for 3D bars with `a:sp3d`. Proposed default: face shading only (RR-CHR-157). Decides: owner (fidelity versus cost), E17. Tracked as D-039.
6. Treemap child order: size-descending versus data order. Proposed default: descending, stable. Decides: E17 after corpus observation.
7. Closed by measurement: `c:noMultiLvlLbl` rendering is FR-CHR-058. Still assumed and not measured: the name of a custom display unit ("x 250"), the alignment `c:lblAlgn` of labels that are turned to the right, and labels with `a:bodyPr vert`, for whose ends PowerPoint keeps 16 pt more.
8. How far bubble radii extend automatic axis bounds. PowerPoint does extend them (values 0 to 10 gave −2 to 12), but the rule is not determined. Default until then: no extension, bubbles are clipped. Decides: E17 after more measurements.
9. Closed: the DeckView hook is `ILayoutProvider.DescribeChart`, and `MarkScope.ChartElements` is a member of the enumeration of [38], as section 12 says.
10. Default snapshot format for PPTX chartEx fallback pictures. Proposed default: PNG at 192 DPI; EMF for PPT OLE presentations. Decides: owner, with E16 and E22. Tracked as D-040.
11. Localized default strings (`ChartStrings`) beyond English. Proposed default: English only in 1.0, callers pass translations. Decides: owner. Tracked as D-041.
12. Readability score weights and the PSL1713 threshold. Proposed default: section 6.16 weights and threshold 60, recalibrated with the agent evaluation set before 1.0. Decides: E17 with the E38 owner.
13. Whether hidden chart data tables default to on for PDF/UA and HTML exports. Proposed default: `Auto` (on for backends with structure tags), switchable per export. Decides: owner. Tracked as D-042.
14. Shape of the `charts` render-option object for agent tools (the readability hook itself is fixed by [16] as `IChartReadabilityScorer`). Proposed default: the three-member `charts` object of section 12.3. Decided 2026-12-25: as proposed (T17.33.04).
15. `LegendItemSource` members `Branch` and `ColorScale`, which this chapter draws, must exist in [16]'s enum. Proposed default: [16] adds them. Decides: E16 owner.
16. Remaining differences of axis scales from PowerPoint. In `AxisScalingCorpusTests` 542 of 545 readings used to find the rules and 531 of 545 later ones match; every linear vertical axis of a chart that is not stacked does. The rest are horizontal value axes whose labels nearly collide (69 of 80 match), date axes near a change of the unit, and vertical axes whose budget is within rounding of a whole number. What PowerPoint draws for a fixed minimum above a fixed maximum is not measured either. Proposed default: accept. Decides: E17 with the render comparison.
17. Differences that the calibration of T17.27.06 left, with the numbers in [chart-rendering-calibration.md](../research/chart-rendering-calibration.md): the contents of 3D plot areas stand 0.5 to 1.5 pixels beside those of PowerPoint, so that 3D bars, lines, areas and surfaces miss the median SSIM of 0.95; the plot area of a contour chart with axis titles, the edges and units of some views from above, and series names that PowerPoint stacks letter by letter in a front view follow rules that are not known. Proposed default: accept, with the limits and exceptions of `thresholds.json`. Decides: E17.
