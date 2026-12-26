# 16. Charts: model, data and workbook

Status: Draft 0.1 · Area code: CHM · Epic: [E16](../backlog/E16-charts-model-data.md) · Depends on: [01](01-architecture.md), [04](04-core-primitives.md), [05](05-diagnostics-limits-resources.md), [06](06-packaging.md), [07](07-document-model.md), [08](08-themes-styles.md), [09](09-shapes-geometry.md), [10](10-fill-line-effects-3d.md), [11](11-text-model.md), [21](21-pptx-io.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope:

- **Chart model.** This covers:
  - The chart frame on a slide and the chart space with its options: 1904 date system, editing language, rounded corners, style, color map override, theme override, protection, pivot source, print settings.
  - The chart itself: title, automatic-title rules, legend, 3D view, floor and walls, plot area, plot-visible-only, blanks display, data labels over maximum.
  - The plot area: manual layout, 16 classic chart group kinds, axes, data table.
  - Series of every kind. Categories, single-level and multi-level. Values as references with caches or as literals. Sparse data point overrides.
  - Axes: category, value, date and series.
  - Data labels at group, series and point level, including Office 2013+ extensions.
  - Trendlines, error bars, up/down bars, drop, high-low, series and leader lines, gridlines, markers and picture options.
  - Formatting (DrawingML shape properties through [10]) and rich text (through [11]).
  - Chart style (`c:style`, `c14:style`), the chart style and color style parts (`cs:`), user shapes (`cdr:`) and external data.
- **Extended charts** (chartEx, `cx:`): treemap, sunburst, histogram, Pareto, box-and-whisker, waterfall, funnel and region map. This covers their data blocks, series layout properties, axes, legend, title and data labels, and the `mc:AlternateContent` fallback they need in PresentationML.
- **PPTX mapping** of every `c:`, `cx:`, `cs:` and `cdr:` element and attribute in scope, and of the Office extensions `c14`, `c15`, `c16`, `c16r2` and `c16r3`. It includes defaults, the deviations documented in [MS-OI29500], and preservation of everything not understood.
- **Chart data API.** It manages categories, series and points, multi-level categories, cached values and data source kinds (worksheet reference, number literals, string literals). It also covers custom error-bar values, data ranges, switching rows and columns, and secondary categories.
- **Chart workbook.** A SpreadsheetML subset for embedded workbooks (`xlsx`, `xlsm`, `xltx`, `xltm`) and linked external workbooks. It covers:
  - Cells, shared strings, number formats, tables, defined names, and hidden rows and columns.
  - A formula engine with a defined function set, including a modern-Excel subset and dynamic-array results where chart caches use them.
  - Recalculation, and detection of circular references and errors.
  - Chart cache refresh, and recovery of a workbook from chart caches.
- **Number-format engine.** An Excel-compatible engine used by chart labels and axes ([17]), DeckView summaries and the workbook.
- **Chart types and combination rules.** The 82 chart type presets and their mapping to chart groups. A chart-type traits helper. Combination rules and their exceptions.
- **Effective values.** The formatting chain, automatic series and point colors, and the chart text defaults.
- **Enhancements beyond the inventoried surface:**
  - Deterministic accessible chart summaries.
  - Chart type recommendation from the shape of the data.
  - Binding chart data to CSV, JSON, data tables and row sequences.
  - A declarative chart specification shared by the typed API and the agent operations.
- **AI surface.** Chart element refs, DeckView chart fields, chart operations and structural chart lint.

Out of scope:

- Chart layout, rendering, the computed layout (`Charts.IActualLayout`) and snapshot pictures: [17](17-charts-rendering.md). This chapter supplies effective values and calls the snapshot service at save time.
- Animation of charts by series or category: [20](20-animation-transitions.md).
- Charts in PPT (MS Graph and embedded OLE workbooks): [22](22-ppt-binary-io.md). ODF charts: [23](23-odp-io.md). Importing Excel ranges and charts: [31](31-import.md).
- Pivot-table semantics of pivot charts. Pivot sources are preserved and the chart is treated as an ordinary chart over its caches (P3).
- Editing data in `xlsb` and legacy BIFF (`.bin` OLE) workbooks. They are preserved, and their caches drive the chart; a new `xlsx` is recovered from caches on edit (section 6.9).
- Live geographic data for region maps and any network access ([00](00-overview.md) §3).
- Cross-cutting features such as template data binding, deck diff and merge, deck-as-code and SARIF output of lint findings: chapter 40.

## 2. Normative references

Under ADR-0008 (latest-standards policy), the newest published edition of each standard is normative. Older editions are supported for reading. The revision of each Microsoft open specification used is recorded in `docs/standards/README.md` (FR-GEN-005).

**ECMA-376-1:2016 (fifth edition)**

| Clause | Content | Use |
|---|---|---|
| §21.2 | DrawingML – Charts. §21.2.2 elements, §21.2.3 simple types | Every `c:` element and attribute |
| §21.3 | DrawingML – Chart Drawing | `cdr:` user shapes |
| §20.1 | DrawingML – Main: shape properties `a:spPr` content, text bodies `a:bodyPr`, `a:lstStyle`, `a:p`, colors | Through [10] and [11] |
| §18.2 | SpreadsheetML workbook | Workbook package subset |
| §18.3 | Worksheets | Workbook package subset |
| §18.4 | Shared string table | Workbook package subset |
| §18.5 | Tables | Workbook package subset |
| §18.8 | Styles, element `numFmt` with the built-in format IDs | Number formats |
| §18.14 | External links | Preserved, cached values used |
| §18.17 | Formulas: grammar, operators, error values, predefined function definitions | Formula engine |

ECMA-376-1 first edition (2006) and transitional documents are read.

**Other ECMA-376 parts**

- ECMA-376-2 (latest edition): relationships, content types and part naming, through [06].
- ECMA-376-3 (latest edition): markup compatibility (`mc:AlternateContent`, `mc:Ignorable`), through [06].

**Microsoft open specifications (latest revisions)**

- [MS-ODRAWXML], Office Drawing Extensions to Office Open XML Structure. It defines:
  - chart extensions in the `c14` (`http://schemas.microsoft.com/office/drawing/2007/8/2/chart`), `c15` (`http://schemas.microsoft.com/office/drawing/2012/chart`), `c16` (`http://schemas.microsoft.com/office/drawing/2014/chart`), `c16r2` (`http://schemas.microsoft.com/office/drawing/2015/06/chart`) and `c16r3` (`http://schemas.microsoft.com/office/drawing/2017/03/chart`) namespaces;
  - chart style and color style parts (`cs`, `http://schemas.microsoft.com/office/drawing/2012/chartStyle`);
  - chartEx (`cx`, `http://schemas.microsoft.com/office/drawing/2014/chartex`, and the later chartex namespaces used in `mc:Choice@Requires`).
- [MS-OI29500], Office Implementation Information for ISO/IEC 29500. Office deviations for §21.2 (charts) and §18 (SpreadsheetML), cited by element name.
- [MS-XLSX], Excel extensions to the Office Open XML SpreadsheetML file format. It covers future-function prefixes (`_xlfn.`, `_xlws.`), dynamic-array cell metadata (`xl/metadata.xml`) and `x14`/`x15` extensions. These are preserved when not interpreted.
- [MS-LCID], Windows Language Code Identifier Reference: the LCIDs of number-format locale tags (`[$-409]`) and `NumberFormatCulture.FromLcid`.

**Other standards**

- IEEE 754-2019, binary64 arithmetic: formula evaluation and caches.
- RFC 4180 (CSV) and RFC 8259 (JSON): data binding. RFC 6901 (JSON Pointer): selecting data in JSON input.
- BCP 47: the `c:lang` editing language.

Namespace prefixes used in this chapter:

| Prefix | Namespace URI |
|---|---|
| `c` | `http://schemas.openxmlformats.org/drawingml/2006/chart` |
| `cdr` | `http://schemas.openxmlformats.org/drawingml/2006/chartDrawing` |
| `a` | `http://schemas.openxmlformats.org/drawingml/2006/main` |
| `x` | `http://schemas.openxmlformats.org/spreadsheetml/2006/main` |
| `cx` | `http://schemas.microsoft.com/office/drawing/2014/chartex` |
| `cs` | `http://schemas.microsoft.com/office/drawing/2012/chartStyle` |
| `c14`, `c15`, `c16`, `c16r2`, `c16r3` | as listed above |

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Chart space | Root of a chart part (`c:chartSpace` or `cx:chartSpace`): chart-wide options, the chart, chart-area formatting and links to the workbook, style parts and user shapes |
| Classic chart | A chart stored in a `c:` chart part (ECMA-376 §21.2) |
| Extended chart | A chart stored in a `cx:` chartEx part ([MS-ODRAWXML]) |
| Chart group | One chart-type element inside `c:plotArea` (`c:barChart`, `c:lineChart`…), holding series that share a type, grouping and axes |
| Axis group | Primary or secondary: the pair of axes a chart group plots on |
| Series | One data series. It has a name, data dimensions and formatting |
| Dimension | One data role of a series: series name, categories, values, X values, Y values, bubble sizes, sizes, color values, entity IDs, error plus/minus values, data-label range |
| Reference | A formula (`c:f`, `cx:f`) naming worksheet cells that supply a dimension |
| Cache | The values of a referenced dimension stored in the chart part (`c:strCache`, `c:numCache`, `c:multiLvlStrCache`, `cx:lvl`), used when the workbook is absent or stale |
| Literal | Values stored only in the chart part (`c:strLit`, `c:numLit`) |
| Point index | `c:pt@idx` / `c:dPt/c:idx`: zero-based position of a point within a dimension; points are sparse |
| Series index | `c:ser/c:idx`: unique within the chart; drives automatic color and legend identity |
| Plot order | `c:ser/c:order`: drawing and legend order |
| Chart type preset | One of the 82 `ChartType` values, a convenience name for a combination of group kind, grouping, direction, shape, markers, lines and smoothing |
| Effective value | A value after resolving overrides, inheritance, automatic formatting and defaults ([01] §6.3) |
| Stale cache | A cache that no longer matches the workbook cells it references |

### 3.2 Object model overview

```
ChartFrame                         graphic-frame shape kind of [09]
└─ Chart                           Kind (Classic or Extended), derived Type, Traits, options
   ├─ Title? · Legend? · View3D · Floor · SideWall · BackWall
   ├─ PlotArea                     Layout?, Format, DataTable?
   │   ├─ Groups: ChartGroup[]     BarChartGroup, LineChartGroup, …, ExtendedChartGroup
   │   │   └─ Series: ChartSeries[]
   │   │        ├─ Name: ChartText; Categories, Values, BubbleSizes, … : ChartValues
   │   │        ├─ Format, Marker?, PointFormats[], DataLabels?, Trendlines[], ErrorBars[]
   │   │        └─ Points (views): ChartDataPoint[]
   │   └─ Axes: ChartAxis[]        Category, Value, Date, Series
   ├─ Format (chart area) · TextFormat · Style · StylePart? · ColorStylePart?
   ├─ ThemeOverride? · ColorMapOverride? · UserShapes? · Protection?
   └─ Data: ChartData              source kind, embedded or external workbook, ranges
        └─ ChartWorkbook           PowerSharp.Spreadsheet: worksheets, cells, formulas
```

Every chart element derives from `ChartElement`, which gives it its `Chart`, its `ElementRef` and its place in the model tree ([01] §6.1). This is a real hierarchy, not an interface per class.

### 3.3 Chart and chart space

```csharp
namespace PowerSharp.Charts;

public abstract class ChartElement /* : ModelNode ([01] §6.1) */
{
    public Chart Chart { get; }
    public ElementRef Ref { get; }                       // [38] §4, steps in §12.2
}

public sealed class ChartFrame /* graphic-frame shape kind of [09] */
{
    public Chart Chart { get; }
}

public sealed class Chart : ChartElement
{
    public ChartFrame Frame { get; }
    public ChartKind Kind { get; }                       // Classic (c:) or Extended (cx:)
    public ChartType Type { get; }                       // derived, section 6.4; Combination when series types differ
    public ChartTypeTraits Traits { get; }
    public ChartData Data { get; }
    public PlotArea PlotArea { get; }
    public IReadOnlyList<ChartSeries> Series { get; }    // all plotted series in plot order, across groups

    public ChartTitle? Title { get; }                    // null: no c:title element
    public bool AutoTitleDeleted { get; set; }
    public ChartTitle SetTitle(string text);             // rich text title
    public ChartTitle ShowAutomaticTitle();              // c:title without c:tx (section 6.7)
    public void RemoveTitle();                           // removes c:title, sets AutoTitleDeleted

    public Legend? Legend { get; }
    public Legend ShowLegend(LegendPosition position = LegendPosition.Right);
    public void HideLegend();

    public View3D View3D { get; }
    public ChartSurface Floor { get; }
    public ChartSurface SideWall { get; }
    public ChartSurface BackWall { get; }

    public ChartElementFormat Format { get; }            // chart area: c:chartSpace/c:spPr
    public ChartTextFormat TextFormat { get; }           // c:chartSpace/c:txPr
    public ChartStyle Style { get; set; }                // c:style and c14:style
    public ChartStylePart? StylePart { get; }            // cs:chartStyle part
    public ChartColorStylePart? ColorStylePart { get; }  // cs:colorStyle part
    public ChartThemeOverride? ThemeOverride { get; }    // themeOverride part, [08] theme model
    public ColorMapOverride? ColorMapOverride { get; set; } // c:clrMapOvr, [08]
    public ChartUserShapes? UserShapes { get; }          // cdr: drawing part
    public ChartUserShapes GetOrCreateUserShapes();       // an empty drawing is not written
    public ChartProtection? Protection { get; set; }

    public bool Date1904 { get; set; }
    public string? EditingLanguage { get; set; }         // c:lang, BCP 47 tag
    public bool RoundedCorners { get; set; }
    public bool PlotVisibleOnly { get; set; }            // default true
    public BlanksDisplay DisplayBlanksAs { get; set; }
    public bool ShowDataLabelsOverMaximum { get; set; }
    public bool? DisplayNotAvailableAsBlank { get; set; } // c16r3:dispNaAsBlank; null when the extension is absent

    public ChartTypeChangeResult SetType(ChartType type, ChartTypeChangeOptions? options = null);
    public void ApplyStyle(ChartStyle style, string? palette = null, bool keepOverrides = false);   // FR-CHM-202, FR-CHM-204
    public void SetTextProperties(RunProperties properties, bool clearOverrides = false);          // FR-CHM-195, chart-space txPr
    public EffectiveChart GetEffective();                // immutable effective snapshot, section 6.1
    public ChartSummary CreateSummary(ChartSummaryOptions? options = null);   // Enhancement, section 3.20
    public ChartSpec ToSpec(ChartSpecOptions? options = null);                // Enhancement, section 3.20
}

public enum ChartKind { Classic, Extended }
public enum BlanksDisplay { Gap, Span, Zero }

public readonly record struct ChartStyle
{
    public int Number { get; }                           // 1..48 (c:style); c14:style is Number + 100
    public static ChartStyle Default { get; }            // 2
}

public sealed record ChartProtection(bool ChartObject, bool Data, bool Formatting, bool Selection, bool UserInterface);
```

### 3.4 Plot area and chart groups

```csharp
public sealed class PlotArea : ChartElement
{
    public ManualLayout? Layout { get; set; }
    public ChartElementFormat Format { get; }
    public IReadOnlyList<ChartGroup> Groups { get; }     // file order
    public IReadOnlyList<ChartAxis> Axes { get; }        // file order
    public ChartAxis? GetAxis(AxisRole role);
    public ChartDataTable? DataTable { get; }
    public ChartDataTable ShowDataTable();
    public void HideDataTable();
    public ChartElementFormat? SurfaceFormat { get; }    // cx:plotSurface/cx:spPr, extended charts only
}

public enum AxisRole { PrimaryCategory, PrimaryValue, SecondaryCategory, SecondaryValue, Series }
public enum AxisGroup { Primary, Secondary }

public enum ChartGroupKind
{
    Bar, Bar3D, Line, Line3D, Area, Area3D, Pie, Pie3D, Doughnut, OfPie,
    Radar, Scatter, Stock, Surface, Surface3D, Bubble, Extended,
}

public abstract class ChartGroup : ChartElement
{
    public ChartGroupKind Kind { get; }
    public AxisGroup AxisGroup { get; }                  // section 6.5
    public IReadOnlyList<ChartAxis> Axes { get; }        // 0 (pie family, extended), 2, or 3 (3D with series axis)
    public IReadOnlyList<ChartSeries> Series { get; }    // plot order
    public bool? VaryColors { get; set; }                // null: element absent (section 5.14)
    public DataLabelSettings? DataLabels { get; }        // group-level c:dLbls
    public DataLabelSettings GetOrCreateDataLabels();
    public ChartGroupDescriptor Descriptor { get; }      // kind + grouping + direction + shape (CombinableSeriesTypesGroup)
}

public sealed class BarChartGroup : ChartGroup          // c:barChart, c:bar3DChart
{
    public bool Is3D { get; }
    public BarDirection Direction { get; set; }          // Column or Bar
    public BarGrouping Grouping { get; set; }            // Clustered, Stacked, PercentStacked, Standard (3D only)
    public int GapWidth { get; set; }                    // 0..500, default 150
    public int Overlap { get; set; }                     // -100..100, 2D only
    public int GapDepth { get; set; }                    // 0..500, 3D only, default 150
    public BarShape Shape { get; set; }                  // 3D only, default Box
    public ChartLines? SeriesLines { get; }              // 2D stacked and percent-stacked only
}

public sealed class LineChartGroup : ChartGroup         // c:lineChart, c:line3DChart
{
    public bool Is3D { get; }
    public LineGrouping Grouping { get; set; }           // Standard, Stacked, PercentStacked
    public bool ShowMarkers { get; set; }                // c:marker (2D only)
    public ChartLines? DropLines { get; }
    public ChartLines? HighLowLines { get; }             // 2D only
    public UpDownBars? UpDownBars { get; }               // 2D only
    public int GapDepth { get; set; }                    // 3D only
}

public sealed class AreaChartGroup : ChartGroup         // c:areaChart, c:area3DChart
{
    public bool Is3D { get; }
    public LineGrouping Grouping { get; set; }
    public ChartLines? DropLines { get; }
    public int GapDepth { get; set; }                    // 3D only
}

public sealed class PieChartGroup : ChartGroup          // c:pieChart, c:pie3DChart
{
    public bool Is3D { get; }
    public int FirstSliceAngle { get; set; }             // 0..360 degrees, 2D only
}

public sealed class DoughnutChartGroup : ChartGroup     // c:doughnutChart
{
    public int FirstSliceAngle { get; set; }             // 0..360
    public int HoleSize { get; set; }                    // 1..90 percent; 0 when the file has none
}

public sealed class OfPieChartGroup : ChartGroup        // c:ofPieChart
{
    public OfPieType OfPieType { get; set; }             // Pie or Bar
    public OfPieSplitType SplitType { get; set; }        // Auto, Custom, Percent, Position, Value
    public double? SplitPosition { get; set; }
    public IReadOnlyList<int> CustomSplitPoints { get; } // c:custSplit/c:secondPiePt
    public void AddCustomSplitPoint(int pointIndex);
    public void RemoveCustomSplitPoint(int pointIndex);
    public int SecondPieSize { get; set; }               // 5..200 percent, default 75
    public int GapWidth { get; set; }                    // 0..500, default 150
    public ChartLines? SeriesLines { get; }
}

public sealed class RadarChartGroup : ChartGroup   { public RadarStyle Style { get; set; } }      // Standard, Marker, Filled
public sealed class ScatterChartGroup : ChartGroup { public ScatterStyle Style { get; set; } }    // None, Line, LineMarker, Marker, Smooth, SmoothMarker
public sealed class StockChartGroup : ChartGroup
{
    public ChartLines? DropLines { get; }
    public ChartLines? HighLowLines { get; }
    public UpDownBars? UpDownBars { get; }
}
public sealed class SurfaceChartGroup : ChartGroup      // c:surfaceChart, c:surface3DChart
{
    public bool Is3D { get; }
    public bool Wireframe { get; set; }
    public IReadOnlyList<BandFormat> BandFormats { get; }   // c:bandFmts, sparse by band index
}
public sealed class BubbleChartGroup : ChartGroup
{
    public bool Bubble3D { get; set; }
    public int BubbleScale { get; set; }                 // 0..300 percent, default 100
    public bool ShowNegativeBubbles { get; set; }
    public BubbleSizeRepresents SizeRepresents { get; set; }   // Area (default) or Width
}
public sealed class ExtendedChartGroup : ChartGroup     // all series of a cx: plot area region
{
    public ExtendedChartLayout Layout { get; }           // Treemap, Sunburst, Histogram, Pareto, BoxWhisker, Waterfall, Funnel, RegionMap
}

public enum BarDirection { Column, Bar }
public enum BarGrouping { Clustered, Stacked, PercentStacked, Standard }
public enum LineGrouping { Standard, Stacked, PercentStacked }
public enum BarShape { Box, Cylinder, Cone, ConeToMax, Pyramid, PyramidToMax }
public enum OfPieType { Pie, Bar }
public enum OfPieSplitType { Auto, Custom, Percent, Position, Value }
public enum RadarStyle { Standard, Marker, Filled }
public enum ScatterStyle { None, Line, LineMarker, Marker, Smooth, SmoothMarker }
public enum BubbleSizeRepresents { Area, Width }
public sealed record BandFormat(int Index, ChartElementFormat Format);
public readonly record struct ChartGroupDescriptor(ChartGroupKind Kind, BarGrouping? BarGrouping, LineGrouping? LineGrouping, BarDirection? Direction, BarShape? Shape);
```

### 3.5 Series and data dimensions

```csharp
public sealed class ChartSeries : ChartElement
{
    public ChartGroup Group { get; }
    public int Index { get; }                            // c:idx, unique within the chart
    public int Order { get; set; }                       // c:order
    public ChartType Type { get; }                       // derived per series (section 6.4)
    public ChartText Name { get; }                       // c:tx: reference, literal or none
    public void SetName(string name);

    public ChartValues Categories { get; }              // c:cat; for scatter and bubble the c:xVal dimension
    public ChartValues Values { get; }                  // c:val; for scatter and bubble the c:yVal dimension
    public ChartValues XValues => Categories;
    public ChartValues YValues => Values;
    public ChartValues? BubbleSizes { get; }             // bubble only
    public ChartValues? Sizes { get; }                   // extended: treemap and sunburst size
    public ChartValues? ColorValues { get; }             // extended: region map colorVal or colorStr
    public ChartValues? EntityIds { get; }               // extended: region map entityId
    public int PointCount { get; }                       // largest ptCount of the plotted dimensions

    public ChartElementFormat Format { get; }
    public Marker? Marker { get; }                       // line, radar, scatter
    public Marker GetOrCreateMarker();
    public bool Smooth { get; set; }                     // line, scatter
    public bool InvertIfNegative { get; set; }           // bar, bubble
    public ColorSpec? InvertedFillColor { get; set; }    // c14:invertSolidFillFmt
    public int Explosion { get; set; }                   // pie family, percent of radius
    public BarShape? Shape { get; set; }                 // 3D bar per-series override
    public bool Bubble3D { get; set; }                   // bubble
    public PictureOptions? PictureOptions { get; set; }  // bar, area, bubble with picture fill

    public IReadOnlyList<ChartDataPoint> Points { get; } // views 0..PointCount-1
    public IReadOnlyList<DataPointFormat> PointFormats { get; }   // sparse c:dPt
    public DataPointFormat GetOrCreatePointFormat(int pointIndex);
    public void ClearPointFormat(int pointIndex);

    public DataLabelSettings? DataLabels { get; }        // series c:dLbls
    public DataLabelSettings GetOrCreateDataLabels();
    public IReadOnlyList<Trendline> Trendlines { get; }
    public Trendline AddTrendline(TrendlineType type);
    public void RemoveTrendline(Trendline trendline);
    public IReadOnlyList<ErrorBars> ErrorBars { get; }   // at most one per direction
    public ErrorBars SetErrorBars(ErrorBarDirection direction, ErrorBarValueType valueType, double value);
    public void RemoveErrorBars(ErrorBarDirection direction);

    public string? UniqueId { get; }                     // c16:uniqueId
    public bool IsFiltered { get; }                      // c15 filtered series (kept, not plotted)
    public ExtendedSeriesSettings? Extended { get; }     // chartEx layout properties, section 3.14

    public void SetValues(IReadOnlyList<double?> values);
    public void SetType(ChartType type, AxisGroup axisGroup = AxisGroup.Primary);  // combination, section 6.5
    public void SetAxisGroup(AxisGroup axisGroup);
    public ColorSpec GetAutomaticColor();                // section 6.2
}

public enum ChartDimension
{
    SeriesName, Categories, Values, XValues, YValues, BubbleSizes, Sizes,
    ColorValues, EntityIds, ErrorPlus, ErrorMinus, DataLabelRange,
}

public enum ChartValueSource { None, Reference, NumberLiterals, StringLiterals }

public sealed class ChartValues : ChartElement
{
    public ChartDimension Dimension { get; }
    public ChartValueSource Source { get; }
    public string? Formula { get; }                      // c:f text, kept verbatim
    public string? FormatCode { get; }                   // cache or literal formatCode
    public int PointCount { get; }                       // ptCount
    public int LevelCount { get; }                       // > 1 only for multi-level and hierarchical categories
    public bool IsNumeric { get; }                       // numRef or numLit
    public ChartValue this[int index] { get; }           // level 0; Blank when no point
    public ChartValue GetValue(int index, int level);
    public bool IsCacheStale { get; }
    public void SetReference(string formula);            // rebinds to workbook cells and refreshes the cache
    public void SetLiterals(IReadOnlyList<ChartValue> values, string? formatCode = null);
}

public readonly record struct ChartValue(ChartValueKind Kind, double Number, string? Text, string? FormatCode)
{
    public static ChartValue Blank { get; }
    public static ChartValue FromNumber(double value, string? formatCode = null);
    public static ChartValue FromText(string value);
}
public enum ChartValueKind { Blank, Number, Text, Error }   // Error keeps the token (#N/A …) in Text

public sealed class ChartText : ChartElement             // series names, titles, display-unit and trendline labels
{
    public ChartTextKind Kind { get; }                   // None, Literal, Reference, Rich
    public string? Formula { get; }
    public string PlainText { get; }                     // cached or literal text, or the rich text flattened
    public TextBody? Rich { get; }                       // [11] text body for c:rich
}
public enum ChartTextKind { None, Literal, Reference, Rich }
```

### 3.6 Categories

Multi-level categories (`c:multiLvlStrRef`) have `LevelCount > 1`.

- Level 0 is the first `c:lvl`: the leaf labels, nearest the axis.
- Higher levels hold group labels. They are sparse: a group label sits at the index of the first leaf it spans.
- Chart-level categories are the categories of the first plotted series that has any. They are the ones the category axis shows (section 6.8).

```csharp
public sealed class ChartCategories : ChartElement      // chart.Data.Categories
{
    public int Count { get; }
    public int LevelCount { get; }
    public ChartCategory this[int index] { get; }
    public IReadOnlyList<CategoryGroup> GetGroups(int level);   // spans computed from sparse group labels
    public bool IsReference { get; }
    public string? Formula { get; }
    public void Set(IReadOnlyList<string?> labels);
    public void Set(IReadOnlyList<IReadOnlyList<string?>> levels);   // levels[0] = leaf labels
    public void SetDates(IReadOnlyList<DateOnly> dates, string formatCode = "m/d/yyyy");
    public void SetNumbers(IReadOnlyList<double> values, string? formatCode = null);
    public void Insert(int index, string label);
    public void RemoveAt(int index);                     // removes the category row for every series
    public void SetGroupLabel(int level, int index, string? label);
}
public readonly record struct ChartCategory(int Index, ChartValue Value, IReadOnlyList<string?> GroupLabels);
public readonly record struct CategoryGroup(int Level, int Start, int Count, string? Label);
```

### 3.7 Data points

```csharp
public sealed class ChartDataPoint                      // view; created on demand, not stored
{
    public ChartSeries Series { get; }
    public int Index { get; }
    public ChartValue Value { get; }                     // Values[Index]
    public ChartValue Category { get; }                  // Categories[Index] (X value for scatter and bubble)
    public ChartValue? BubbleSize { get; }
    public ChartValue? Size { get; }
    public ChartValue? ErrorPlus(ErrorBarDirection d);   // custom error amounts at this point
    public ChartValue? ErrorMinus(ErrorBarDirection d);
    public DataPointFormat? Format { get; }              // null: inherits the series
    public DataPointFormat GetOrCreateFormat();
    public DataLabel? Label { get; }
    public DataLabel GetOrCreateLabel();
    public bool IsSubtotal { get; set; }                 // waterfall only
    public IReadOnlyList<HierarchyLevelFormat> Levels { get; }   // treemap and sunburst ancestor levels
    public ColorSpec GetAutomaticColor();                // section 6.2
}

public sealed class DataPointFormat : ChartElement     // c:dPt or cx:dataPt
{
    public int Index { get; }
    public ChartElementFormat Format { get; }
    public Marker? Marker { get; }
    public int? Explosion { get; set; }
    public bool? InvertIfNegative { get; set; }
    public bool? Bubble3D { get; set; }
    public PictureOptions? PictureOptions { get; set; }
}

public sealed class HierarchyLevelFormat : ChartElement   // format and label of one ancestor node of a hierarchical point
{
    public int Level { get; }
    public ChartElementFormat Format { get; }
    public DataLabel? Label { get; }
}
```

### 3.8 Axes

```csharp
public sealed class ChartAxis : ChartElement
{
    public uint Id { get; }                              // c:axId
    public AxisKind Kind { get; }                        // Category, Value, Date, Series
    public AxisRole Role { get; }
    public ChartAxis? CrossAxis { get; }
    public AxisPosition Position { get; set; }           // Bottom, Left, Right, Top
    public bool IsDeleted { get; set; }                  // c:delete
    public AxisScaling Scaling { get; set; }
    public ChartLines? MajorGridlines { get; }
    public ChartLines? MinorGridlines { get; }
    public void SetGridlines(bool major, bool minor);
    public ChartTitle? Title { get; }
    public ChartTitle SetTitle(string text);
    public void RemoveTitle();
    public AxisNumberFormat? NumberFormat { get; set; }
    public TickMark MajorTickMark { get; set; }          // Cross, Inside, None, Outside
    public TickMark MinorTickMark { get; set; }
    public TickLabelPosition TickLabelPosition { get; set; }   // High, Low, NextTo, None
    public ChartElementFormat Format { get; }
    public ChartTextFormat TextFormat { get; }
    public Angle? TickLabelRotation { get; set; }        // txPr bodyPr rot, -90..90 degrees
    public AxisCrosses Crosses { get; set; }             // AutoZero, Maximum, Minimum, Value
    public double? CrossesAt { get; set; }               // with Crosses = Value
    public CrossBetween? CrossBetween { get; set; }      // value axes: Between or MidpointOfCategory
    public double? MajorUnit { get; set; }               // null: automatic
    public double? MinorUnit { get; set; }
    public DisplayUnits? DisplayUnits { get; set; }      // value axes

    // Category and date axes
    public bool AutoCategoryKind { get; set; }           // c:auto
    public LabelAlignment LabelAlignment { get; set; }   // Center, Left, Right
    public int LabelOffset { get; set; }                 // 0..1000 percent, default 100
    public int? TickLabelSkip { get; set; }              // null: automatic
    public int? TickMarkSkip { get; set; }
    public bool NoMultiLevelLabels { get; set; }
    public TimeUnit? BaseTimeUnit { get; set; }
    public TimeUnit? MajorTimeUnit { get; set; }
    public TimeUnit? MinorTimeUnit { get; set; }
    public void SetCategoryKind(AxisKind kind);          // Category or Date (catAx and dateAx swap)
    public void SetCategoryKindAutomatically();          // Date when categories are dates (section 6.8)

    // Extended chart axes (cx:axis)
    public bool IsHidden { get; set; }
    public int? CategoryGapWidth { get; set; }
}

public enum AxisKind { Category, Value, Date, Series }
public enum AxisPosition { Bottom, Left, Right, Top }
public enum AxisOrientation { MinMax, MaxMin }
public sealed record AxisScaling(AxisOrientation Orientation = AxisOrientation.MinMax,
    double? Minimum = null, double? Maximum = null, double? LogBase = null);   // LogBase 2..1000
public enum TickMark { Cross, Inside, None, Outside }
public enum TickLabelPosition { High, Low, NextTo, None }
public enum AxisCrosses { AutoZero, Maximum, Minimum, Value }
public enum CrossBetween { Between, MidpointOfCategory }
public enum LabelAlignment { Center, Left, Right }
public enum TimeUnit { Days, Months, Years }
public enum BuiltInDisplayUnit { Hundreds, Thousands, TenThousands, HundredThousands, Millions, TenMillions, HundredMillions, Billions, Trillions, Percentage }   // Percentage: cx:units, Pareto axis
public sealed class DisplayUnits : ChartElement   // made with a built-in unit or a custom one
{ public DisplayUnits(BuiltInDisplayUnit builtIn, bool showLabel); public DisplayUnits(double custom, bool showLabel); public BuiltInDisplayUnit? BuiltIn { get; } public double? Custom { get; } public bool ShowLabel { get; set; } public ChartTitle? Label { get; } }
public readonly record struct AxisNumberFormat(string FormatCode, bool SourceLinked);
```

### 3.9 Titles, legend and manual layout

```csharp
public sealed class ChartTitle : ChartElement
{
    public ChartText? Text { get; }                      // null: automatic text (section 6.7)
    public bool Overlay { get; set; }
    public ManualLayout? Layout { get; set; }
    public ChartElementFormat Format { get; }
    public ChartTextFormat TextFormat { get; }
    public void SetText(string text);
    public void SetText(TextBody rich);
    public void SetReference(string formula);
    public void SetAutomatic();
    public string GetEffectiveText();
    public ChartSidePosition? SidePosition { get; set; }  // cx:title@pos, extended charts
    public ChartSideAlignment? SideAlignment { get; set; } // cx:title@align
}
public enum ChartSidePosition { Left, Top, Right, Bottom }
public enum ChartSideAlignment { Minimum, Center, Maximum }

public sealed class Legend : ChartElement
{
    public LegendPosition Position { get; set; }         // Bottom, TopRight, Left, Right (default), Top
    public bool Overlay { get; set; }
    public ManualLayout? Layout { get; set; }
    public ChartElementFormat Format { get; }
    public ChartTextFormat TextFormat { get; }
    public IReadOnlyList<LegendEntry> Overrides { get; } // c:legendEntry elements
    public IReadOnlyList<LegendItem> GetEntries();       // effective entry list, section 6.6
    public LegendEntry GetOrCreateEntry(int entryIndex);
    public void HideEntry(int entryIndex);
    public void ShowEntry(int entryIndex);
    public ChartSideAlignment? SideAlignment { get; set; } // cx:legend@align, extended charts
}
public enum LegendPosition { Bottom, TopRight, Left, Right, Top }
public sealed class LegendEntry : ChartElement { public int Index { get; } public bool IsDeleted { get; set; } public ChartTextFormat? TextFormat { get; } }
public readonly record struct LegendItem(int EntryIndex, LegendItemSource Source, int? SeriesIndex, int? PointIndex, int? TrendlineIndex, string Text, bool IsDeleted);
public enum LegendItemSource { Series, Point, Trendline, SurfaceBand, WaterfallIncrease, WaterfallDecrease, WaterfallTotal, Branch, ColorScale }   // Branch: treemap and sunburst; ColorScale: region map

public sealed record ManualLayout(
    LayoutTarget Target = LayoutTarget.Outer,            // Inner is valid for the plot area only
    LayoutMode XMode = LayoutMode.Factor, LayoutMode YMode = LayoutMode.Factor,
    LayoutMode WidthMode = LayoutMode.Factor, LayoutMode HeightMode = LayoutMode.Factor,
    double? X = null, double? Y = null, double? Width = null, double? Height = null);   // fractions of the chart space
public enum LayoutTarget { Outer, Inner }
public enum LayoutMode { Edge, Factor }
```

### 3.10 Data labels

```csharp
public sealed class DataLabelSettings : ChartElement   // c:dLbls at group or series level
{
    public bool IsDeleted { get; set; }                  // c:delete: no labels at this level
    public bool? ShowLegendKey { get; set; }
    public bool? ShowValue { get; set; }
    public bool? ShowCategoryName { get; set; }
    public bool? ShowSeriesName { get; set; }
    public bool? ShowPercentage { get; set; }
    public bool? ShowBubbleSize { get; set; }
    public bool? ShowValueFromCells { get; set; }        // c15:showDataLabelsRange
    public ChartValues? ValueFromCellsRange { get; }     // c15:datalabelsRange on the series
    public void SetValueFromCellsRange(string formula);
    public string? Separator { get; set; }
    public DataLabelPosition? Position { get; set; }
    public AxisNumberFormat? NumberFormat { get; set; }
    public ChartElementFormat Format { get; }
    public ChartTextFormat TextFormat { get; }
    public bool? ShowLeaderLines { get; set; }
    public ChartLines? LeaderLines { get; }
    public PresetGeometryKind? CalloutShape { get; set; } // c15 label shape, preset of [09]
    public IReadOnlyList<DataLabel> Labels { get; }      // per-point overrides (series level only)
    public DataLabel GetOrCreateLabel(int pointIndex);
    public int CountVisibleLabels();
}

public sealed class DataLabel : ChartElement             // c:dLbl
{
    public int Index { get; }
    public bool IsDeleted { get; set; }
    public ManualLayout? Layout { get; set; }
    public ChartText? Text { get; }                      // rich override with field runs
    public void SetText(TextBody rich);
    public void ClearText();
    // The same nullable flags, separator, position, number format, formats and callout shape as DataLabelSettings.
    public string GetText();                             // effective label text, section 6.13
    public static FieldType GetFieldType(DataLabelField field);  // the a:fld type of a field
    public static DataLabelField? GetField(FieldType type);      // null for a type that is no field of a label
}

public enum DataLabelPosition { BestFit, Bottom, Center, InsideBase, InsideEnd, Left, OutsideEnd, Right, Top }
public enum DataLabelField { Value, SeriesName, CategoryName, Percentage, BubbleSize, CellRange, CellReference }
```

### 3.11 Decorations

```csharp
public sealed class Trendline : ChartElement
{
    public string? Name { get; set; }                    // null: automatic name, for example "Linear (North)"
    public TrendlineType Type { get; set; }              // Exponential, Linear, Logarithmic, MovingAverage, Polynomial, Power
    public int Order { get; set; }                       // 2..6, polynomial
    public int Period { get; set; }                      // 2..255, moving average
    public double Forward { get; set; }                  // >= 0, in X units
    public double Backward { get; set; }
    public double? Intercept { get; set; }
    public bool DisplayEquation { get; set; }
    public bool DisplayRSquared { get; set; }
    public TrendlineLabel? Label { get; }
    public ChartElementFormat Format { get; }
}
public enum TrendlineType { Exponential, Linear, Logarithmic, MovingAverage, Polynomial, Power }
public sealed class TrendlineLabel : ChartElement { public ManualLayout? Layout { get; set; } public ChartText? Text { get; } public AxisNumberFormat? NumberFormat { get; set; } public ChartElementFormat Format { get; } public ChartTextFormat TextFormat { get; } }

public sealed class ErrorBars : ChartElement
{
    public ErrorBarDirection Direction { get; }          // X or Y
    public ErrorBarType Type { get; set; }               // Both, Minus, Plus
    public ErrorBarValueType ValueType { get; set; }     // Custom, Fixed, Percentage, StandardDeviation, StandardError
    public double Value { get; set; }
    public bool NoEndCap { get; set; }
    public ChartValues? Plus { get; }                    // custom
    public ChartValues? Minus { get; }
    public void SetCustomValues(IReadOnlyList<double?>? plus, IReadOnlyList<double?>? minus);
    public ChartElementFormat Format { get; }
}
public enum ErrorBarDirection { X, Y }
public enum ErrorBarType { Both, Minus, Plus }
public enum ErrorBarValueType { Custom, Fixed, Percentage, StandardDeviation, StandardError }

public sealed class UpDownBars : ChartElement { public int GapWidth { get; set; } public ChartElementFormat UpBars { get; } public ChartElementFormat DownBars { get; } }
public sealed class ChartLines : ChartElement { public ChartElementFormat Format { get; } }   // gridlines, drop, high-low, series, leader lines

public sealed class Marker : ChartElement
{
    public MarkerSymbol Symbol { get; set; }             // Auto, Circle, Dash, Diamond, Dot, None, Picture, Plus, Square, Star, Triangle, X
    public int? Size { get; set; }                       // 2..72 points
    public ChartElementFormat Format { get; }
}
public enum MarkerSymbol { Auto, Circle, Dash, Diamond, Dot, None, Picture, Plus, Square, Star, Triangle, X }

public sealed class View3D : ChartElement
{
    public int? RotationX { get; set; }                  // -90..90
    public int? RotationY { get; set; }                  // 0..360
    public int? HeightPercent { get; set; }              // 5..500; null: automatic height
    public int? DepthPercent { get; set; }               // 20..2000
    public bool? RightAngleAxes { get; set; }
    public int? Perspective { get; set; }                // 0..240
}

public sealed class ChartSurface : ChartElement { public int? Thickness { get; set; } public ChartElementFormat Format { get; } public PictureOptions? PictureOptions { get; set; } }
public sealed record PictureOptions(bool ApplyToFront = true, bool ApplyToSides = true, bool ApplyToEnd = true,
    PictureFormat Format = PictureFormat.Stretch, double StackUnit = 1);
public enum PictureFormat { Stretch, Stack, StackScale }

public sealed class ChartDataTable : ChartElement
{
    public bool ShowHorizontalBorder { get; set; }
    public bool ShowVerticalBorder { get; set; }
    public bool ShowOutline { get; set; }
    public bool ShowLegendKeys { get; set; }
    public ChartElementFormat Format { get; }
    public ChartTextFormat TextFormat { get; }
}
```

### 3.12 Chart formatting and text

`ChartElementFormat` wraps the DrawingML shape-property model of [10]: `Fill?`, `LineProperties?`, `EffectProperties?`, `Scene3D?` and `Shape3D?`, plus `PresetGeometryKind?` for label callouts. Each part is either *declared* (present in `c:spPr`) or *absent*. Absent means automatic (section 6.1), which is different from a declared "no fill" (`a:noFill`).

`ChartTextFormat` wraps the text model of [11]:

- `Body` (`a:bodyPr`: rotation, vertical text, anchor, wrap, insets, autofit);
- `ListStyle` (preserved);
- `Paragraph` (`a:pPr` of the first paragraph: alignment, spacing, line breaks, RTL, indents, tabs);
- `DefaultRun` (`a:defRPr`: font, size, color, bold, italic, underline, strike, caps, spacing, language).

Rich text (`c:rich`) is a full [11] `TextBody`.

```csharp
public sealed class ChartElementFormat
{
    public Fill? Fill { get; set; }                      // [10]
    public LineProperties? Line { get; set; }            // [10]
    public EffectProperties? Effects { get; set; }       // [10]
    public Scene3D? Scene3D { get; set; }                // [10]
    public Shape3D? Shape3D { get; set; }                // [10]
    public bool IsDeclared { get; }                      // c:spPr present
    public EffectiveShapeFormat GetEffective();          // section 6.1, with source level
    public EffectiveExplanation Explain(ShapeFormatProperty property);
}

public sealed class ChartTextFormat
{
    public TextBodyProperties Body { get; }              // [11]
    public ParagraphProperties Paragraph { get; }        // [11]
    public RunProperties DefaultRun { get; }             // [11]
    public void CopyFrom(TextBody source);               // takes the first paragraph's properties
    public void CopyTo(TextBody target);
    public EffectiveRunProperties GetEffective();        // section 6.3
}
```

### 3.13 Chart styles and color styles

```csharp
public sealed class ChartStylePart                      // cs:chartStyle
{
    public int Id { get; set; }
    public IReadOnlyList<ChartStyleEntry> Entries { get; }
    public ChartStyleEntry? Get(ChartStyleElement element);
}
public enum ChartStyleElement
{
    AxisTitle, CategoryAxis, ChartArea, DataLabel, DataLabelCallout, DataPoint, DataPoint3D, DataPointLine,
    DataPointMarker, DataPointMarkerLayout, DataPointWireframe, DataTable, DownBar, DropLine, ErrorBar, Floor,
    GridlineMajor, GridlineMinor, HighLowLine, LeaderLine, Legend, PlotArea, PlotArea3D,
    SeriesAxis, SeriesLine, Title, TrendlineLabel, Trendline, UpBar, ValueAxis, Wall,
}
public sealed record ChartStyleEntry(
    ChartStyleElement Element, StyleMatrixReference? LineRef, StyleMatrixReference? FillRef,
    StyleMatrixReference? EffectRef, FontReference? FontRef, ShapeFormat? ShapeProperties,
    RunProperties? DefaultRun, TextBodyProperties? Body, MarkerLayout? MarkerLayout,   // [08] reference types
    ChartStyleEntryModifiers Modifiers, double? LineWidthScale,
    ChartStyleColor? LineStyleColor, ChartStyleColor? FillStyleColor, ChartStyleColor? EffectStyleColor, ChartStyleColor? FontStyleColor);
[Flags] public enum ChartStyleEntryModifiers { None = 0, AllowNoFillOverride = 1, AllowNoLineOverride = 2 }
public sealed record ChartStyleColor(int? Index, bool IgnoreColorStyleTransforms, IReadOnlyList<ColorTransform> Transforms);   // Index null: auto
public readonly record struct MarkerLayout(MarkerSymbol? Symbol, int? Size);

public sealed class ChartColorStylePart                 // cs:colorStyle
{
    public int Id { get; set; }
    public ColorStyleMethod Method { get; set; }         // Cycle, WithinLinear, AcrossLinear, WithinLinearReversed, AcrossLinearReversed, Unknown
    public IReadOnlyList<ColorSpec> Colors { get; }
    public IReadOnlyList<ColorVariation> Variations { get; }   // ordered color transforms ([04] ColorSpec transforms)
}
```

### 3.14 Extended charts

```csharp
public enum ExtendedChartLayout { Treemap, Sunburst, Histogram, Pareto, BoxWhisker, Waterfall, Funnel, RegionMap }
public enum ExtendedSeriesLayout { ClusteredColumn, ParetoLine, BoxWhisker, Funnel, RegionMap, Sunburst, Treemap, Waterfall }

public abstract class ExtendedSeriesSettings : ChartElement { public ExtendedSeriesLayout Layout { get; } }

public sealed class HistogramBinning : ExtendedSeriesSettings          // cx:layoutPr/cx:binning or cx:aggregation
{
    public HistogramBinMode Mode { get; set; }           // Automatic, ByCategory, BinWidth, BinCount
    public double? BinWidth { get; set; }                // > 0
    public int? BinCount { get; set; }                   // 1..1000
    public BinIntervalClosure Closure { get; set; }      // Right (default) or Left
    public BinLimit Underflow { get; set; }              // None, Automatic, or Value(x)
    public BinLimit Overflow { get; set; }
}
public enum HistogramBinMode { Automatic, ByCategory, BinWidth, BinCount }
public enum BinIntervalClosure { Right, Left }
public readonly record struct BinLimit(BinLimitKind Kind, double Value);
public enum BinLimitKind { None, Automatic, Value }

public sealed class ParetoSettings : ExtendedSeriesSettings { public ChartElementFormat LineFormat { get; } public HistogramBinning? Binning { get; } }
public sealed class TreemapSettings : ExtendedSeriesSettings { public ParentLabelLayout ParentLabelLayout { get; set; } }   // None, Banner, Overlapping
public enum ParentLabelLayout { None, Banner, Overlapping }
public sealed class SunburstSettings : ExtendedSeriesSettings { }
public sealed class BoxWhiskerSettings : ExtendedSeriesSettings
{
    public QuartileMethod QuartileMethod { get; set; }   // Exclusive (default) or Inclusive
    public bool ShowMeanLine { get; set; }
    public bool ShowMeanMarkers { get; set; }
    public bool ShowInnerPoints { get; set; }
    public bool ShowOutliers { get; set; }
}
public enum QuartileMethod { Exclusive, Inclusive }
public sealed class WaterfallSettings : ExtendedSeriesSettings
{
    public IReadOnlyList<int> Subtotals { get; }         // cx:subtotals/cx:idx
    public void SetSubtotal(int pointIndex, bool isSubtotal);
    public bool ShowConnectorLines { get; set; }
}
public sealed class FunnelSettings : ExtendedSeriesSettings { public int? GapWidth { get; set; } }   // view of the funnel category axis CategoryGapWidth
public sealed class RegionMapSettings : ExtendedSeriesSettings
{
    public RegionMapProjection Projection { get; set; }  // Automatic, Mercator, Miller, Robinson, Albers
    public RegionLabelLayout RegionLabels { get; set; }  // None, BestFitOnly, ShowAll
    public RegionMapArea Area { get; set; }              // mapping level, see the enum below
    public string? CultureLanguage { get; set; }
    public string? CultureRegion { get; set; }
    public string? Attribution { get; }
    public GeoCacheBlob? Cache { get; }                  // opaque cached geometry (provider ID + bytes), preserved
    public ValueColorScale? ValueColors { get; set; }    // cx:valueColors and cx:valueColorPositions
}
public sealed record ValueColorScale(ColorSpec Min, ColorSpec? Mid, ColorSpec Max, ColorScalePosition MinPosition, ColorScalePosition? MidPosition, ColorScalePosition MaxPosition);
public readonly record struct ColorScalePosition(ColorScalePositionKind Kind, double Value);
public enum ColorScalePositionKind { ExtremeValue, Number, Percent }
public enum RegionMapArea { Automatic, DataOnly, PostalCode, County, State, CountryRegion, CountryRegionList, World }   // ST_GeoMappingLevel
public enum RegionMapProjection { Automatic, Mercator, Miller, Robinson, Albers }
public enum RegionLabelLayout { None, BestFitOnly, ShowAll }
public sealed record GeoCacheBlob(string Provider, BlobId Content, bool IsBinary);   // preserved verbatim, never decoded for network use

public sealed class ChartUserShapes : ChartElement       // cdr: drawing part, shapes of [09] in chart-relative anchors
{
    public ShapeCollection Shapes { get; }
    public ChartShapeAnchor GetAnchor(Shape shape);
    public void SetAnchor(Shape shape, ChartShapeAnchor anchor);
}
public sealed record ChartShapeAnchor(ChartShapeAnchorKind Kind, double FromX, double FromY, double? ToX, double? ToY, Length? Width, Length? Height);
public enum ChartShapeAnchorKind { RelativeSize, AbsoluteSize }
```

### 3.15 Chart data and workbook

```csharp
public sealed class ChartData : ChartElement
{
    public ChartDataSourceKind SourceKind { get; }       // EmbeddedWorkbook, ExternalWorkbook, None
    public WorkbookFormat? WorkbookFormat { get; }       // Xlsx, Xlsm, Xltx, Xltm, Xlsb, LegacyBiff, Unknown
    public Uri? ExternalWorkbook { get; }
    public bool AutoUpdate { get; set; }                 // c:externalData/c:autoUpdate
    public bool HasWorkbook { get; }
    public ChartWorkbook GetWorkbook();                  // lazy load from the blob store; may recover from caches
    public ChartCategories Categories { get; }
    public ChartCategories? SecondaryCategories { get; } // categories of the secondary axis group
    public PlotBy PlotBy { get; }                        // Columns or Rows: series orientation in the data range
    public string? GetDataRange();                       // for example "Sheet1!$A$1:$D$5"
    public void SetDataRange(string range, PlotBy? plotBy = null);
    public void SwitchRowColumn();
    public ChartSeries AddSeries(string name, IReadOnlyList<double?> values, ChartType? type = null);
    public ChartSeries InsertSeries(int position, string name, IReadOnlyList<double?> values, ChartType? type = null);
    public void RemoveSeries(ChartSeries series, bool clearCells = false);
    public void MoveSeries(ChartSeries series, int newPosition);
    public ChartRefreshResult Refresh(ChartRefreshOptions? options = null);   // recalculate, then rewrite caches
    public void LinkExternalWorkbook(Uri target, ExternalWorkbookLinkOptions? options = null);
    public void EmbedWorkbook();                         // converts an external link into an embedded copy
    public void ReplaceWorkbook(Stream source, bool refreshCaches = true);
    public void CopyWorkbookTo(Stream destination);
    public ChartBindingResult Bind(ChartDataBinding binding);   // Enhancement, section 3.20
}
public enum ChartDataSourceKind { None, EmbeddedWorkbook, ExternalWorkbook }
public enum WorkbookFormat { Xlsx, Xlsm, Xltx, Xltm, Xlsb, LegacyBiff, Unknown }
public enum PlotBy { Columns, Rows }

namespace PowerSharp.Spreadsheet;

public sealed class ChartWorkbook
{
    public IReadOnlyList<Worksheet> Worksheets { get; }
    public Worksheet AddWorksheet(string name);
    public DateSystem DateSystem { get; set; }           // Excel1900 or Excel1904
    public IReadOnlyList<DefinedName> DefinedNames { get; }
    public Cell GetCell(string reference);               // "Sheet1!B2" or "'My sheet'!$B$2"
    public Cell GetCell(int worksheetIndex, int row, int column);   // zero-based
    public IReadOnlyList<Cell> GetCells(string range, bool skipHidden = false);
    public RecalculationResult Recalculate(RecalculationOptions? options = null, CancellationToken ct = default);
    public void Clear(int worksheetIndex);
}

public sealed class Worksheet
{
    public string Name { get; set; }
    public int Index { get; }
    public Cell this[int row, int column] { get; }
    public IReadOnlyList<SpreadsheetTable> Tables { get; }
    public bool IsRowHidden(int row);
    public bool IsColumnHidden(int column);
    public CellRange? UsedRange { get; }
}

public sealed class Cell
{
    public Worksheet Worksheet { get; }
    public int Row { get; }                              // zero-based
    public int Column { get; }
    public CellValue Value { get; }
    public string? Formula { get; }                      // A1 style, without the leading '='
    public string? FormulaR1C1 { get; }
    public string NumberFormatCode { get; }              // effective code; "General" by default
    public int? BuiltInNumberFormatId { get; }
    public bool IsHidden { get; }                        // row or column hidden
    public void SetValue(double value);
    public void SetValue(string? value);
    public void SetValue(bool value);
    public void SetValue(DateTime value);                // stored as a serial in the workbook date system
    public void SetValue(object? value);                 // double, int, long, decimal, string, bool, DateTime, DateOnly, null
    public void SetFormula(string formula);              // A1 style; FormulaSyntaxException on bad syntax
    public void SetFormulaR1C1(string formula);
    public void SetNumberFormat(string formatCode);
    public CellValue Calculate();                        // evaluates this cell and its precedents
}

public readonly record struct CellValue(CellValueKind Kind, double Number, string? Text, bool Boolean, CellError Error);
public enum CellValueKind { Empty, Number, Text, Boolean, Error }
public enum CellError { Null, Div0, Value, Ref, Name, Num, NA, GettingData, Spill, Calc }
public readonly record struct CellReference(int Row, int Column, bool RowAbsolute, bool ColumnAbsolute, string? Sheet);
public readonly record struct CellRange(CellReference Start, CellReference End);
public enum DateSystem { Excel1900, Excel1904 }
```

More workbook members are sketched next to their algorithms: `DefinedName`, `AddDefinedName` and `RemoveDefinedName`, row and column insertion and deletion, `SpreadsheetTable`, `Cell.Explain` and `ExternalWorkbookLinkOptions` (section 6.11). Recalculation options, results, cycles and evaluation traces are in section 6.12. The presentation-level `p15:chartTrackingRefBased` flag ("chart properties follow data point") belongs to the presentation properties of [07], not to this chapter's model.

### 3.16 Formula engine

The formula engine is part of `PowerSharp.Spreadsheet`. It parses formulas into an immutable syntax tree (`FormulaExpression`) and evaluates them against a `ChartWorkbook`. It keeps a dependency graph (`DependencyGraph`) for incremental recalculation. Functions are implemented in a static table indexed by function ID (no reflection, AP6). Section 6.11 lists the function set and its priorities, and section 6.12 the recalculation algorithm.

### 3.17 Number formats

```csharp
public sealed class NumberFormatCode                    // parsed, immutable, cached by text
{
    public static NumberFormatCode Parse(string code);   // never throws; invalid codes parse as General with Errors set
    public static NumberFormatCode General { get; }
    public string Text { get; }
    public IReadOnlyList<NumberFormatSection> Sections { get; }
    public bool IsGeneral { get; }
    public bool IsDateTime { get; }
    public bool IsPercent { get; }
    public bool IsText { get; }
    public IReadOnlyList<string> Errors { get; }
}

public static class NumberFormatter
{
    public static FormattedValue Format(double value, NumberFormatCode code, NumberFormatContext context);
    public static FormattedValue Format(CellValue value, NumberFormatCode code, NumberFormatContext context);
    public static FormattedValue Format(ChartValue value, NumberFormatCode code, NumberFormatContext context);
}
public readonly record struct FormattedValue(string Text, NumberFormatColor? Color, bool IsNumber, bool Overflow);
public sealed record NumberFormatContext(
    NumberFormatCulture Culture, DateSystem DateSystem = DateSystem.Excel1900,
    GeneralFormatMode GeneralMode = GeneralFormatMode.Chart);   // Chart (max 10 significant digits) or Cell (11-character rule)
public sealed record NumberFormatCulture                 // no dependency on ICU data
{
    public static NumberFormatCulture Invariant { get; } // en-US conventions
    public static NumberFormatCulture FromCultureInfo(CultureInfo culture);   // opt-in
    public string DecimalSeparator { get; init; } = ".";
    public string GroupSeparator { get; init; } = ",";
    public IReadOnlyList<string> MonthNames { get; init; }
    public IReadOnlyList<string> AbbreviatedMonthNames { get; init; }
    public IReadOnlyList<string> DayNames { get; init; }
    public IReadOnlyList<string> AbbreviatedDayNames { get; init; }
    public string AMDesignator { get; init; } = "AM";
    public string PMDesignator { get; init; } = "PM";
    public string CurrencySymbol { get; init; } = "$";
    public string ShortDatePattern { get; init; } = "m/d/yyyy";   // built-in format 14
}
public static class BuiltInNumberFormats { public static string? GetCode(int id, NumberFormatCulture culture); }
```

`GeneralFormatMode`, `NumberFormatColor`, the further `NumberFormatCulture` members (`LongDatePattern`, `LongTimePattern`, `BuiltInCodes`, `FromLanguageTag`, `FromLcid`) and `DateSerial` are sketched in sections 6.13 and 6.14.

### 3.18 Chart types and traits

`ChartType` lists the 81 presets of section 6.4, `Combination` (series of mixed types; with the presets these are the 82 inventoried values) and `Unknown` (a group configuration that matches no preset). PowerSharp names use `PercentStacked`, not the inventoried `PercentsStacked` spelling. `ChartTypes.GetTraits` returns a `ChartTypeTraits` record for each value and allocates nothing.

```csharp
namespace PowerSharp.Charts;
public static class ChartTypes
{
    public static ChartTypeTraits GetTraits(ChartType type);
    public static IReadOnlyList<ChartType> All { get; }
}
public sealed record ChartTypeTraits(
    ChartType Type, ChartFamily Family, ChartGroupKind GroupKind, bool Is3D, bool IsStacked, bool IsPercentStacked,
    bool IsHorizontal, bool HasAxes, bool UsesCategories, bool UsesXValues, bool UsesYValues, bool UsesBubbleSizes,
    bool UsesSizes, bool SupportsTrendlines, bool SupportsErrorBarsX, bool SupportsErrorBarsY, bool SupportsMarkers,
    bool SupportsDataTable, bool SupportsSecondaryAxis, bool SupportsDataLabelPositions, bool IsExtended,
    int MinSeries, int MaxSeries, IReadOnlyList<DataLabelPosition> AllowedLabelPositions);
public enum ChartFamily { Column, Bar, Line, Pie, Doughnut, Area, Scatter, Stock, Surface, Bubble, Radar, Combination, Treemap, Sunburst, Histogram, Pareto, BoxWhisker, Waterfall, Funnel, RegionMap }
```

### 3.19 Exceptions and options

```csharp
namespace PowerSharp.Charts;
public class ChartException : PowerSharpException { }
public sealed class ChartCombinationException : ChartException
{
    public ChartCombinationRule Rule { get; }
    public ChartType Requested { get; }
    public ChartGroupKind? Conflicting { get; }
}
public enum ChartCombinationRule { Mixed2DAnd3D, AxesNotCombinable, TypeNotCombinable, TooManyAxisGroups, ExtendedNotCombinable }

namespace PowerSharp.Spreadsheet;
public class ChartWorkbookException : PowerSharpException { public string? CellReference { get; } }
public sealed class FormulaCircularReferenceException : ChartWorkbookException { public IReadOnlyList<string> Cycle { get; } }
public sealed class FormulaSyntaxException : ChartWorkbookException { public int Position { get; } }
public sealed class InvalidCellReferenceException : ChartWorkbookException { }
public sealed class UnsupportedCellValueException : ChartWorkbookException { public Type? ValueType { get; } }

public sealed record ChartWorkbookOptions                // LoadOptions.Charts and CreateOptions.Charts
{
    public bool RecoverWorkbookFromCache { get; init; } = true;
    public NumberFormatCulture FormatCulture { get; init; } = NumberFormatCulture.Invariant;
    public CalculationMode Calculation { get; init; } = CalculationMode.OnRefresh;   // Manual, OnRefresh, OnEdit
    public bool RecalculateVolatileFunctions { get; init; } = false;
    public bool ThrowOnCircularReference { get; init; } = true;
    public int MaxCells { get; init; } = 1_000_000;
    public int MaxFormulaLength { get; init; } = 8_192;
    public int MaxEvaluationDepth { get; init; } = 256;
}

namespace PowerSharp.Charts;                           // back in the chart namespace: ChartSaveOptions uses chart types, so it is not in PowerSharp.Spreadsheet (IR-CHM-003)
public sealed record ChartSaveOptions                   // SaveOptions.Charts
{
    public ExtendedChartFallback ExtendedFallback { get; init; } = ExtendedChartFallback.SnapshotWhenChanged;   // Keep, SnapshotWhenChanged, Snapshot, Placeholder
    public bool RefreshStaleCaches { get; init; } = true;
    public bool WriteStyleParts { get; init; } = true;
}
```

### 3.20 Enhancements: summaries, recommendation, binding and specifications

These go beyond the inventoried surface.

- **Accessible chart summary.** `Chart.CreateSummary` returns a deterministic structured summary built without any model call:
  - chart type phrase, title, axis titles and ranges;
  - per-series statistics (count, minimum, maximum, sum, first, last, trend direction) and extreme categories;
  - a data table (rows and columns as formatted text) and an alt-text candidate.

  DeckView, PDF/UA export ([27]) and HTML export ([30]) reuse it, as do agents.
- **Chart type recommendation.** `ChartRecommender.Recommend(ChartDataShape)` ranks chart types from the shape of the data, with reasons (section 6.17). `addChart` accepts the type `auto`.
- **Data binding.** `ChartDataBinding` builds or rebinds chart data from CSV text, JSON (`JsonElement` with optional JSON Pointer), `System.Data.DataTable`, or rows plus a column schema (section 6.18).
- **Chart specification.** `ChartSpec` is a record mirroring the `addChart` operation schema (§12.3). `Chart.ToSpec()` exports a chart's data and main options, and `ChartSpec.Apply(chart)` or `slide.Shapes.AddChart(spec)` creates or updates one. A chart can therefore round-trip through JSON for agents.

```csharp
namespace PowerSharp.Charts;                           // ChartSummary and ChartRecommender use chart types; they are not in PowerSharp.Spreadsheet (IR-CHM-003)

public sealed record ChartSummary(
    string TypePhrase, string? Title, IReadOnlyList<AxisSummary> Axes, IReadOnlyList<SeriesSummary> Series,
    ChartSummaryTable Table, string AltText, bool Truncated);
public sealed record SeriesSummary(string Name, int Count, double? Minimum, double? Maximum, double? Sum,
    string? MinimumCategory, string? MaximumCategory, TrendDirection Trend);
public enum TrendDirection { None, Increasing, Decreasing, Mixed, Flat }
public sealed record ChartSummaryTable(IReadOnlyList<string> Header, IReadOnlyList<IReadOnlyList<string>> Rows);

public static class ChartRecommender
{
    public static IReadOnlyList<ChartRecommendation> Recommend(ChartDataShape shape, ChartRecommendationOptions? options = null);
}
public sealed record ChartRecommendationOptions(IChartReadabilityScorer? Readability = null, Size? TargetBounds = null, int MaxResults = 5);
public interface IChartReadabilityScorer                 // implemented by PowerSharp.Rendering ([17])
{
    double Score(ChartSpec candidate, Size bounds);      // 0..1, higher is more readable
}
public sealed record ChartRecommendation(ChartType Type, double Score, IReadOnlyList<string> Reasons);

public abstract record ChartDataBinding
{
    public static ChartDataBinding FromCsv(string csv, CsvBindingOptions? options = null);
    public static ChartDataBinding FromJson(JsonElement json, JsonBindingOptions? options = null);
    public static ChartDataBinding FromDataTable(System.Data.DataTable table, TableBindingOptions? options = null);
    public static ChartDataBinding FromRows(IReadOnlyList<string> columns, IEnumerable<IReadOnlyList<object?>> rows, RowBindingOptions? options = null);
}
```

### 3.21 Invariants

1. Series indices (`c:idx`) are unique within a chart. Plot order (`c:order`) is a total order. Both survive load and save unchanged unless edited.
2. Each axis's cross axis exists. Each non-pie classic group references existing axes of compatible kinds.
3. A dimension has exactly one source: reference, literal or none. A reference keeps its formula text verbatim until edited.
4. A data point override exists only for an index that has at least one declared property. Clearing its last property removes it.
5. The model never invents formatting. Values not declared in the file stay absent and are resolved by section 6.1.
6. The workbook is loaded only when the data API or a refresh needs it (NFR-ARC-002). Loading a chart reads no workbook bytes.
7. Editing through the data API keeps workbook cells, chart references and caches consistent. Editing the workbook directly marks the affected caches stale until refresh.

## 4. Functional requirements

### 4.1 Chart object and chart space

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-001 | Reading a graphic frame whose graphic data URI is the chart or chartEx URI MUST produce a `ChartFrame` hosting exactly one `Chart`, with `Kind` Classic for `c:` parts and Extended for `cx:` parts. | P0 | M4 | U, R |
| FR-CHM-002 | `Chart.Series` MUST list every plotted series of every group in plot order: ascending `c:order`, ties broken by group file order and then series file order; filtered series MUST be excluded. | P0 | M4 | U |
| FR-CHM-003 | The chart-space options `Date1904`, `EditingLanguage`, `RoundedCorners`, `PlotVisibleOnly`, `DisplayBlanksAs` and `ShowDataLabelsOverMaximum` MUST be exposed with the reader defaults of section 5.14; `EditingLanguage` MUST keep any file token verbatim and validate BCP 47 syntax only on set. | P0 | M4 | U, R |
| FR-CHM-004 | `Style` MUST accept 1–48, with `c14:style` 101–148 mapping to number plus 100; values outside these ranges MUST be preserved verbatim, reported as PS1618, and resolve to effective style 2. | P1 | M4 | U, R |
| FR-CHM-005 | `ColorMapOverride` and `ThemeOverride` MUST use the [08] color map and theme types, and the effective colors of every chart element MUST resolve through the override when one is present. | P0 | M4 | U |
| FR-CHM-006 | `Protection` flags MUST be exposed and round-trip; PowerSharp MUST NOT enforce them on API edits (they describe Office user-interface locks) and MUST report them in DeckView Full. | P2 | M4 | U, R |
| FR-CHM-007 | Pivot chart content (`c:pivotSource`, `c:pivotFmts`, `c14:pivotOptions` and the c15 pivot extensions) MUST be preserved verbatim, and the chart MUST otherwise behave as an ordinary chart over its caches. | P0 | M4 | R |
| FR-CHM-008 | Editing the data of a pivot chart MUST throw `FeatureNotSupportedException` naming the pivot source; formatting edits MAY proceed. | P2 | M4 | U |
| FR-CHM-009 | Print settings (`c:printSettings`) and extension-list content that the model does not interpret MUST be preserved at their anchors. | P0 | M4 | R |
| FR-CHM-010 | `Chart` MUST expose `Traits` for its derived type and `GetEffective()`, an immutable, version-stamped snapshot of effective values (section 6.1). | P0 | M4 | U |

### 4.2 Plot area and chart groups

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-020 | `PlotArea` MUST expose `Layout`, `Format`, `Groups` (file order), `Axes` (file order) and `DataTable`, and `GetAxis(AxisRole)` MUST resolve roles per section 6.5. | P0 | M4 | U |
| FR-CHM-021 | Each of the 16 classic chart-group elements MUST map to its group class and `ChartGroupKind`, and `ExtendedChartGroup` MUST hold the series of a `cx:` plot-area region. | P0 | M4 | U, R |
| FR-CHM-022 | `BarChartGroup` MUST expose `Direction`, `Grouping`, `GapWidth` (0–500), `Overlap` (−100–100, 2D only), `GapDepth` (0–500, 3D only), `Shape` (3D only) and `SeriesLines` (2D stacked only); setters MUST reject out-of-range values with `ArgumentOutOfRangeException`. | P0 | M4 | U |
| FR-CHM-023 | `LineChartGroup` and `AreaChartGroup` MUST expose `Grouping`, `ShowMarkers` (2D line), `DropLines`, `HighLowLines` and `UpDownBars` (2D line) and `GapDepth` (3D). | P0 | M4 | U |
| FR-CHM-024 | `PieChartGroup`, `DoughnutChartGroup` and `OfPieChartGroup` MUST expose `FirstSliceAngle` (0–360), `HoleSize` (1–90), `OfPieType`, `SplitType`, `SplitPosition`, `CustomSplitPoints`, `SecondPieSize` (5–200), `GapWidth` and `SeriesLines`, with the defaults of section 5.4. | P0 | M4 | U |
| FR-CHM-025 | `RadarChartGroup.Style`, `ScatterChartGroup.Style`, the stock group's lines and up/down bars, `SurfaceChartGroup.Wireframe` and `BandFormats`, and the bubble group's `Bubble3D`, `BubbleScale` (0–300), `ShowNegativeBubbles` and `SizeRepresents` MUST be exposed. | P0 | M4 | U |
| FR-CHM-026 | `VaryColors` MUST be tri-state (declared true, declared false, absent), and its effective value MUST follow the defaults table of section 5.14. | P0 | M4 | U |
| FR-CHM-027 | Group-level data labels MUST be exposed and act as the inheritance level below series labels (section 6.1). | P0 | M4 | U |
| FR-CHM-028 | Each classic group with axes MUST reference two axes, or three for 3D bar, line, area and surface groups with a series axis, and the model MUST keep these references consistent when axes, series or groups are added, moved or removed. | P0 | M4 | U |
| FR-CHM-029 | A group's `AxisGroup` MUST be derived from the axis pair it references: the pair referenced by the first group with axes in file order is primary, the other pair secondary (section 6.5). | P0 | M4 | U |
| FR-CHM-030 | Stock groups MUST be accepted with any series count on read, and editing MUST enforce three (high-low-close) or four (open-high-low-close) series in that order, with an optional volume bar group (section 6.5). | P1 | M4 | U |
| FR-CHM-031 | `ChartGroup.Descriptor` MUST identify the kind, grouping, direction and shape combination that corresponds to the inventoried combinable series type groups. | P1 | M4 | U |
| FR-CHM-032 | Groups MUST be created and removed only through series type changes (FR-CHM-234) so that empty groups never persist; removing a group's last series MUST remove the group and any axes no other group uses. | P0 | M4 | U |

### 4.3 Series

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-040 | `ChartSeries` MUST expose `Index` (`c:idx`), `Order` (`c:order`), `Name`, `Group`, `Type`, `Format`, `PointCount` and the dimensions of section 3.5. | P0 | M4 | U |
| FR-CHM-041 | The reader MUST repair duplicate series indices by renumbering later duplicates to the lowest unused index and reporting PS1603, and MUST NOT change `Order`. | P0 | M4 | R |
| FR-CHM-042 | Kind-specific series properties (`Marker`, `Smooth`, `InvertIfNegative`, `InvertedFillColor`, `Explosion`, `Shape`, `Bubble3D`, `PictureOptions`) MUST be settable only on series whose group kind supports them per `ChartTypeTraits`; other setters MUST throw `InvalidOperationException` naming the group kind. | P0 | M4 | U |
| FR-CHM-043 | Series names MUST support a reference with cache, a literal (`c:v`) or no name, and the effective name of an unnamed series MUST be "SeriesN" with N = `Index` + 1 (observed: "Series1", without a space). | P0 | M4 | U |
| FR-CHM-044 | `c16:uniqueId` MUST be preserved, and new series MUST get a deterministic GUID derived from the chart part name and the series index (constraint C8). | P1 | M4 | U, R |
| FR-CHM-045 | Filtered series (the c15 filtered-series extensions) MUST be modeled with `IsFiltered` true, excluded from plotting, legends and summaries, preserved on write, and restorable through `ChartSeries.SetFiltered(false)`. | P2 | M4 | U, R |
| FR-CHM-046 | `AddSeries`, `InsertSeries`, `RemoveSeries` and `MoveSeries` MUST keep `Index` unique and `Order` contiguous, re-index legend-entry overrides (section 6.6) and keep workbook columns consistent (section 6.8). | P0 | M4 | U |
| FR-CHM-047 | `SetType` and `SetAxisGroup` on a series MUST move it into a group of the target kind and axis group, creating the group and axes when needed, subject to section 6.5. | P0 | M4 | U |
| FR-CHM-048 | `GetAutomaticColor` MUST return the automatic fill color (line color for line-only kinds) of section 6.2 as an unresolved `ColorSpec` that resolves to sRGB through the theme and color map. | P1 | M4 | U |
| FR-CHM-049 | Removing a series MUST remove its point formats, data labels, trendlines and error bars, and MUST NOT clear workbook cells unless `clearCells` is true. | P0 | M4 | U |

### 4.4 Data dimensions and caches

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-060 | Each dimension MUST be a `ChartValues` with `Source` Reference, NumberLiterals, StringLiterals or None, and a reference's formula text MUST be kept verbatim (sheet quoting, absolute markers, multiple areas, defined names, external references). | P0 | M4 | U, R |
| FR-CHM-061 | Caches MUST expose `ptCount` and sparse points by `idx`; missing points MUST read as Blank, and points with `idx` at or above `ptCount` MUST be ignored with PS1605. | P0 | M4 | U |
| FR-CHM-062 | When a cache contains duplicate point indices, the first occurrence MUST win and PS1605 MUST be reported. | P1 | M4 | U |
| FR-CHM-063 | Number-cache values MUST parse as invariant `xsd:double`; unparseable values MUST become Blank with PS1606, except error tokens such as `#N/A`, which MUST be kept as `ChartValueKind.Error` with the token (section 6.15). | P0 | M4 | U |
| FR-CHM-064 | The cache `formatCode` and per-point `formatCode` attributes MUST be exposed and used as the source format of number formats linked to source. | P0 | M4 | U |
| FR-CHM-065 | `IsCacheStale` MUST become true when a referenced workbook cell changes after the last refresh, and false after `Refresh`. | P0 | M4 | U |
| FR-CHM-066 | `SetReference` MUST validate the formula (`FormulaSyntaxException`), resolve the cells and refresh the cache; `SetLiterals` MUST remove the formula and store literals. | P0 | M4 | U |
| FR-CHM-067 | Literal dimensions MUST round-trip as `c:numLit` or `c:strLit` with `formatCode`, `ptCount` and points. | P0 | M4 | R |
| FR-CHM-068 | Enumerating a dimension MUST yield exactly `PointCount` values in index order through a struct enumerator that does not allocate per value. | P1 | M4 | B |

### 4.5 Categories

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-080 | Multi-level categories MUST expose `LevelCount`, the labels of each level (level 0 is the first `c:lvl`, the leaf level) and group spans computed from sparse group labels. | P0 | M4 | U, R |
| FR-CHM-081 | `ChartData.Categories` MUST be the categories of the first plotted series that has categories, and `SecondaryCategories` those of the first series on the secondary axis group (section 6.8). | P0 | M4 | U |
| FR-CHM-082 | Setting categories MUST update every series of the axis group that shares the category reference, writing workbook cells (or literals) and caches. | P0 | M4 | U |
| FR-CHM-083 | Setting multi-level categories MUST write outer levels in the columns left of the leaf column (rows above it when `PlotBy` is Rows) and a `c:multiLvlStrRef` spanning them. | P1 | M4 | U |
| FR-CHM-084 | Date categories MUST be stored as serial numbers with a date format code, and `SetCategoryKindAutomatically` MUST select a date axis when every non-blank category is a number with a date format (section 6.8). | P1 | M4 | U |
| FR-CHM-085 | `ChartCategories.Insert` and `RemoveAt` MUST shift the category row in every series' dimensions consistently (cells, references and caches). | P1 | M4 | U |

### 4.6 Data points

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-090 | `ChartSeries.Points` MUST expose one `ChartDataPoint` view per index from 0 to `PointCount` − 1, with `Value`, `Category`, `BubbleSize`, `Size` and custom error amounts read from the dimensions. | P0 | M4 | U |
| FR-CHM-091 | `DataPointFormat` MUST hold sparse overrides (`Format`, `Marker`, `Explosion`, `InvertIfNegative`, `Bubble3D`, `PictureOptions`); null properties MUST inherit from the series (section 6.1). | P0 | M4 | U |
| FR-CHM-092 | `ClearPointFormat` MUST remove an override, and an override whose properties are all absent MUST NOT be written. | P0 | M4 | U, R |
| FR-CHM-093 | `IsSubtotal` MUST be settable only on waterfall series and MUST map to `cx:subtotals`. | P1 | M4 | U |
| FR-CHM-094 | Hierarchical points (treemap and sunburst) MUST expose the format and label of each ancestor level (`HierarchyLevelFormat`), mapped per section 5.11. | P2 | M4 | U |
| FR-CHM-095 | `ChartDataPoint.GetAutomaticColor` MUST return the point's automatic color, honouring the effective `VaryColors` (section 6.2). | P1 | M4 | U |

### 4.7 Axes

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-100 | `ChartAxis` MUST expose `Id`, `Kind`, `Role`, `CrossAxis` and every property of section 3.8, with null meaning automatic for scaling bounds, units and skips. | P0 | M4 | U |
| FR-CHM-101 | Axis IDs MUST be unique within a chart, and the reader MUST repair dangling `c:crossAx` and group axis references (PS1604) by pairing with the first compatible axis or creating a deleted axis. | P0 | M4 | R |
| FR-CHM-102 | `Scaling` MUST validate `LogBase` (2–1000) and require `Minimum` below `Maximum` when both are set; invalid file values MUST be ignored for effective values and reported as PS1602. | P0 | M4 | U |
| FR-CHM-103 | `Crosses` and `CrossesAt` MUST be mutually exclusive: setting `CrossesAt` sets `Crosses` to Value, and setting `Crosses` to anything else clears `CrossesAt`. | P0 | M4 | U |
| FR-CHM-104 | `MajorUnit` and `MinorUnit` MUST be greater than zero when set, and date axes MUST pair them with `MajorTimeUnit` and `MinorTimeUnit`. | P0 | M4 | U |
| FR-CHM-105 | `DisplayUnits` MUST support the built-in units from hundreds to trillions, custom divisors greater than zero, and an optional label with layout and text formatting. | P1 | M4 | U |
| FR-CHM-106 | The category-axis properties `AutoCategoryKind`, `LabelAlignment`, `LabelOffset` (0–1000), `TickLabelSkip`, `TickMarkSkip` (at least 1, or automatic) and `NoMultiLevelLabels` MUST be exposed. | P0 | M4 | U |
| FR-CHM-107 | Date axes MUST expose `BaseTimeUnit`, `MajorTimeUnit` and `MinorTimeUnit`, and `SetCategoryKind` MUST convert `c:catAx` to `c:dateAx` and back, preserving the properties they share. | P1 | M4 | U |
| FR-CHM-108 | `TickLabelRotation` MUST map to the axis `txPr` body rotation within −90 to 90 degrees; file values outside the range MUST clamp with PS1602. | P1 | M4 | U |
| FR-CHM-109 | Major and minor gridlines MUST be present or absent per axis with their line formats, and `SetGridlines` MUST create gridlines formatted from the active style (section 6.2). | P0 | M4 | U |
| FR-CHM-110 | Axis titles MUST support rich text and references in the same way as chart titles (FR-CHM-120). | P0 | M4 | U |
| FR-CHM-111 | Moving a series to the secondary axis group MUST create a secondary value axis on the opposite side, crossing at the maximum, and a deleted secondary category axis, when none exist (section 6.5). New charts declare `none` for major and minor tick marks; new secondary axes take the tick marks of the primary value axis; an absent element still means `cross`. | P0 | M4 | U |
| FR-CHM-112 | Extended-chart axes (`cx:axis`) MUST expose `IsHidden`, `CategoryGapWidth`, value scaling bounds and units, gridlines, tick marks, tick labels, number format, title and formats. | P1 | M4 | U |

### 4.8 Titles, legend and manual layout

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-120 | Chart title text MUST be rich text (a [11] text body), a reference with cache, or automatic. | P0 | M4 | U |
| FR-CHM-121 | `GetEffectiveText` MUST implement section 6.7 for chart titles and return the declared text for axis titles. | P0 | M4 | U |
| FR-CHM-122 | `RemoveTitle` MUST set `AutoTitleDeleted` to true so that single-series charts do not show an automatic title. | P0 | M4 | U |
| FR-CHM-123 | `Legend` MUST expose `Position` (default Right), `Overlay`, `Layout`, formats and entry overrides (index, deleted flag, text format). | P0 | M4 | U |
| FR-CHM-124 | `Legend.GetEntries` MUST return the effective legend items in order per section 6.6, including deleted entries flagged as such. | P0 | M4 | U |
| FR-CHM-125 | `ManualLayout` MUST support x, y, width and height in Edge or Factor mode with layout target Inner or Outer, and Inner MUST be rejected for elements other than the plot area. | P0 | M4 | U |
| FR-CHM-126 | Manual layouts MUST be available on the chart title, axis titles, legend, plot area, display-unit labels, trendline labels and individual data labels. | P0 | M4 | U |
| FR-CHM-127 | Setting a manual layout MUST NOT change other elements, and resetting it MUST remove `c:layout` so the element is placed automatically. | P0 | M4 | U |
| FR-CHM-128 | Data-label manual layouts MUST follow `c:dLbl/c:layout` semantics (factor-mode offsets relative to the default position), plus the c15 label-size extension when present. | P1 | M4 | U |

### 4.9 Data labels

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-140 | Data labels MUST exist at group, series and point level, with nullable settings inheriting point → series → group → defaults (section 6.1). | P0 | M4 | U |
| FR-CHM-141 | `ShowLegendKey`, `ShowValue`, `ShowCategoryName`, `ShowSeriesName`, `ShowPercentage`, `ShowBubbleSize`, `Separator`, `Position`, `NumberFormat`, `Format` and `TextFormat` MUST be exposed at every level. | P0 | M4 | U |
| FR-CHM-142 | `c:delete` MUST be honoured: a deleted series level hides every label of the series except points with their own non-deleted `c:dLbl`, and a deleted point label hides only that label. | P0 | M4 | U |
| FR-CHM-143 | Label positions MUST be validated against the allowed positions of the group kind (`ChartTypeTraits.AllowedLabelPositions`, section 6.4); file values outside that set MUST be preserved, ignored for effective values and reported as PS1617. | P0 | M4 | U |
| FR-CHM-144 | Leader lines MUST be exposed for pie-family labels (`c:showLeaderLines`, `c:leaderLines`) and for other kinds through the c15 extension. | P1 | M4 | U |
| FR-CHM-145 | Value-from-cells labels MUST expose `ShowValueFromCells` and the series' `ValueFromCellsRange` (formula and cache). | P1 | M4 | U |
| FR-CHM-146 | Rich-text label overrides MUST support field runs for value, series name, category name, percentage, bubble size, cell range and cell reference, and the effective text MUST substitute the field values. | P1 | M4 | U |
| FR-CHM-147 | `CalloutShape` MUST expose the c15 label-shape geometry (a preset geometry of [09]) of callout labels. | P2 | M4 | U |
| FR-CHM-148 | `DataLabel.GetText` MUST return the effective label text without rendering: the fields cell range, series name, category name, value, percentage and bubble size, in that order, joined by the effective separator and formatted with the effective number format (section 6.13). | P0 | M4 | U |
| FR-CHM-149 | Percentages MUST be the point value, with its sign, divided by the sum of the absolute plotted values of the series in pie-family charts (observed behaviour, verified by TR-CHM-007), formatted with `0%` unless a number format is set. | P1 | M4 | U |
| FR-CHM-150 | `CountVisibleLabels` MUST count labels that are effectively shown: not deleted, with at least one field enabled, and on a point that has a value. | P2 | M4 | U |

### 4.10 Trendlines, error bars, up/down bars and lines

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-160 | `Trendline` MUST expose `Name` (automatic name per section 6.6 when null), `Type`, `Order` (2–6), `Period` (2–255), `Forward` and `Backward` (at least 0), `Intercept`, `DisplayEquation`, `DisplayRSquared`, `Label` and `Format`. | P0 | M4 | U |
| FR-CHM-161 | Trendlines MUST be allowed only on series whose traits support them; a series MUST accept several trendlines, each with its own legend entry. | P0 | M4 | U |
| FR-CHM-162 | `ErrorBars` MUST expose `Direction`, `Type`, `ValueType`, `Value`, `NoEndCap`, custom `Plus` and `Minus` dimensions and `Format`; scatter and bubble series MUST accept one X and one Y error bar, and other kinds one error bar in the value direction. | P0 | M4 | U |
| FR-CHM-163 | Custom error values MUST support a reference or literals per dimension (the inventoried data source types for custom error values) and per-point access. | P1 | M4 | U |
| FR-CHM-164 | Up/down bars on 2D line and stock groups MUST expose `GapWidth` (0–500, default 150) and the up and down formats. | P0 | M4 | U |
| FR-CHM-165 | Drop lines, high-low lines and series lines MUST be exposed where the schema allows them, with their formats, and MUST be removable. | P0 | M4 | U |
| FR-CHM-166 | Error-bar setters MUST reject negative values for Fixed, Percentage, StandardDeviation and StandardError, and a moving-average period larger than the plotted point count MUST be preserved (chapter 17 then draws no line). | P1 | M4 | U |

### 4.11 Markers, 3D view, walls, floor, data table and picture options

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-180 | `Marker` MUST expose `Symbol` (the 12 symbols, including Auto and Picture), `Size` (2–72) and `Format`; picture markers MUST use a picture fill of [10]. | P0 | M4 | U |
| FR-CHM-181 | Series without explicit markers in a 2D line group MUST take the group-level `ShowMarkers` as their default (section 6.1). | P0 | M4 | U |
| FR-CHM-182 | `View3D` MUST expose `RotationX` (−90–90), `RotationY` (0–360), `HeightPercent` (5–500, null for automatic height), `DepthPercent` (20–2000), `RightAngleAxes` and `Perspective` (0–240), clamping out-of-range file values with PS1602. | P0 | M4 | U |
| FR-CHM-183 | Floor, side wall and back wall MUST expose `Thickness`, `Format` and `PictureOptions`; on charts without a 3D group they MUST be kept but have no effect. | P1 | M4 | U |
| FR-CHM-184 | `ChartDataTable` MUST expose its border flags, legend keys, `Format` and `TextFormat`, and `ShowDataTable` MUST throw `InvalidOperationException` for chart types whose traits do not support data tables. | P1 | M4 | U |
| FR-CHM-185 | `PictureOptions` MUST expose `ApplyToFront`, `ApplyToSides`, `ApplyToEnd`, `Format` (Stretch, Stack, StackScale) and `StackUnit` (greater than zero) for bar, area and bubble series and points, walls and floor. | P1 | M4 | U |

### 4.12 Formatting and text

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-190 | `ChartElementFormat` MUST distinguish absent (automatic) from declared fill, line, effects and 3D properties, using the [10] types. | P0 | M4 | U |
| FR-CHM-191 | `ChartTextFormat` MUST expose body, paragraph and default run properties with the [11] types, covering the inventoried chart text block, paragraph and portion formats. | P0 | M4 | U |
| FR-CHM-192 | Rich text bodies (`c:rich`) MUST be full [11] text bodies with multiple paragraphs, runs, fields and line breaks. | P0 | M4 | U |
| FR-CHM-193 | `CopyFrom` and `CopyTo` MUST transfer the first paragraph's properties and the default run properties between a chart text format and a [11] text body. | P2 | M4 | U |
| FR-CHM-194 | Effective format queries MUST return immutable resolved values together with their source level (Declared, Inherited, Automatic, Theme, Default) per section 6.1, through the explain API of [01] §6.3. | P0 | M4 | U |
| FR-CHM-195 | Chart-wide text changes MUST set the chart-space `txPr` defaults, and MAY clear element-level overrides of the changed properties when the caller requests it. | P1 | M4 | U |
| FR-CHM-196 | Effective text properties MUST follow section 6.3, including the theme fonts (`+mn-lt`, `+mn-ea`, `+mn-cs`, `+mj-lt`, `+mj-ea`, `+mj-cs`) and the chart's editing language. | P0 | M4 | U |

### 4.13 Styles and color styles

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-200 | `cs:chartStyle` and `cs:colorStyle` parts MUST be modeled (entries per `ChartStyleElement`; method, colors and variations) and round-trip. | P1 | M4 | U, R |
| FR-CHM-201 | Style parts MUST NOT change the effective values of elements whose formatting is absent (section 6.1, observed behaviour verified by TR-CHM-008); they MUST drive the formatting operations that apply a style. | P1 | M4 | U |
| FR-CHM-202 | Applying a numbered style (1–48) MUST rewrite explicit formatting deterministically from team-authored style definitions, replacing automatic and style-derived formatting, and MUST keep user overrides when `keepOverrides` is set. | P1 | M4 | U |
| FR-CHM-203 | New charts MUST be written with explicit formatting from the team-authored PowerSharp default style, and with team-authored `cs:` parts when `ChartSaveOptions.WriteStyleParts` is true. | P1 | M4 | U, R |
| FR-CHM-204 | Color palettes (`ChartPalettes.Names`: `Colorful`, `Monochrome1` to `Monochrome6`, `Grayscale`, `Accessible1`, `Accessible2`; colorful and monochromatic variants) MUST be selectable and MUST recolor series and points by the rules of section 6.2. | P1 | M4 | U |
| FR-CHM-205 | Enhancement: PowerSharp MUST ship team-authored accessible palettes whose adjacent series colors stay at least CIEDE2000 distance 10 apart under protanopia, deuteranopia and tritanopia simulation, selectable like any other palette. | P2 | M4 | U |

### 4.14 Extended charts

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-210 | Extended charts MUST be read and written from `cx:` parts with their data blocks, series, axes, legend, title, formats and text (section 5.11). | P0 | M4 | U, R |
| FR-CHM-211 | Data blocks MUST map dimensions to series through `cx:dataId`: numeric dimensions val, x, y, size and colorVal, and string dimensions cat, colorStr and entityId, each with its formula (`cx:f`, `dir`) and levels. | P0 | M4 | U |
| FR-CHM-212 | Hierarchical string dimensions MUST expose their levels (the first level being the leaf) as the categories of treemap and sunburst series. | P0 | M4 | U |
| FR-CHM-213 | Series layout IDs (clusteredColumn, paretoLine, boxWhisker, funnel, regionMap, sunburst, treemap, waterfall) MUST map to `ExtendedSeriesLayout` and the settings classes of section 3.14; unknown layout IDs MUST be preserved verbatim and reported as PS1616. | P0 | M4 | U |
| FR-CHM-214 | `HistogramBinning` MUST cover automatic binning, by-category aggregation, bin width, bin count, interval closure, and underflow and overflow limits (none, automatic, value), covering the inventoried axis aggregation, bin and overflow properties. | P0 | M4 | U |
| FR-CHM-215 | `BoxWhiskerSettings` MUST cover the quartile method, mean line, mean markers, inner points and outliers. | P0 | M4 | U |
| FR-CHM-216 | `TreemapSettings.ParentLabelLayout` and `WaterfallSettings` (subtotal indices, connector lines) MUST be exposed. | P0 | M4 | U |
| FR-CHM-217 | Pareto charts MUST be modeled as one logical chart made of a clustered-column series and its pareto-line series (`ownerIdx`), exposed through `ParetoSettings`. | P1 | M4 | U |
| FR-CHM-218 | Region maps MUST expose projection, region labels, mapping area, culture and attribution, and MUST preserve the cached geography (provider and bytes) verbatim; PowerSharp MUST NOT geocode or fetch geography. | P1 | M4 | U, R |
| FR-CHM-219 | Extended data labels (position, number format, visibility of series name, category name and value, separator, per-point labels and hidden labels) MUST be exposed through `DataLabelSettings`. | P1 | M4 | U |
| FR-CHM-220 | Extended charts MUST reject trendlines, error bars, combination with other groups and secondary axes, with `ChartCombinationException` (ExtendedNotCombinable) or `InvalidOperationException`. | P0 | M4 | U |
| FR-CHM-221 | The data API (sections 3.6 and 3.15) MUST edit extended-chart data with the same methods as classic charts, updating the `cx:` data blocks, workbook cells and caches. | P0 | M4 | U |

### 4.15 Chart creation and type changes

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-230 | Shape collections MUST provide `AddChart(ChartType, bounds, data)`, which creates a `ChartFrame` with an embedded workbook, explicit default formatting and, when no data is given, team-authored sample data (section 6.8). | P0 | M4 | U, R |
| FR-CHM-231 | `AddChart` MUST accept every `ChartType` preset except Combination and Unknown, creating the groups, axes, series features and options of section 6.4. | P0 | M4 | U |
| FR-CHM-232 | `Chart.SetType` MUST convert every series to the target preset, preserving data, names and the explicit series and point fills the target supports, and MUST report dropped properties in `ChartTypeChangeResult`. | P0 | M4 | U |
| FR-CHM-233 | Converting between classic and extended kinds MUST rewrite the chart part kind, preserve data and names, and apply the target's default formatting. | P2 | M4 | U |
| FR-CHM-234 | `ChartSeries.SetType` MUST build combination charts by moving the series into an existing or new group of the target kind, enforcing section 6.5. | P0 | M4 | U |
| FR-CHM-235 | `Chart.Type` and `ChartSeries.Type` MUST be derived from groups and series features with the table of section 6.4; mixed series types MUST yield Combination, and configurations matching no preset MUST yield Unknown. | P0 | M4 | U |
| FR-CHM-236 | Charts created for every preset MUST pass schema validation and open in PowerPoint without repair (TR-CHM-002, TR-CHM-003). | P0 | M4 | C, M |
| FR-CHM-237 | New charts MUST get the default title, legend and axis settings of section 6.8 (automatic title, legend at the bottom, and value-axis gridlines for axis-based kinds). | P1 | M4 | U |

### 4.16 Combination rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-240 | Editing operations MUST enforce combination rules R1–R7 of section 6.5 and throw `ChartCombinationException` carrying the rule, the requested type and the conflicting group kind. | P0 | M4 | U |
| FR-CHM-241 | A 3D group MUST be the only group in its plot area (rule R1, Mixed2DAnd3D; the inventoried exception for combining 2D and 3D charts). | P0 | M4 | U |
| FR-CHM-242 | Groups whose axis compositions cannot share or split axis groups (pie family with axis-based groups, bubble, surface, radar with non-radar) MUST be rejected with AxesNotCombinable (the inventoried exception for non-combinable axes compositions). | P0 | M4 | U |
| FR-CHM-243 | A plot area MUST have at most two axis groups, each holding at most one group of each kind (TooManyAxisGroups). | P0 | M4 | U |
| FR-CHM-244 | Stock groups MUST combine only with one bar group used for volume: the bar group on the primary axis group and the stock group on the secondary. | P1 | M4 | U |
| FR-CHM-245 | Files that violate the editing rules MUST load and round-trip unchanged ([17] renders them), and the only report MUST be an informational note in DeckView Full. | P0 | M4 | R |
| FR-CHM-246 | `ChartTypes.CanCombine(existing, requested, axisGroup)` MUST evaluate the rules without changing any chart, for agents and user interfaces. | P1 | M4 | U |

### 4.17 Chart data API

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-250 | The data API MUST create and edit categories, series names and values in the embedded workbook while keeping references and caches consistent (section 6.8). | P0 | M4 | U |
| FR-CHM-251 | `AddSeries` MUST write the series name and values in the next column (or row) after the data range, extend the data range and table part, assign the next unused series index and the next order, and apply automatic formatting. | P0 | M4 | U |
| FR-CHM-252 | `SetValues` MUST accept null for blanks, grow or shrink the series' range to the given length, and update the caches; lengths different from the category count MUST be allowed. | P0 | M4 | U |
| FR-CHM-253 | Scatter and bubble series MUST provide `SetXValues`, `SetYValues` and `SetBubbleSizes`, and extended series `SetSizes`, `SetColorValues` and `SetEntityIds`. | P0 | M4 | U |
| FR-CHM-254 | Appending a single point MUST be supported for every series kind (category value; x and y; x, y and size; hierarchical size), covering the inventoried per-kind add-data-point methods. | P1 | M4 | U |
| FR-CHM-255 | Dimensions stored as literals MUST be edited as literals, and PowerSharp MUST NOT create a workbook for a literal-only chart unless the caller requests one with `ChartData.CreateWorkbookFromCaches()`; reference dimensions without a usable workbook MUST follow the recovery rule of section 6.9. | P1 | M4 | U |
| FR-CHM-256 | `SetDataRange` MUST rebind series names, categories and values from a rectangular range with `PlotBy` Columns (series in columns) or Rows. `GetDataRange` MUST return the minimal rectangle covering every series reference when such a rectangle exists, and null otherwise. | P1 | M4 | U |
| FR-CHM-257 | `SwitchRowColumn` MUST implement section 6.10. | P1 | M4 | U |
| FR-CHM-258 | Workbook cells MUST be reachable through `ChartData.GetWorkbook()` with A1 and zero-based row and column addressing, covering the inventoried chart data workbook, worksheet, worksheet collection and cell types. | P0 | M4 | U |
| FR-CHM-259 | Data edits MUST increment `Presentation.Version`, invalidate effective-value caches and mark the chart's DeckView nodes as changed. | P0 | M4 | U |
| FR-CHM-260 | Typed data edits MUST run on the shared operations-engine path (FR-ARC-090), so that `setChartData` and the typed API behave identically. | P0 | M4 | U |
| FR-CHM-261 | Each data-edit call MUST be atomic: a failure such as `FormulaSyntaxException` MUST leave the workbook, references and caches unchanged. | P0 | M4 | U |
| FR-CHM-262 | `ClearData` MUST remove all series values and categories while keeping series formatting, so a chart can serve as a template. | P2 | M4 | U |

### 4.18 Workbook package reader and writer

The chart workbook (`PowerSharp.Spreadsheet`) reads and writes the SpreadsheetML subset of section 5.13. The workbook view of [31](31-import.md) uses the same reader and the same writer.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-270 | `ChartData.GetWorkbook` MUST load the workbook from the blob store ([01](01-architecture.md) §6.5) on its first call only. It MUST set `WorkbookFormat` from the workbook part's content type (Xlsx, Xlsm, Xltx, Xltm, Xlsb), or from a compound file holding a `Workbook` or `Book` stream (LegacyBiff). A compound file whose `Package` stream wraps an OOXML workbook MUST be read through that stream. The reader MUST read Transitional and Strict packages through the namespace normalization of [06](06-packaging.md), and MUST parse a worksheet only when its cells are first accessed. It MUST enforce `ChartWorkbookOptions.MaxCells` and the package limits of section 8, throwing `ResourceLimitExceededException` when one is exceeded. The same reader MUST accept a standalone package stream for the workbook view of [31](31-import.md). | P0 | M4 | U, F |
| FR-CHM-271 | The reader MUST map `x:sheets/x:sheet` in workbook order to `Worksheets`, keeping each name and visibility state and including hidden worksheets. It MUST map `x:workbookPr@date1904` to `DateSystem`. It MUST map `x:definedNames/x:definedName` to `DefinedNames` with the name, formula text, hidden flag and sheet scope. `localSheetId` indexes all sheets, so it MUST be translated to the worksheet index. Built-in `_xlnm.` names MUST keep their prefix. Chart sheets, dialog sheets and macro sheets MUST be preserved as parts and MUST NOT appear in `Worksheets`. `x:calcPr@iterate="1"` MUST be reported once with `PS1623`, because iterative calculation is not performed (section 6.12). | P0 | M4 | U |
| FR-CHM-272 | Cell values MUST be typed by `c@t` as the value table of section 5.13 states: number (`n` or absent), shared string (`s`), formula text result (`str`), inline string (`inlineStr`), boolean (`b`), error (`e`), and ISO 8601 date (`d`, converted to a serial by section 6.14). An error literal other than the ten `CellError` values MUST load as `CellError.Value`, with the literal kept in `CellValue.Text` and written back unchanged. A row or cell without `@r` MUST take the position after the previous one. Rich text MUST expose its concatenated run text while the runs are preserved. `_xHHHH_` escapes MUST be decoded. A value that contradicts its type MUST load as an empty cell and be reported once per worksheet with `PS1607`; examples are `t="b"` with a `v` other than 0 or 1, and a shared-string index out of range. | P0 | M4 | U, F |
| FR-CHM-273 | Formula cells MUST load with their formula text, `ca` flag and cached value. This covers normal formulas; shared formulas (the anchor holds `ref` and the text, and each member is expanded by shifting the anchor's relative references); legacy array formulas (`t="array"` with `ref`); and dynamic-array anchors (`c@cm` pointing at dynamic-array cell metadata, section 5.13). Formula text MUST be parsed only when evaluation or reference rewriting needs it. Text that does not parse MUST keep its cached value and original text, MUST be treated as an unsupported formula (section 6.11), and MUST be reported with `PS1620` naming the cell. What-if data-table formulas (`t="dataTable"`) MUST be preserved and treated as constants that hold their cached values. | P0 | M4 | U |
| FR-CHM-274 | Each cell's `NumberFormatCode` and `BuiltInNumberFormatId` MUST resolve from its `s` index through `x:cellXfs/x:xf@numFmtId`, either to an `x:numFmt` of the styles part or to the built-in table of section 6.13. This holds whatever `applyNumberFormat` says (observed Excel behaviour, verified by a TR row in section 10). A cell without `s` MUST use its row's style when the row has `customFormat="1"`, otherwise its column's `style`, otherwise `xf` 0. An ID that resolves to nothing, or a code that does not parse, MUST format as `General` with `PS1614`, and the code MUST be kept. `row@hidden` and `col@hidden` MUST drive `IsRowHidden`, `IsColumnHidden` and `Cell.IsHidden`. Table parts MUST load into `Worksheet.Tables` with name, display name, range, header and totals row counts, and column names. | P0 | M4 | U |
| FR-CHM-275 | `ChartWorkbook.GetCell(string)` MUST accept an A1 cell reference with optional `$` markers, or a defined name that refers to one cell. A worksheet prefix is optional: unquoted, or quoted with `'` and doubled apostrophes, matched case-insensitively with ordinal case folding. Without a prefix, the reference MUST address the first worksheet. `GetCells(range, skipHidden)` MUST also accept ranges, whole rows and columns (clipped to `UsedRange`), defined names and parenthesized unions. It MUST return cells in area order, row-major within each area, and MUST omit hidden rows and columns when `skipHidden` is true. Malformed text, an unknown sheet or name, or an address outside A1:XFD1048576 MUST throw `InvalidCellReferenceException` with the text in `CellReference`. Integer indices outside the grid MUST throw `ArgumentOutOfRangeException`. A `Cell` MUST be a handle to an address that allocates storage only when a value, formula or format is set. | P0 | M4 | U |
| FR-CHM-276 | `Cell.SetValue` MUST store `double`, `int`, `long` and `decimal` values as binary64 numbers, strings as text (null empties the cell), and booleans as booleans. `DateTime` and `DateOnly` values MUST be stored as serials of the workbook date system (section 6.14), using their clock components without time-zone conversion. When the cell's format is `General`, it MUST also set built-in format 14 (date) or 22 (date and time), as Excel does on entry (observed Excel behaviour, verified by a TR row in section 10). Setting a value MUST remove the cell's formula. The following MUST throw `UnsupportedCellValueException` with `ValueType` set, leaving the cell unchanged: NaN, infinities, strings longer than 32,767 UTF-16 code units, dates outside the date system, and other CLR types. `SetNumberFormat` MUST store a code verbatim, and MUST reject a code that does not parse with `ArgumentException`, so that the writer never emits an invalid code. | P0 | M4 | U |
| FR-CHM-277 | `AddWorksheet` MUST append a worksheet whose name has 1 to 31 characters, contains none of `:` `\` `/` `?` `*` `[` `]`, neither starts nor ends with an apostrophe, and is unique under ordinal case-insensitive comparison; otherwise it MUST throw `ArgumentException`. Setting `Worksheet.Name` MUST apply the same rules. It MUST also rewrite sheet-qualified references in cell formulas, in defined names and in the owning chart's references (`c:f`, `cx:f`). `AddDefinedName` and `RemoveDefinedName` MUST maintain workbook-scoped and sheet-scoped names under the name rules of section 6.11. `Clear(worksheetIndex)` MUST remove every cell value, formula and format of the worksheet while keeping the worksheet and its tables, and MUST mark the caches of chart references into the worksheet stale. | P0 | M4 | U |
| FR-CHM-278 | `Worksheet.InsertRows`, `DeleteRows`, `InsertColumns` and `DeleteColumns`, which the data API of section 6.8 uses, MUST shift cells, row and column properties and hidden flags. They MUST adjust every reference to the shifted area as Excel does. This covers cell formulas (shared-formula groups are expanded first), defined names, table ranges, merged ranges, conditional-formatting and data-validation ranges, hyperlinks, and the owning chart's references. References and ranges move with their cells. A range that loses rows or columns at an edge shrinks. A reference to a cell that no longer exists becomes `#REF!`. | P0 | M4 | U |
| FR-CHM-279 | Creating a chart with an embedded workbook (section 4.15) MUST write a new workbook from the team-authored minimal template of section 5.13, containing: one worksheet `Sheet1` holding the chart data at `A1` in the layout of section 6.8; a table part `Table1` covering the data range, as PowerPoint's default chart workbook has (observed PowerPoint behaviour, verified by a TR row in section 10); a styles part that holds only the number formats in use; and a shared-string part. Every chart reference MUST then address those cells, and every cache MUST equal the cell values. | P0 | M4 | U, R |
| FR-CHM-280 | Saving an edited workbook MUST rewrite only the parts whose content changed. These are: the workbook part when sheets, names or calculation properties changed; the edited worksheets; and the shared strings, styles, tables and sheet metadata when they changed. Every other part MUST be copied byte for byte with its relationships. Unknown elements and attributes of rewritten parts MUST be re-emitted at their anchors ([01](01-architecture.md) §6.4). The calculation chain MUST be dropped (section 5.13), so that Excel rebuilds it. | P0 | M4 | R |
| FR-CHM-281 | A workbook MUST be written as its original bytes, keeping its blob identity so that the embedded part is copied verbatim ([01](01-architecture.md) FR-ARC-050), when it was never loaded or was loaded and not modified. Not modified means: no change to any value, formula, format, name, sheet or structure, and no cached value changed by recalculation. | P0 | M4 | R |
| FR-CHM-282 | Workbook output MUST be deterministic: identical models and options MUST produce byte-identical packages. Part order and relationship IDs MUST follow section 5.13. ZIP entry order, timestamps and compression MUST come from the package writer of [06](06-packaging.md). New shared strings MUST be added in order of first use. Style and number-format indices MUST be kept for existing entries and assigned in order of first use for new ones. Numbers MUST be written in the shortest round-trip invariant form. Output MUST NOT depend on the clock, the host culture or randomness. | P0 | M4 | U, R |
| FR-CHM-283 | When a data-API edit grows or shrinks the data range that a table part covers (section 6.8), the writer MUST resize the table to the new range. This updates `ref`, `autoFilter@ref` and the column list (names come from the header cells), keeps at least one data row, and never overlaps another table. The writer MUST report the old and new ranges with `PS1622`. Tables that the edit does not touch MUST NOT change. | P0 | M4 | U |
| FR-CHM-284 | Every written workbook MUST validate against the ECMA-376-1:2016 Transitional SpreadsheetML schemas plus the [MS-XLSX] extension schemas, using the schema validation harness of [36](36-testing-conformance.md). On the reference runner, the conformance corpus MUST open without repair prompts in Excel and in PowerPoint's chart data editor. | P0 | M4 | C, M |

### 4.19 Formula engine

The engine evaluates the formula subset of section 6.11: ECMA-376-1:2016 §18.17 plus the [MS-XLSX] extensions. It is part of `PowerSharp.Spreadsheet`, performs no I/O, and dispatches through a static function table (AP6 of [01](01-architecture.md)).

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-300 | The parser MUST accept the grammar of section 6.11, MUST build an immutable `FormulaExpression` tree, and MUST keep unchanged formula text verbatim. It MUST read the future-function prefixes `_xlfn.` and `_xlfn._xlws.` and the LET parameter prefix `_xlpm.`, and expose formulas without them in `Cell.Formula`. The writer MUST add each prefix that the stored-as column of section 6.11 lists, whether or not the caller typed it. `SetFormula` MUST reject invalid text with `FormulaSyntaxException`, whose `Position` is the zero-based offset of the first offending character. The same exception MUST be thrown for text longer than `MaxFormulaLength` (default 8,192 characters, as in Excel), for nesting deeper than `MaxEvaluationDepth`, and for a call with more than 255 arguments. | P0 | M4 | U, F |
| FR-CHM-301 | References MUST support: A1 cells with `$` markers on the column, the row or both; ranges (`:`); whole columns (`A:C`) and rows (`1:3`); worksheet-qualified references with unquoted or quoted names; three-dimensional references over consecutive worksheets (`Sheet1:Sheet3!A1`); the `#REF!` reference error; intersection (a space); and union (a comma, which must be parenthesized inside function arguments). The grid is columns A to XFD and rows 1 to 1,048,576. A token that looks like a reference beyond those bounds MUST be read as a name (section 6.11). | P0 | M4 | U |
| FR-CHM-302 | Defined names MUST resolve with sheet scope before workbook scope. A name MAY refer to a reference, a constant or a formula. Formulas MUST be evaluated in the context of the formula cell: relative references in a name are offsets from `A1` applied to the formula cell (observed Excel behaviour, verified by a TR row in section 10). An undefined name MUST evaluate to `#NAME?`. A name whose definition reaches itself through other names MUST be treated as a circular reference (section 6.12). | P0 | M4 | U |
| FR-CHM-303 | Operators MUST follow the precedence table of section 6.11: reference operators, negation, percent, exponentiation, multiplication and division, addition and subtraction, concatenation, comparison. All binary operators MUST be left-associative, so that `-2^2` is 4 and `2^3^2` is 64. Operands MUST be coerced by the coercion table of section 6.11. Comparisons MUST order numbers before text before booleans and compare text case-insensitively. Numbers that agree to 15 significant digits MUST compare as equal (observed Excel behaviour, verified by a TR row in section 10). | P0 | M4 | U |
| FR-CHM-304 | The 16 P0 functions of section 6.11 MUST evaluate as that table defines, including the different treatment of values reached through references and of direct arguments. They are SUM, AVERAGE, MIN, MAX, COUNT, COUNTA, IF, AND, OR, NOT, ROUND, ABS, CONCAT, CONCATENATE, TRUE and FALSE. | P0 | M4 | U |
| FR-CHM-305 | The 17 P1 math functions of section 6.11 MUST evaluate as that table defines. Invalid domains MUST give `#NUM!` and division by zero MUST give `#DIV/0!`. The functions are ROUNDUP, ROUNDDOWN, INT, TRUNC, SIGN, MOD, POWER, SQRT, EXP, LN, LOG, LOG10, PI, PRODUCT, SUMPRODUCT, RAND and RANDBETWEEN. | P1 | M4 | U |
| FR-CHM-306 | The conditional functions SUMIF, SUMIFS, COUNTIF, COUNTIFS, AVERAGEIF, AVERAGEIFS and COUNTBLANK MUST match cells by the criteria rules of section 6.11: operator prefixes, numeric and text criteria, case-insensitive text, wildcards `*` and `?` escaped by `~`, and blank criteria. SUMIFS, COUNTIFS and AVERAGEIFS MUST return `#VALUE!` when their ranges differ in shape. SUMIF and AVERAGEIF MUST size their sum or average range to the criteria range from its top-left cell, as Excel does. | P1 | M4 | U |
| FR-CHM-307 | The 15 P1 statistical functions of section 6.11 MUST evaluate as that table defines. Variances MUST use a two-pass algorithm (mean first, then squared deviations). Too few values MUST give `#DIV/0!`, and arguments out of range MUST give `#NUM!`. The functions are MEDIAN, STDEV, STDEV.S, STDEV.P, VAR, VAR.S, VAR.P, LARGE, SMALL, RANK, RANK.EQ, PERCENTILE, PERCENTILE.INC, QUARTILE and QUARTILE.INC. | P1 | M4 | U |
| FR-CHM-308 | The 23 P1 text, logical and information functions of section 6.11 MUST evaluate as that table defines. Lengths and positions MUST count UTF-16 code units, and case mapping MUST follow invariant rules. `TEXT` MUST format through the number-format engine in Cell mode with `ChartWorkbookOptions.FormatCulture`. `VALUE` MUST follow the text-to-number rules of section 6.11. Any text result longer than 32,767 code units MUST give `#VALUE!`. The functions are TEXT, VALUE, LEFT, RIGHT, MID, LEN, FIND, SEARCH, UPPER, LOWER, TRIM, SUBSTITUTE, REPT, IFERROR, IFNA, ISBLANK, ISNUMBER, ISTEXT, ISLOGICAL, ISERROR, ISERR, ISNA and NA. | P1 | M4 | U |
| FR-CHM-309 | The 13 P1 date and time functions of section 6.11 MUST evaluate on serials of the workbook's date system under sections 6.11 and 6.14. In the 1900 system, serial 0 is 1900-01-00 and serial 60 is 1900-02-29. TODAY and NOW MUST be volatile (section 6.12). The functions are DATE, TIME, YEAR, MONTH, DAY, HOUR, MINUTE, SECOND, EDATE, EOMONTH, WEEKDAY, TODAY and NOW. | P1 | M4 | U |
| FR-CHM-310 | The 9 P1 lookup and reference functions of section 6.11 MUST evaluate as that table defines: INDEX, MATCH, VLOOKUP, HLOOKUP, CHOOSE, ROW, COLUMN, ROWS and COLUMNS. INDEX MUST return a reference when its first argument is a reference, so that ranges such as `A1:INDEX(A:A,10)` work. Approximate matching MUST use binary search; its result is defined for sorted data and deterministic for unsorted data. | P1 | M4 | U |
| FR-CHM-311 | The 12 P2 modern-Excel functions of section 6.11 MUST evaluate as that table defines, with their array results spilling by FR-CHM-312. They are XLOOKUP, XMATCH, IFS, SWITCH, MAXIFS, MINIFS, TEXTJOIN, LET, SEQUENCE, FILTER, SORT and UNIQUE. | P2 | M4 | U |
| FR-CHM-312 | A formula whose result is an array MUST spill into the cells below and to the right of its anchor by the spill algorithm of section 6.12. It MUST evaluate to `#SPILL!` without spilling when a target cell is not empty, lies in a table or merged range, or is past the sheet edge. Such formulas MUST be read and written with the dynamic-array cell metadata of section 5.13. The spill-range operator (`A1#`, stored as `_xlfn.ANCHORARRAY`) MUST resolve to the anchor's current spill range in cell formulas, defined names and chart references. The implicit-intersection operator (`@`, stored as `_xlfn.SINGLE`) MUST be evaluated. Structured references MUST resolve to the ranges of their table part: `Table1[Column]`, `[#All]`, `[#Data]`, `[#Headers]`, `[#Totals]`, `[#This Row]` and column ranges. | P2 | M4 | U, R |
| FR-CHM-313 | The following MUST evaluate to `#NAME?`: a function outside the supported tables of section 6.11, including every entry of its unsupported table (among them INDIRECT, OFFSET, WEBSERVICE, FILTERXML, CALL, REGISTER.ID, RTD, the CUBE functions, IMAGE, and LAMBDA with its helpers); and a reference into another workbook beyond the cached values of its external-link part. That result MUST NOT replace the cell's cached value: the cell and its dependants MUST keep using the cached value, and `#NAME?` applies only when there is none. `PS1610` MUST be reported once per function name and workbook. A cache refresh MUST keep the chart's existing point for such a cell rather than write the error. Functions MUST NOT read files, the network, the registry or the environment, start processes, or load code, and MUST NOT read the clock other than through the `TimeProvider`. | P0 | M4 | U |
| FR-CHM-314 | `Cell.FormulaR1C1` MUST render the formula in R1C1 notation relative to the cell: `R2C3` absolute, `R[-1]C[2]` relative, the `R`, `C`, `R2` and `C[1]` forms for whole rows and columns, and sheet prefixes as in A1. `SetFormulaR1C1` MUST parse R1C1 text and store its A1 form. It MUST throw `FormulaSyntaxException` for a reference that resolves outside the grid. Workbook files MUST always store A1 text. | P1 | M4 | U |

### 4.20 Recalculation and errors

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-320 | Recalculation MUST use a dependency graph from formula cells and defined names to their precedent cells and ranges, and MUST evaluate in topological order (section 6.12). It MUST support both full recalculation and incremental recalculation of dirty cells and their dependants. It MUST follow `ChartWorkbookOptions.Calculation`: `Manual` evaluates only in `Recalculate` and `Cell.Calculate`; `OnRefresh` (the default) also evaluates before a chart cache refresh; `OnEdit` also evaluates after every cell edit. A formula cell without a cached value MUST be evaluated when first read. The exception is `Manual` mode, where such a cell MUST read as empty. | P0 | M4 | U |
| FR-CHM-321 | Circular references MUST be found before any value is written. A circular reference is a strongly connected group of formula cells or names, or a cell that depends on itself. With `ThrowOnCircularReference` (default true), recalculation MUST throw `FormulaCircularReferenceException` and leave every value unchanged. `Cycle` MUST hold one cycle as worksheet-qualified A1 references, chosen by the rules of section 6.12. With it false, recalculation MUST report `PS1611` once per cycle, keep the cached values of the cells in the cycle (0 when there is none, as Excel shows), and evaluate every other cell. | P0 | M4 | U |
| FR-CHM-322 | Evaluation MUST produce and propagate the error values of section 6.12 with their file literals: `#NULL!`, `#DIV/0!`, `#VALUE!`, `#REF!`, `#NAME?`, `#NUM!`, `#N/A`, `#SPILL!` and `#CALC!`. `#GETTING_DATA` is read and kept but never produced. NaN and infinite IEEE 754 results MUST become `#NUM!`, and negative zero MUST become zero. When an operation has several error operands, the first error met in evaluation order MUST be its result. | P0 | M4 | U |
| FR-CHM-323 | `ChartWorkbookException` subclasses MUST be thrown only for caller errors and under the circular-reference policy of FR-CHM-321. The subclasses are: `FormulaSyntaxException` (invalid formula text, with `Position`); `InvalidCellReferenceException` (malformed or out-of-grid reference text); `UnsupportedCellValueException` (a value a cell cannot hold, with `ValueType`); and `FormulaCircularReferenceException` (with `Cycle`). Each MUST carry the affected cell in `CellReference` when there is one. They replace the inventoried `CellInvalidFormulaException`, `CellInvalidReferenceException`, `CellUnsupportedDataException` and `CellCircularReferenceException`. Every other problem in a loaded file MUST be reported as a diagnostic. | P0 | M4 | U, A |
| FR-CHM-324 | Enhancement: Volatile functions MUST be deterministic. TODAY and NOW MUST read `RecalculationOptions.Time`, or else the `TimeProvider` of the load or create options ([01](01-architecture.md) §7), with its local time zone. RAND and RANDBETWEEN MUST use the counter-based generator of section 6.12, keyed by `RecalculationOptions.RandomSeed`, the cell address and the call's position in the formula, so that results do not depend on evaluation order. Volatile cells MUST keep their cached values unless `ChartWorkbookOptions.RecalculateVolatileFunctions` or `RecalculationOptions.IncludeVolatile` is set, so that by default no clock is read. | P1 | M4 | U |
| FR-CHM-325 | Recalculation MUST check its `CancellationToken` at least every 1,024 cell evaluations. It MUST commit new values only when it completes: cancellation or an exception MUST leave every value as it was before the call. It MUST evaluate dependency chains iteratively, so that chain length is bounded only by `MaxCells`. It MUST bound expression nesting by `MaxEvaluationDepth` and by the `MaxFormulaDepth` limit of section 8. It MUST report progress through `RecalculationOptions.Progress`. | P0 | M4 | U |
| FR-CHM-326 | `ChartWorkbook.Recalculate` MUST return a `RecalculationResult` (section 6.12) holding: the numbers of evaluated, changed and error cells; the changed cells as worksheet-qualified references in sheet, row and column order (at most 1,000, with a truncation flag); the cycles found; and the names of unsupported functions met. The result MUST be identical for identical workbooks and options. | P0 | M4 | U |
| FR-CHM-327 | Enhancement: `Cell.Explain` MUST return an `EvaluationTrace` (section 6.12) so that agents and lint can show why a chart point has its value. For each sub-expression the trace lists its text and value, the references it read, and where any error or kept cached value came from. It MUST be bounded by `EvaluationTraceOptions.MaxSteps` (default 200) and computed on a snapshot without changing any value. | P2 | M4 | U |

### 4.21 Cache refresh and external workbooks

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-340 | `ChartData.Refresh` MUST first recalculate as `ChartWorkbookOptions.Calculation` requires. It MUST then rewrite the cache of every reference of the chart: series names, titles and labels that reference cells, categories, values, X and Y values, bubble sizes, chartEx dimensions, custom error-bar values and data-label ranges. Each cache MUST get `ptCount` equal to the number of cells the reference covers, without the hidden ones when `PlotVisibleOnly` is true, and one point with `idx` and `v` for each cell that yields a point under section 6.15. Numbers MUST be written in the shortest round-trip invariant form. The cache `formatCode` MUST be the number format of the reference's first cell (`General` when it has none), with a point-level `formatCode` wherever a cell's format differs. The step order is that of section 6.9. | P0 | M4 | U, R |
| FR-CHM-341 | A string cache MUST hold the text each cell shows: text as stored, and numbers, dates and booleans formatted with the cell's number format in Cell mode with `ChartWorkbookOptions.FormatCulture`. A multi-level category reference MUST produce one level per column (or row) of the range, the level nearest the data first. Each group label MUST sit at the index of the first leaf it spans, and empty cells MUST be omitted. A category reference MUST be written as `c:numRef` when every non-empty cell holds a number and as `c:strRef` otherwise (observed Excel behaviour, verified by a TR row in section 10). | P0 | M4 | U |
| FR-CHM-342 | A chart reference's cache MUST be marked stale (`ChartValues.IsCacheStale`) when cells it covers are edited other than through the data API, or when a recalculation changes their values. At save, with `ChartSaveOptions.RefreshStaleCaches` (default true), each chart with stale caches MUST be refreshed before it is written. With the option false, the stale caches MUST be written as they are and `PS1612` reported once per chart. Saving MUST NOT load a workbook that was never loaded. | P0 | M4 | U |
| FR-CHM-343 | Recovery applies when `GetWorkbook`, a data-API edit or `Refresh` needs cells and the embedded workbook is missing or unreadable (`PS1607`), or is not editable (Xlsb, LegacyBiff or an encrypted package, `PS1608`). If `RecoverWorkbookFromCache` is true (the default), PowerSharp MUST then build a new Xlsx workbook from the chart's caches and literals by the steps of section 6.9. Values and cache format codes go to the cells that the chart references name, creating worksheets with the referenced names. Literal dimensions are laid out by section 6.8. The recovered workbook MUST replace the original payload at save only when the chart data were edited; otherwise the original bytes MUST be kept. If `RecoverWorkbookFromCache` is false, the call MUST throw `ChartWorkbookException`. | P0 | M4 | U, R |
| FR-CHM-344 | A chart whose `c:externalData` uses an external relationship MUST report `ChartDataSourceKind.ExternalWorkbook`, with its target in `ExternalWorkbook`. Its cells MUST be read only through the `IResourceResolver` of [05](05-diagnostics-limits-resources.md) §3.5 (kind `Workbook`, purpose `Operation`, the chart part as source), never by direct file or network access. If resolution is denied or fails (the default resolver denies), the caches MUST keep driving the chart and `PS1609` MUST be reported once per chart. `AutoUpdate` MUST be kept and MUST NOT cause resolution at load. A resolved linked workbook MUST be read-only: cell edits MUST throw `ChartWorkbookException` until `EmbedWorkbook` is called. | P1 | M4 | U |
| FR-CHM-345 | `LinkExternalWorkbook(target, options)` MUST replace the embedded workbook with a link to `target`, which is absolute or relative to the presentation's base URI and is written as given. It MUST keep the chart's references unchanged, because they address the linked workbook. It MUST set `AutoUpdate` from `ExternalWorkbookLinkOptions.AutoUpdate` (default false). When `ExternalWorkbookLinkOptions.UpdateChartData` is true (the default), it MUST resolve the workbook and refresh every cache; if the workbook cannot be resolved, it MUST report `PS1609` and keep the caches. | P1 | M4 | U, R |
| FR-CHM-346 | A formula in the embedded workbook that references another workbook (`[n]Sheet1!A1`, with `/xl/externalLinks/externalLinkN.xml`) MUST evaluate from the cached `x:sheetDataSet` values of the external-link part, giving `#REF!` when a value is missing. Such references MUST NOT cause any resolution, and the external-link parts MUST be preserved unchanged. | P1 | M4 | U |
| FR-CHM-347 | `EmbedWorkbook` MUST do nothing for an embedded workbook. For a linked workbook it MUST embed the bytes the resolver returns, unchanged; if the workbook cannot be resolved, it MUST embed a workbook recovered by FR-CHM-343 and report `PS1609`. `ReplaceWorkbook(source, refreshCaches)` MUST accept only Xlsx, Xlsm, Xltx and Xltm packages; others MUST throw `UnsupportedFormatException`. It MUST store the bytes in the blob store under the package limits of section 8 and remove any external link. When `refreshCaches` is true it MUST refresh every cache, and references that no longer resolve yield no points; otherwise it MUST mark the caches stale. `CopyWorkbookTo(destination)` MUST write the original bytes of an unmodified workbook, and the writer's output otherwise. | P0 | M4 | U, R |
| FR-CHM-348 | The chart's `Date1904` and the workbook's `DateSystem` MUST agree. Setting either MUST set both without changing stored serials, as Excel does. A mismatch found at load MUST be reported with `PS1613`. Until the first refresh, the chart's flag MUST be used to interpret caches; the refresh MUST then set the chart's flag to the workbook's date system. | P0 | M4 | U |

### 4.22 Number-format engine

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-360 | `NumberFormatCode.Parse` MUST never throw. It MUST split a code into at most four sections (positive, negative, zero, text) with optional conditions such as `[>100]`, `[<=-1]`, `[=0]` and `[<>5]`, which select sections by the rules of section 6.13. It MUST cache parsed codes by text in a thread-safe cache. A code can break the grammar of section 6.13, for example with more than four sections, unbalanced quotes or brackets, an invalid bracket token, or a condition in the text section. For such a code, Parse MUST return a code that formats as `General` with `Errors` set, and readers report it with `PS1614`. | P0 | M4 | U, F |
| FR-CHM-361 | Sections MUST support: quoted literals; `\` escapes; the characters that section 6.13 lists as literal without escaping; `_x` as one space; `*x` as nothing (a fill needs a cell width, which the engine does not have); `@` as the text value; `General` inside a section; and the colors `[Black]`, `[Blue]`, `[Cyan]`, `[Green]`, `[Magenta]`, `[Red]`, `[White]`, `[Yellow]` and `[Color1]` to `[Color56]`. Tokens that section 6.13 lists as unsupported MUST be replaced by their listed equivalents: `[DBNum1]` to `[DBNum4]`, `[NatNum…]`, and calendar and era codes. | P0 | M4 | U |
| FR-CHM-362 | Numeric sections MUST implement: the digit placeholders `0` (digit or zero), `#` (digit or nothing) and `?` (digit or space) in the integer and fraction parts; the decimal point; the thousands separator (a comma between integer placeholders); scaling (each comma after the last integer placeholder divides by 1,000); and percent (each `%` multiplies by 100). Digits MUST be distributed from the right over placeholders separated by literals, and all excess integer digits MUST be shown. The decimal and group separators MUST come from `NumberFormatCulture`. | P0 | M4 | U |
| FR-CHM-363 | Scientific notation (`E+`, `E-`, `e+` or `e-` followed by digit placeholders) MUST show the exponent with at least as many digits as it has placeholders. A plus sign MUST appear only for `E+` and `e+`. The mantissa MUST follow the rules of section 6.13. When the integer placeholders include `#` or `?`, the exponent MUST be a multiple of their count, as in engineering codes such as `##0.0E+0`. | P1 | M4 | U |
| FR-CHM-364 | Fraction codes MUST show an optional whole part and the fraction closest to the value whose denominator fits its placeholders, chosen by the best-rational-approximation algorithm of section 6.13. Examples are `# ?/?`, `# ??/??` and `?/???`, and fixed denominators such as `# ?/8` and `?/100`. Zero fractions and zero whole parts MUST be laid out as that section states (observed Excel behaviour, verified by a TR row in section 10). | P1 | M4 | U |
| FR-CHM-365 | Date and time sections MUST support: `y`, `yy` and `yyyy`; `m` to `mmmmm`; `d` to `dddd`; `h` and `hh`; `m` and `mm` as minutes after an hour token or before a seconds token; `s` and `ss`; fractional seconds `.0` to `.000`; `AM/PM`, `am/pm`, `A/P` and `a/p` (12-hour clock); and elapsed `[h]`, `[m]` and `[s]` in any repetition. Names and designators MUST come from `NumberFormatCulture`, and serials MUST be read in `NumberFormatContext.DateSystem` (section 6.14). Values MUST be rounded to the smallest displayed unit, with carry, by section 6.13. A serial outside the date system MUST set `Overflow`. | P0 | M4 | U |
| FR-CHM-366 | `General` MUST format numbers in the two modes of `NumberFormatContext.GeneralMode`. `Chart` mode (the default) shows at most 10 significant digits. `Cell` mode applies Excel's 11-character rule for a cell of standard width. Each mode switches to scientific notation by the parameters of section 6.13; the digit thresholds are observed behaviour, verified by a TR row in section 10. Text MUST display unchanged, booleans as `TRUE` and `FALSE`, and errors as their literals. | P0 | M4 | U |
| FR-CHM-367 | Before display, a number MUST be rounded to 15 significant digits and then, half away from zero, to the displayed precision. Rounding MUST use decimal digit arithmetic, never binary scaling. The section MUST be chosen from the unrounded value. Negative zero MUST display as zero. A negative value that rounds to zero MUST keep its minus sign, as Excel shows it (observed Excel behaviour, verified by a TR row in section 10). | P0 | M4 | U |
| FR-CHM-368 | `BuiltInNumberFormats.GetCode` MUST return the codes of the built-in table of section 6.13 (ECMA-376-1:2016 §18.8, element `numFmt`). IDs 0 to 4, 9 to 13, 15 to 21, 37 to 40 and 45 to 49 MUST return fixed codes. IDs 5 to 8, 14, 22 and 41 to 44 MUST return culture codes from `NumberFormatCulture`. The culture-reserved IDs 27 to 36 and 50 to 81 MUST return codes only when the culture defines them. Every other ID MUST return null. | P0 | M4 | U |
| FR-CHM-369 | Formatting MUST be culture-invariant by default (constraint C7 of [00](00-overview.md)). `NumberFormatCulture.Invariant` (en-US conventions, short date `m/d/yyyy`) MUST be the default of every option that holds a culture. The engine MUST NOT read the host culture or time zone. `NumberFormatCulture.FromCultureInfo` MUST be the only member that reads a `CultureInfo`. `NumberFormatter.Format` MUST be pure and safe for concurrent use. | P0 | M4 | U |
| FR-CHM-370 | Locale and currency tags MUST be honoured. `[$sym-LCID]` and `[$sym]` MUST insert `sym` as a literal. The hexadecimal LCID MUST select the section's month, day and AM/PM names from the LCID table of section 6.13 when that table lists it, and from the context culture otherwise. The system tags `[$-F800]` and `[$-F400]` MUST expand to the culture's long date and long time patterns. | P1 | M4 | U |
| FR-CHM-371 | `FormattedValue` MUST carry the text, the section's `NumberFormatColor`, `IsNumber` and `Overflow`. The color holds the palette number, with its RGB value taken from the default palette or from the workbook's `x:colors/x:indexedColors`. `IsNumber` is false for text, booleans and errors. `Overflow` MUST be set when the selected format cannot show the value (a date outside the date system, or no matching conditional section); the text is then the value formatted as `General`. Text values MUST use the text section and otherwise display unchanged. The text section is the fourth section, or the only section when it contains `@` and no digit placeholders. | P0 | M4 | U |
| FR-CHM-372 | Enhancement: `NumberFormatCulture.FromLanguageTag` and `NumberFormatCulture.FromLcid` MUST return team-authored culture tables for the languages listed in section 6.13. Each table holds separators, month and day names, AM/PM designators, the currency symbol, short and long date patterns, and the culture codes of built-in formats. The tables are compiled into the assembly from Unicode CLDR data, under a licence recorded per ADR-0009, so that applications running with `InvariantGlobalization` format names correctly without ICU. Unknown tags and LCIDs MUST return `Invariant`. | P2 | M4 | U |

### 4.23 Chart type traits

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-380 | `ChartTypes.GetTraits` MUST return the traits record of section 3.18 for every `ChartType` value (the 81 presets, Combination and Unknown), consistent with section 6.4. | P0 | M4 | U |
| FR-CHM-381 | Traits MUST answer family membership (column, bar, line, pie, area, scatter, stock, surface, doughnut, bubble, radar, 2D, 3D, 3D bar) and per-series use of X values, Y values, values and bubble sizes, trendline support and error-bar support, covering the inventoried chart type characterizer. | P0 | M4 | U |
| FR-CHM-382 | Traits lookups MUST allocate nothing and MUST be thread-safe. | P1 | M4 | B |

### 4.24 Enhancements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-390 | Enhancement: `Chart.CreateSummary` MUST produce a deterministic `ChartSummary` (section 6.16) without calling any AI model. | P1 | M4 | U |
| FR-CHM-391 | Enhancement: summaries MUST use the chart's categories and number formats verbatim, MUST NOT invent values, and MUST mark truncation when `ChartSummaryOptions.MaxSeries` or `MaxCategories` is exceeded. | P1 | M4 | U |
| FR-CHM-392 | Enhancement: the alt-text candidate MUST be at most `ChartSummaryOptions.MaxAltTextLength` characters (default 250), MUST be written in the chart's language when a template exists for it (English is built in), and MUST name the chart type, subject, extremes and trend. | P1 | M4 | U |
| FR-CHM-393 | Enhancement: `ChartSummary` MUST be consumable by DeckView (§12.1), by the PDF/UA and HTML exporters for alt text and data-table structure ([27], [30]), and by the `applyChartSummary` operation. | P1 | M6 | U |
| FR-CHM-394 | Enhancement: `ChartRecommender.Recommend` MUST rank chart types for a `ChartDataShape` (section 6.17) deterministically, with scores in [0, 1] and reasons. | P1 | M4 | U |
| FR-CHM-395 | Enhancement: `ChartRecommender` MUST accept an optional `IChartReadabilityScorer` (implemented by [17]) that re-ranks candidates by rendered readability for given bounds. | P2 | M4 | U |
| FR-CHM-396 | Enhancement: `ChartDataShape.FromValues`, `FromCsv` and `FromChart` MUST describe the data for the recommender: series count, category count and kind, numeric ranges, negatives, part-to-whole, hierarchy depth, X–Y pairs and distribution. | P1 | M4 | U |
| FR-CHM-397 | Enhancement: `ChartDataBinding` MUST build chart data from CSV (RFC 4180, header row, invariant numbers by default, optional `NumberFormatCulture`), JSON (an array of objects or column arrays, selected by JSON Pointer) and row sequences with a column schema (section 6.18). | P1 | M4 | U |
| FR-CHM-398 | Enhancement: binding from `System.Data.DataTable` MUST use only trim-safe members, and if AOT analysis reports warnings the adapter MUST move to an optional package (open question 6). | P2 | M4 | C |
| FR-CHM-399 | Enhancement: `Bind` MUST return a `ChartBindingResult` with the created and updated series, coerced values, rejected cells (row, column, reason) and the resulting data range, and MUST be idempotent for identical input. | P1 | M4 | U |
| FR-CHM-400 | Enhancement: `ChartSpec` MUST mirror the `addChart` operation schema, and `Chart.ToSpec` followed by `ChartSpec.Apply` on a new chart MUST reproduce the chart's data, type, titles, legend, axis options and data-label settings. | P1 | M4 | U |
| FR-CHM-401 | Enhancement: effective chart formatting MUST be explainable per element (source level and contributing node for fill, line and text properties) and exposed to agents in DeckView Full (§12.1). | P2 | M4 | U |

### 4.25 Preservation and cloning

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-410 | Unknown elements, attributes and extension-list entries in `c:`, `cx:`, `cs:` and `cdr:` parts MUST be preserved at their anchors ([01] §6.4). | P0 | M4 | R |
| FR-CHM-411 | Unknown extension URIs MUST be re-emitted after the known extensions, in their original relative order. | P0 | M4 | R |
| FR-CHM-412 | Untouched embedded workbooks MUST be copied byte for byte, and edited workbooks MUST preserve unknown parts and elements (section 5.13). | P0 | M4 | R |
| FR-CHM-413 | `mc:AlternateContent` inside chart parts MUST model the selected branch and re-emit every branch ([06]). | P0 | M4 | R |
| FR-CHM-414 | Unchanged chart, style, color, user-shape and workbook parts MUST be copied verbatim (FR-ARC-050). | P1 | M4 | R |
| FR-CHM-415 | Cloning a chart frame (slide clone or import into another presentation) MUST deep-copy the chart part, the workbook blob (deduplicated by hash), style parts, theme override, user shapes and images, remap relationships, and keep series unique IDs. | P0 | M4 | U, R |

### 4.26 AI surface

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-420 | `ElementRef` MUST resolve every chart step of §12.2 to its model node and format chart nodes canonically. | P0 | M4 | U |
| FR-CHM-421 | DeckView Content MUST include the chart object of §12.1: type, kind, title, categories, series with names, types, axis groups and values, axis titles, and data source. | P0 | M4 | U |
| FR-CHM-422 | DeckView Layout MUST include the declared layout fields: legend position and overlay, manual layouts, axis bounds, units, log base, reversal and number formats. | P0 | M4 | U |
| FR-CHM-423 | DeckView Style MUST include effective series and point colors (hex and theme slot), the chart style number, the palette and the effective chart fonts. | P1 | M4 | U |
| FR-CHM-424 | DeckView Full MUST include data-label settings, trendlines, error bars, a workbook summary (sheets, data range, formula count, external link), stale-cache flags, extended settings, protection, preserved-content markers and the summary of FR-CHM-390. | P1 | M4 | U |
| FR-CHM-425 | Chart data in DeckView MUST respect `MaxTokens`: categories and values truncate per series with counts, `"truncated": true` and a ref for requesting the series separately ([38] §5.3). | P0 | M4 | U |
| FR-CHM-426 | Series names, category labels, cell text and titles MUST appear only in data fields (`name`, `text`, `values`, `cells`) and MUST be escaped per [38] §5.4. | P0 | M4 | U |
| FR-CHM-427 | Every operation of §12.3 MUST have a JSON schema, a validator and an applier (FR-AIX-030), and the typed API MUST route through them (FR-ARC-090). | P0 | M4 | U |
| FR-CHM-428 | `addChart` MUST accept inline data, CSV, JSON or a table-shape ref as its data source and the type `auto` (recommender), and MUST return the refs of the frame, the chart and each series. | P0 | M4 | U |
| FR-CHM-429 | `setChartData` MUST keep series formatting by series position, or by name when `matchSeriesBy` is `name`. | P0 | M4 | U |
| FR-CHM-430 | Operations targeting series and points MUST support `expectValue` and `expectText` guards (PSA3802). | P0 | M4 | U |
| FR-CHM-431 | Operation errors MUST use the PSA16xx codes of §12.4 with a JSON Pointer, expected and found values, and hints. | P0 | M4 | U |
| FR-CHM-432 | The structural lint rules PSL1601–PSL1614 of §12.5 MUST run without PowerSharp.Rendering and MUST emit the suggested operations listed for them. | P1 | M4 | U |
| FR-CHM-433 | Each lint rule MUST have positive and negative fixtures, and its suggested operations MUST clear or reduce the finding (TR-AIX-004). | P1 | M4 | U |
| FR-CHM-434 | PSL3810 findings for charts without alt text MUST carry an `applyChartSummary` suggested operation (coordinated with [38]). | P1 | M4 | U |
| FR-CHM-435 | Chart operations MUST be deterministic: the same batch applied to the same deck MUST produce byte-identical chart and workbook parts (FR-AIX-036). | P0 | M4 | R |
| FR-CHM-436 | A dry run of chart operations MUST NOT modify workbook bytes or the deck version, and MUST load only the workbook data that validation needs (FR-AIX-032). | P1 | M4 | U |
| FR-CHM-437 | Chart operations and DeckView fields MUST be documented in the agent documentation and schema catalog with examples (FR-AIX-090, FR-AIX-091). | P1 | M4 | C |

### 4.27 Public API shape

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-CHM-001 | Chart model types MUST be sealed classes deriving from `ChartElement`, with `ChartGroup` and `ExtendedSeriesSettings` as the only abstract intermediates; collections MUST be `IReadOnlyList<T>` with explicit mutation methods (API3, API4). | P0 | M4 | A |
| IR-CHM-002 | Geometric quantities in chart APIs MUST use `Length` and `Angle`; schema percentages (gap width, overlap, hole size, explosion, bubble scale) MUST be `int` percent with the schema's ranges, and manual-layout fractions `double` (API5). | P0 | M4 | A |
| IR-CHM-003 | Spreadsheet types MUST live in the `PowerSharp.Spreadsheet` namespace of the core assembly and MUST NOT depend on `PowerSharp.Charts` or on `PowerSharp.Spreadsheet.Import`, so that [31] can reuse them. `PowerSharp.Spreadsheet.Import` itself, the workbook view of [31](31-import.md) §3.7, is no part of this engine: it makes tables and charts, so it depends on both. | P0 | M4 | A |
| IR-CHM-004 | The exceptions of section 8.2 MUST derive from `PowerSharpException` and expose the chart element or cell reference involved. | P0 | M4 | U |
| IR-CHM-005 | `ChartWorkbookOptions` (`LoadOptions.Charts`, `CreateOptions.Charts`) and `ChartSaveOptions` (`SaveOptions.Charts`) MUST be immutable sealed records validated on construction ([01] §7). | P0 | M4 | U |
| IR-CHM-006 | `NumberFormatter` and `NumberFormatCode` MUST be pure, thread-safe and independent of `CultureInfo.CurrentCulture`, with span-based `TryFormat` overloads. | P0 | M4 | U, A |
| IR-CHM-007 | The enhancement records (`ChartSummary`, `ChartRecommendation`, `ChartDataShape`, `ChartBindingResult`, `ChartSpec`) MUST serialize with source-generated System.Text.Json contracts (NativeAOT). | P1 | M4 | U |
| IR-CHM-008 | No chart or spreadsheet public API MAY expose `System.Drawing` types; colors MUST be `ColorSpec` or `Rgb24` of [04] (API12). | P0 | M4 | A |

## 5. Serialization mapping

This section maps every chart element and attribute of the PPTX family to the model of section 3. Charts in PPT files (MS Graph and OLE charts) are mapped in [22](22-ppt-binary-io.md), ODF charts in [23](23-odp-io.md), and the embedded workbook package in section 5.13.

Conventions:

- Namespace prefixes are those of section 2. `odr:x` stands for the relationship type `http://schemas.openxmlformats.org/officeDocument/2006/relationships/x`, as in [21](21-pptx-io.md) §5.2. Strict names are translated to Transitional names before mapping (FR-PPTX-025).
- Mapping tables have three columns: the element or attribute, the model member of section 3, and the default and notes. "Absent" is the value read when the element or attribute is missing. "`val` default" is the schema default of the `val` attribute (ECMA-376-1:2016 §21.2.2 for elements, §21.2.3 for simple types). Ranges are those of the simple types.
- Every element of type `CT_Boolean` carries `val` (`xsd:boolean`), which defaults to true when the attribute is omitted. A missing element is a different case from a missing attribute. Table 5.14.1 gives both for every element whose absence matters.
- Children are written in schema order. Unknown elements, attributes and extensions are preserved at their anchors ([01](01-architecture.md) §6.4, FR-ARC-020). Writer rules shared by all chart parts are in section 5.14.
- "Observed" marks Office behaviour that no standard publishes. Facts marked "to be verified by T16.16.01 observation", and [MS-ODRAWXML] names and URIs marked "to be verified in T16.11.01", are believed correct and are confirmed by the E16 verification tasks. The observations of T16.16.01 are in [the notes](../notes/chart-observations.md); where a statement still has the mark, the notes say why it could not be observed.

### 5.1 Parts, relationships and content types

A chart frame on a slide, layout, master, notes slide, notes master or handout master refers to its chart part through a relationship of the hosting part. The chart part refers to its style parts, theme override, drawing (user shapes), workbook and images through its own relationships.

**Table 5.1: chart part families.**

| Part | Content type | Relationship type (source part) | Name of a new part |
|---|---|---|---|
| Chart | `application/vnd.openxmlformats-officedocument.drawingml.chart+xml` | `odr:chart` (any part with a shape tree) | `/ppt/charts/chart{n}.xml` |
| ChartEx | `application/vnd.ms-office.chartex+xml` | `http://schemas.microsoft.com/office/2014/relationships/chartEx` (any part with a shape tree) | `/ppt/charts/chartEx{n}.xml` |
| Chart style | `application/vnd.ms-office.chartstyle+xml` | `http://schemas.microsoft.com/office/2011/relationships/chartStyle` (chart, chartEx) | `/ppt/charts/style{n}.xml` |
| Chart color style | `application/vnd.ms-office.chartcolorstyle+xml` | `http://schemas.microsoft.com/office/2011/relationships/chartColorStyle` (chart, chartEx) | `/ppt/charts/colors{n}.xml` |
| Chart drawing (user shapes) | `application/vnd.openxmlformats-officedocument.drawingml.chartshapes+xml` | `odr:chartUserShapes` (chart) | `/ppt/drawings/drawing{n}.xml` |
| Theme override | `application/vnd.openxmlformats-officedocument.themeOverride+xml` | `odr:themeOverride` (chart, chartEx) | `/ppt/theme/themeOverride{n}.xml` |
| Embedded workbook, `xlsx` | `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet` | `odr:package` (chart, chartEx) | `/ppt/embeddings/Microsoft_Excel_Worksheet{n}.xlsx` |
| Embedded workbook, `xlsm` | `application/vnd.ms-excel.sheet.macroEnabled.12` | `odr:package` | `/ppt/embeddings/Microsoft_Excel_Worksheet{n}.xlsm` |
| Embedded workbook, `xltx` | `application/vnd.openxmlformats-officedocument.spreadsheetml.template` | `odr:package` | `/ppt/embeddings/Microsoft_Excel_Worksheet{n}.xltx` |
| Embedded workbook, `xltm` | `application/vnd.ms-excel.template.macroEnabled.12` | `odr:package` | `/ppt/embeddings/Microsoft_Excel_Worksheet{n}.xltm` |
| Embedded workbook, `xlsb` | `application/vnd.ms-excel.sheet.binary.macroEnabled.12` | `odr:package` | `/ppt/embeddings/Microsoft_Excel_Worksheet{n}.xlsb` |
| Embedded legacy workbook (OLE compound file with a BIFF workbook) | `application/vnd.openxmlformats-officedocument.oleObject` | `odr:oleObject` (chart) | `/ppt/embeddings/oleObject{n}.bin` |
| External workbook | none (external target) | `odr:oleObject` with `TargetMode="External"` (chart) | target kept as given |
| Image (picture fills, picture markers) | by media type ([14](14-pictures-imaging.md)) | `odr:image` (chart, chartEx, chart drawing) | `/ppt/media/image{n}.{ext}` ([21](21-pptx-io.md)) |
| Header and footer drawing | `application/vnd.openxmlformats-officedocument.vmlDrawing` | `odr:vmlDrawing`, referenced by `c:printSettings/c:legacyDrawingHF` (chart) | preserved name |
| Hyperlink | none (external target) | `odr:hyperlink` (chart rich text, chart drawing) | target kept as given |

Notes:

- In the embedded-workbook family `{n}` is empty for the first name, then 1, 2, and so on. `Microsoft_Excel_Worksheet.xlsx`, `Microsoft_Excel_Worksheet1.xlsx` is also the naming that PowerPoint writes for `xlsx` (observed). Names of loaded parts are kept.
- PowerSharp never creates `xlsb` or legacy workbooks. Their rows apply to loaded parts and to `ChartData.ReplaceWorkbook` (section 4.21).
- A chartEx part has no user shapes. Its embedded workbook, style parts and theme override use the same relationship types as a chart part.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CHM-001 | The reader MUST resolve a classic chart frame through the `odr:chart` relationship and a chartEx frame through the `http://schemas.microsoft.com/office/2014/relationships/chartEx` relationship of the part that holds the frame, for frames in slides, layouts, masters, notes slides, notes masters and handout masters; it MUST parse the chart part and its related XML parts only when `ChartFrame.Chart` is first accessed or a service needs the chart (rendering, DeckView, saving a changed chart), which is what access means for FR-PPTX-029, and MUST read workbook bytes only as invariant 6 of section 3.21 allows. | P0 | M4 | R, B |
| SR-CHM-002 | A frame relationship whose target part is missing, or whose target content type is not the one table 5.1 gives for the relationship type MUST be reported with PS1601; the frame MUST then be modeled as `UnknownGraphicFrame` with `a:graphicData` preserved ([09](09-shapes-geometry.md) FR-SHP-005), and a target part that exists MUST be kept as a preserved part with its relationships. The part is read when the chart is first needed (SR-CHM-001), so a target that is not well-formed XML or has no `c:chartSpace/c:chart` MUST be reported with PS1601 at that read; the frame MUST then stay a `ChartFrame` with an empty chart whose `Chart.IsReadable` is false, and the save MUST copy the part unchanged. A chart part with image or hyperlink relationships MAY be read with its page, because its images become part of the presentation. | P0 | M4 | U, R |
| SR-CHM-003 | Relationships of a chart or chartEx part MUST map by type: `chartStyle` and `chartColorStyle` to `Chart.StylePart` and `Chart.ColorStylePart`, `odr:themeOverride` to `Chart.ThemeOverride`, `odr:chartUserShapes` to `Chart.UserShapes`, the target of `c:externalData@r:id` or `cx:externalData@r:id` to `Chart.Data` (section 5.12), and `odr:image`, `odr:hyperlink` and `odr:vmlDrawing` to the markup that references them; a related part that is missing MUST be reported with PS1601 and its relationship dropped on save (the workbook relationship follows section 5.13 instead), and relationships of other types MUST be preserved with their targets and remapped on save (FR-PPTX-108). | P0 | M4 | R, U |
| SR-CHM-004 | The writer MUST register the content types of table 5.1 for every chart, chartEx, chart style, chart color style, chart drawing, theme-override and embedded-workbook part it writes, following the content-type rules of [21](21-pptx-io.md), and MUST choose the workbook content type from `ChartData.WorkbookFormat`. | P0 | M4 | R, C |
| SR-CHM-005 | New chart-family parts MUST be named with the patterns of table 5.1: with `PartNaming.Preserve` each new part takes the smallest free number in its family (for embedded workbooks the unnumbered name first, then 1, 2, …) and loaded names are kept; with `PartNaming.Normalize` families are numbered by first reference in document order ([21](21-pptx-io.md) §6.4), a chart's style, color style, drawing, theme-override and workbook parts taking their numbers when the chart is first reached. | P0 | M4 | U |
| SR-CHM-006 | New relationships in a chart or chartEx part MUST be allocated in the order chartStyle, chartColorStyle, themeOverride, then relationships referenced from markup in document order (images in formatting, `c:externalData` or `cx:externalData`, `c:legacyDrawingHF`, `c:userShapes`), so that a new chart with style parts and a workbook gets `rId1` (style), `rId2` (color style) and `rId3` (workbook), as PowerPoint writes it (observed, to be verified by T16.16.01 observation); loaded relationship IDs MUST be kept, and `Normalize` MUST renumber from `rId1` in the same order ([21](21-pptx-io.md) §6.5). | P0 | M4 | U |
| SR-CHM-007 | When two frames share one chart or chartEx part, or two charts share one workbook, style, color style, drawing or theme-override part, the reader MUST give each chart its own model; the writer MUST keep a shared part shared while no chart that uses it has changed, MUST write separately named parts once one of them changes, and MUST drop parts that only removed charts reach as orphans ([21](21-pptx-io.md)). | P1 | M4 | R, U |
| SR-CHM-008 | The reader MUST accept the Strict chart and chartDrawing namespaces ([06](06-packaging.md) §6.9), the Strict forms of the `chart`, `chartUserShapes`, `themeOverride`, `package`, `oleObject`, `image`, `hyperlink` and `vmlDrawing` relationship types, and the Strict `a:graphicData@uri` value `http://purl.oclc.org/ooxml/drawingml/chart`; Strict output MUST use these forms, and Microsoft relationship types and `cs:` and `cx:` content MUST be read and written unchanged in both conformance classes. | P1 | M4 | R, C |

### 5.2 Graphic frame and chartEx alternate content

A classic chart is a plain `p:graphicFrame`. PowerPoint wraps every chartEx frame in `mc:AlternateContent`. The `mc:Choice` requires a chartex namespace, so applications that do not know the chart layout show the `mc:Fallback`: a picture of the chart or a placeholder shape (to be verified by T16.16.01 observation which one PowerPoint writes).

```xml
<mc:AlternateContent xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006">
  <mc:Choice xmlns:cx1="http://schemas.microsoft.com/office/drawing/2015/9/8/chartex" Requires="cx1">
    <p:graphicFrame>
      <p:nvGraphicFramePr>…</p:nvGraphicFramePr>
      <p:xfrm>…</p:xfrm>
      <a:graphic>
        <a:graphicData uri="http://schemas.microsoft.com/office/drawing/2014/chartex">
          <cx:chart xmlns:cx="http://schemas.microsoft.com/office/drawing/2014/chartex" r:id="rId2"/>
        </a:graphicData>
      </a:graphic>
    </p:graphicFrame>
  </mc:Choice>
  <mc:Fallback>
    <p:pic>…</p:pic>
  </mc:Fallback>
</mc:AlternateContent>
```

**Table 5.2.1: graphic frame.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `p:graphicFrame` (`bwMode`, `p:nvGraphicFramePr`, `p:xfrm`, `p:extLst`) | `ChartFrame`, through the frame members of [09](09-shapes-geometry.md) | SR-SHP-006. Rotation and flips are kept but not rendered (FR-SHP-060) |
| `a:graphic/a:graphicData@uri` | `ChartFrame.GraphicDataUri`; selects `Chart.Kind` | `http://schemas.openxmlformats.org/drawingml/2006/chart`: `Classic`. `http://schemas.microsoft.com/office/drawing/2014/chartex`: `Extended` |
| `c:chart@r:id` | relationship to the chart part | Required. This is the global `c:chart` element of type `CT_RelId`, not the `CT_Chart` element inside `c:chartSpace` |
| `cx:chart@r:id` | relationship to the chartEx part | Required |
| Other attributes and children of `a:graphicData` | preserved | |
| `mc:AlternateContent` around the frame | `ChartFrame.AlternateContent` (`AlternateContentInfo` of [09](09-shapes-geometry.md)) | The selected branch is modeled. The block is kept for re-emission (SR-SHP-070) |
| `mc:Choice@Requires` | `AlternateContentInfo` required prefixes | Re-emitted as read. Table 5.2.2 for new charts |
| Other `mc:Choice` branches | preserved | |
| `mc:Fallback` | preserved payload; its kind (picture, shape or other) is recorded | Rewritten by SR-CHM-012 |

**Table 5.2.2: chartex namespaces in `mc:Choice@Requires`** (to be verified in T16.11.01 against the latest [MS-ODRAWXML]).

| Series layouts (`cx:series@layoutId`) | Prefix written for new charts | Namespace | Notes |
|---|---|---|---|
| `clusteredColumn` (histogram), `paretoLine`, `boxWhisker`, `sunburst`, `treemap`, `waterfall` | `cx1` | `http://schemas.microsoft.com/office/drawing/2015/9/8/chartex` | |
| `funnel` | `cx2` | `http://schemas.microsoft.com/office/drawing/2015/10/21/chartex` | |
| `regionMap` | `cx4` | `http://schemas.microsoft.com/office/drawing/2016/5/10/chartex` | |
| read only | `cx` | `http://schemas.microsoft.com/office/drawing/2014/chartex` | Base chartex namespace; may appear in `Requires` of files from early Office 2016 builds |
| read only | `cx3`, `cx5`, `cx6`, `cx7`, `cx8` | `http://schemas.microsoft.com/office/drawing/2016/5/9/chartex`, `…/2016/5/11/chartex`, `…/2016/5/12/chartex`, `…/2016/5/13/chartex`, `…/2016/5/14/chartex` | Understood so that the choice is selected in files from later Office versions |

The prefix in `Requires` is the one declared on the `mc:Choice` element. The reader resolves it through that declaration, not through its spelling. When the series of one chart need different namespaces, `Requires` lists all of their prefixes, separated by spaces, in the order of the table.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CHM-010 | A `p:graphicFrame` whose `a:graphicData@uri` is `http://schemas.openxmlformats.org/drawingml/2006/chart` MUST map to `ChartFrame` with `Chart.Kind = Classic` and the chart part named by `c:chart@r:id`; frame, non-visual properties, locks and `p:extLst` MUST map through [09](09-shapes-geometry.md) SR-SHP-006, and other content of `a:graphicData` MUST be preserved and re-emitted. | P0 | M4 | R |
| SR-CHM-011 | A frame whose `a:graphicData@uri` is `http://schemas.microsoft.com/office/drawing/2014/chartex` MUST map to `ChartFrame` with `Chart.Kind = Extended` and the chartEx part named by `cx:chart@r:id`; inside `mc:AlternateContent` the reader MUST select the first `mc:Choice` whose `Requires` prefixes all resolve to namespaces of table 5.2.2 or to other understood namespaces ([09](09-shapes-geometry.md) SR-SHP-070) and MUST keep the `mc:Fallback` and the other choices as preserved payloads; a chartEx frame without `mc:AlternateContent` MUST also be accepted. | P0 | M4 | R |
| SR-CHM-012 | The chart writer MUST be registered as the alternate-content writer for chartEx frames ([21](21-pptx-io.md) §6.3 step 5) and MUST wrap every chartEx frame, read with or without a block, in `mc:AlternateContent` with one `mc:Choice` (the `Requires` read, or table 5.2.2 for new charts, its namespaces declared on the `mc:Choice` element) and one `mc:Fallback` chosen by `ChartSaveOptions.ExtendedFallback`: `Keep` re-emits the fallback read (a chart without one gets the placeholder shape); `SnapshotWhenChanged` (the default) re-emits it while the chart and frame are unchanged since load and otherwise writes a new picture; `Snapshot` always writes a new picture; `Placeholder` writes the placeholder shape of SR-CHM-014. | P0 | M4 | R, U |
| SR-CHM-013 | A new fallback picture MUST come from the `IChartSnapshotService` on `SaveOptions.Layout` ([01](01-architecture.md) §3.2, [17](17-charts-rendering.md) FR-CHR-164) with the default `ChartSnapshotRequest` (PNG), and MUST be written as a `p:pic` carrying the frame's `p:cNvPr` ID, name and description, `a:picLocks noChangeAspect="1"`, the frame's offset and extents as `a:xfrm`, a `rect` preset geometry and a new image part related from the hosting part. `SnapshotWhenChanged` makes one when the chart changed or the frame has another size; a frame that was only moved or renamed keeps its picture with the new offset and name. Without the service the writer MUST keep the fallback read, or write the placeholder shape when there is none, and MUST report PS1615 once per affected chart and save. | P0 | M4 | U, R |
| SR-CHM-014 | The placeholder fallback MUST be a `p:sp` with the frame's `p:cNvPr` ID, name and description, `a:spLocks noTextEdit="1"`, the frame's offset and extents, a `rect` preset geometry and one paragraph of team-authored, culture-invariant text: the display name of the `ExtendedChartLayout` (Treemap, Sunburst, Histogram, Pareto, Box and Whisker, Waterfall, Funnel, Map) followed by " chart" and, when the chart has a title, ": " and the effective title text (for example "Treemap chart: Sales by region"); the fallback shape and the frame in `mc:Choice` MUST share one `cNvPr@id` ([09](09-shapes-geometry.md) §3.2). | P1 | M4 | R, U |

### 5.3 Chart space and chart

**Table 5.3.1: `c:chartSpace`.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:date1904@val` | `Chart.Date1904` | Absent: false (1900 date system). Always written. Agreement with the workbook date system: section 5.13 |
| `c:lang@val` (`ST_TextLanguageID`) | `Chart.EditingLanguage` | Absent: null. Text kept verbatim |
| `c:roundedCorners@val` | `Chart.RoundedCorners` | Absent: true (observed Office behaviour, table 5.14.1). Always written |
| `mc:AlternateContent/mc:Choice[@Requires="c14"]/c14:style@val` | `Chart.Style` (`Number` = `val` − 100) | 101..148. Written by Office 2010 and later |
| `c:style@val` (`ST_Style`, 1..48), alone or in `mc:Fallback` | `Chart.Style` | Used when no understood choice holds `c14:style`. Absent: 2 (`ChartStyle.Default`) |
| `c:clrMapOvr` (`bg1`, `tx1`, `bg2`, `tx2`, `accent1` … `accent6`, `hlink`, `folHlink`, child `a:extLst`) | `Chart.ColorMapOverride` ([08](08-themes-styles.md)) | Absent: null; the color map of the page that holds the frame applies |
| `c:pivotSource` (`c:name`, `c:fmtId@val`, `c:extLst`) | preserved | Pivot charts are treated as ordinary charts over their caches (section 1, P3) |
| `c:protection` | `Chart.Protection` | Absent: null |
| `c:protection/c:chartObject@val`, `c:data@val`, `c:formatting@val`, `c:selection@val`, `c:userInterface@val` | `ChartProtection.ChartObject`, `Data`, `Formatting`, `Selection`, `UserInterface` | Child absent: false |
| `c:chart` (`CT_Chart`) | table 5.3.2 | Required |
| `c:spPr` | `Chart.Format` (chart area) | Absent: automatic (section 6.1). Mapped by [10](10-fill-line-effects-3d.md) |
| `c:txPr` | `Chart.TextFormat` | Absent: chart text defaults (section 6.3). Section 5.8 |
| `c:externalData` | `Chart.Data` | Section 5.12 |
| `c:printSettings` (`c:headerFooter` with `c:oddHeader`, `c:oddFooter`, `c:evenHeader`, `c:evenFooter`, `c:firstHeader`, `c:firstFooter` and `alignWithMargins`, `differentOddEven`, `differentFirst`; `c:pageMargins` with `l`, `r`, `t`, `b`, `header`, `footer`; `c:pageSetup` with `paperSize`, `paperHeight`, `paperWidth`, `firstPageNumber`, `orientation`, `blackAndWhite`, `draft`, `useFirstPageNumber`, `horizontalDpi`, `verticalDpi`, `copies`; `c:legacyDrawingHF@r:id`) | preserved | Printing applies to chart sheets in spreadsheets; PowerPoint keeps the element. `r:id` remapped on save |
| `c:userShapes@r:id` | `Chart.UserShapes` | Section 5.12 |
| `c:extLst` | section 5.9 | |

**Table 5.3.2: `c:chart`.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:title` | `Chart.Title` | Absent: null (no title element). Section 5.8 |
| `c:autoTitleDeleted@val` | `Chart.AutoTitleDeleted` | Absent: true (table 5.14.1). When false, a chart with exactly one series and no `c:title` shows an automatic title in Office (observed; section 6.7). Always written |
| `c:pivotFmts/c:pivotFmt` (`c:idx`, `c:spPr`, `c:txPr`, `c:marker`, `c:dLbl`, `c:extLst`) | preserved | |
| `c:view3D` | `Chart.View3D` (table 5.3.3) | Absent: every member null |
| `c:floor`, `c:sideWall`, `c:backWall` | `Chart.Floor`, `Chart.SideWall`, `Chart.BackWall` (table 5.3.4) | Absent: undeclared surfaces (section 6.1) |
| `c:plotArea` | `Chart.PlotArea` | Required. Section 5.4 |
| `c:legend` | `Chart.Legend` | Absent: null (no legend). Section 5.8 |
| `c:plotVisOnly@val` | `Chart.PlotVisibleOnly` | Absent: true (table 5.14.1). Always written. Hidden cells: section 6.15 |
| `c:dispBlanksAs@val` (`gap`, `span`, `zero`) | `Chart.DisplayBlanksAs` (`Gap`, `Span`, `Zero`) | Element absent, or without `val`: `Zero` (table 5.14.1). Always written |
| `c:showDLblsOverMax@val` | `Chart.ShowDataLabelsOverMaximum` | Absent: false |
| `c:extLst` | section 5.9 (`c16r3:dataDisplayOptions16`) | |

**Table 5.3.3: `c:view3D`.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:rotX@val` (`ST_RotX`, -90..90) | `View3D.RotationX` | Absent: null. `val` default 0 |
| `c:hPercent@val` (`ST_HPercent`, 5..500) | `View3D.HeightPercent` | Absent: null (automatic height). `val` default 100. Integer and percentage forms (SR-CHM-032) |
| `c:rotY@val` (`ST_RotY`, 0..360) | `View3D.RotationY` | Absent: null. `val` default 0 |
| `c:depthPercent@val` (`ST_DepthPercent`, 20..2000) | `View3D.DepthPercent` | Absent: null. `val` default 100. Both forms |
| `c:rAngAx@val` | `View3D.RightAngleAxes` | Absent: null (effective value by chart type, section 6.1) |
| `c:perspective@val` (`ST_Perspective`, 0..240) | `View3D.Perspective` | Absent: null. `val` default 30. Ignored while right-angle axes are on |
| `c:extLst` | preserved | |

**Table 5.3.4: `c:floor`, `c:sideWall`, `c:backWall` (`CT_Surface`).**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:thickness@val` (`ST_Thickness`) | `ChartSurface.Thickness` | Absent: null. Read as an integer (`0`) or a percentage (`0%`) |
| `c:spPr` | `ChartSurface.Format` | Absent: automatic |
| `c:pictureOptions` | `ChartSurface.PictureOptions` | Table 5.6.1 |
| `c:extLst` | preserved | |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CHM-020 | `c:chartSpace` MUST map its children as table 5.3.1 states and the writer MUST write them in the schema order `c:date1904`, `c:lang`, `c:roundedCorners`, the style block (SR-CHM-021), `c:clrMapOvr`, `c:pivotSource`, `c:protection`, `c:chart`, `c:spPr`, `c:txPr`, `c:externalData`, `c:printSettings`, `c:userShapes`, `c:extLst`; `c:pivotSource` and `c:printSettings` MUST be preserved verbatim at their positions with the relationship reference in `c:legacyDrawingHF` remapped. | P0 | M4 | R, C |
| SR-CHM-021 | The reader MUST take `Chart.Style` from `c14:style@val` minus 100 when an understood `mc:Choice` requiring `c14` holds it, otherwise from `c:style@val` (alone or in `mc:Fallback`), otherwise `ChartStyle.Default` (2), and MUST replace a value outside 1..48 (101..148 for `c14:style`) by 2 with PS1618; the writer MUST write `mc:AlternateContent` with `mc:Choice Requires="c14"` (the `c14` namespace declared on the `mc:Choice` element) holding `c14:style val` = `Number` + 100 and `mc:Fallback` holding `c:style val` = `Number`, as Office 2010 and later write it, for a new chart and for a chart read with `c14:style`; a chart read without `c14:style` MUST get `c:style` alone, when it was read or `Number` is not 2, because PowerPoint formats a chart without `c14:style` differently (measured with PowerPoint 16.0: adding the block changed the title size and the axis lines of all 36 charts of the corpus). | P0 | M4 | R, U |
| SR-CHM-022 | `c:date1904` MUST map to `Chart.Date1904` and always be written; `c:lang@val` MUST be kept verbatim in `EditingLanguage` and written when not null; `c:roundedCorners` MUST map to `RoundedCorners`, read as true when absent and always written; `c:clrMapOvr` MUST map to `ColorMapOverride` through [08](08-themes-styles.md); `c:protection` children MUST map to `ChartProtection`, absent children read as false and every child written explicitly. | P0 | M4 | R, U |
| SR-CHM-023 | `c:chart` MUST map its children as table 5.3.2 states and the writer MUST write them in the schema order `c:title`, `c:autoTitleDeleted`, `c:pivotFmts`, `c:view3D`, `c:floor`, `c:sideWall`, `c:backWall`, `c:plotArea`, `c:legend`, `c:plotVisOnly`, `c:dispBlanksAs`, `c:showDLblsOverMax`, `c:extLst`; `c:autoTitleDeleted`, `c:plotVisOnly` and `c:dispBlanksAs` MUST always be written with their effective values, and `c:pivotFmts` MUST be preserved verbatim. | P0 | M4 | R, C |
| SR-CHM-024 | `c:view3D` children MUST map to `View3D` with the ranges of table 5.3.3, values outside them clamped with PS1602; `c:floor`, `c:sideWall` and `c:backWall` MUST map to `ChartSurface`, with `c:thickness@val` read in both forms of `ST_Thickness` and written as SR-CHM-032 states; the writer MUST write `c:view3D` and the three surfaces when they were read or have a declared member, and MUST NOT invent them for 2D charts. | P0 | M4 | R, U |
| SR-CHM-025 | Structural repairs: a chart part without `c:chartSpace/c:chart` MUST be handled as SR-CHM-002; a `c:chart` without `c:plotArea`, or a plot area without a chart group, MUST load with an empty `PlotArea` and `Chart.Type = Unknown` and be reported with PS1602; such a chart MUST be written verbatim while unchanged, and the writer MUST NOT emit a `c:plotArea` without a chart group: an edit that adds a series MUST first create the group of the requested chart type (section 4.15). | P0 | M4 | U, R |

### 5.4 Plot area, chart groups and series

**Table 5.4.1: `c:plotArea`.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:layout` | `PlotArea.Layout` | Absent or empty: null (automatic). `c:layoutTarget` is meaningful here only (section 5.8) |
| Chart-group elements (table 5.4.2) | `PlotArea.Groups` | One or more, file order. Primary and secondary axis groups: section 6.5 |
| `c:valAx`, `c:catAx`, `c:dateAx`, `c:serAx` | `PlotArea.Axes` | Zero or more, file order. Section 5.7 |
| `c:dTable` | `PlotArea.DataTable` | Absent: null. Table 5.4.6 |
| `c:spPr` | `PlotArea.Format` | Absent: automatic. Formats the inner plot area |
| `c:extLst` | preserved | |

**Table 5.4.2: chart-group elements.** An asterisk marks a repeatable child.

| Element | Model class | Children in schema order |
|---|---|---|
| `c:barChart` | `BarChartGroup`, `Is3D` false | `c:barDir`, `c:grouping`, `c:varyColors`, `c:ser`*, `c:dLbls`, `c:gapWidth`, `c:overlap`, `c:serLines`*, `c:axId` (2), `c:extLst` |
| `c:bar3DChart` | `BarChartGroup`, `Is3D` true | `c:barDir`, `c:grouping`, `c:varyColors`, `c:ser`*, `c:dLbls`, `c:gapWidth`, `c:gapDepth`, `c:shape`, `c:axId` (2 or 3), `c:extLst` |
| `c:lineChart` | `LineChartGroup`, `Is3D` false | `c:grouping`, `c:varyColors`, `c:ser`*, `c:dLbls`, `c:dropLines`, `c:hiLowLines`, `c:upDownBars`, `c:marker`, `c:smooth`, `c:axId` (2), `c:extLst` |
| `c:line3DChart` | `LineChartGroup`, `Is3D` true | `c:grouping`, `c:varyColors`, `c:ser`*, `c:dLbls`, `c:dropLines`, `c:gapDepth`, `c:axId` (3), `c:extLst` |
| `c:stockChart` | `StockChartGroup` | `c:ser` (3 or 4), `c:dLbls`, `c:dropLines`, `c:hiLowLines`, `c:upDownBars`, `c:axId` (2), `c:extLst` |
| `c:areaChart` | `AreaChartGroup`, `Is3D` false | `c:grouping`, `c:varyColors`, `c:ser`*, `c:dLbls`, `c:dropLines`, `c:axId` (2), `c:extLst` |
| `c:area3DChart` | `AreaChartGroup`, `Is3D` true | `c:grouping`, `c:varyColors`, `c:ser`*, `c:dLbls`, `c:dropLines`, `c:gapDepth`, `c:axId` (2 or 3), `c:extLst` |
| `c:pieChart` | `PieChartGroup`, `Is3D` false | `c:varyColors`, `c:ser`*, `c:dLbls`, `c:firstSliceAng`, `c:extLst` |
| `c:pie3DChart` | `PieChartGroup`, `Is3D` true | `c:varyColors`, `c:ser`*, `c:dLbls`, `c:extLst` |
| `c:doughnutChart` | `DoughnutChartGroup` | `c:varyColors`, `c:ser`*, `c:dLbls`, `c:firstSliceAng`, `c:holeSize`, `c:extLst` |
| `c:ofPieChart` | `OfPieChartGroup` | `c:ofPieType`, `c:varyColors`, `c:ser`*, `c:dLbls`, `c:gapWidth`, `c:splitType`, `c:splitPos`, `c:custSplit`, `c:secondPieSize`, `c:serLines`*, `c:extLst` |
| `c:radarChart` | `RadarChartGroup` | `c:radarStyle`, `c:varyColors`, `c:ser`*, `c:dLbls`, `c:axId` (2), `c:extLst` |
| `c:scatterChart` | `ScatterChartGroup` | `c:scatterStyle`, `c:varyColors`, `c:ser`*, `c:dLbls`, `c:axId` (2), `c:extLst` |
| `c:surfaceChart` | `SurfaceChartGroup`, `Is3D` false | `c:wireframe`, `c:ser`*, `c:bandFmts`, `c:axId` (2 or 3), `c:extLst` |
| `c:surface3DChart` | `SurfaceChartGroup`, `Is3D` true | `c:wireframe`, `c:ser`*, `c:bandFmts`, `c:axId` (3), `c:extLst` |
| `c:bubbleChart` | `BubbleChartGroup` | `c:varyColors`, `c:ser`*, `c:dLbls`, `c:bubble3D`, `c:bubbleScale`, `c:showNegBubbles`, `c:sizeRepresents`, `c:axId` (2), `c:extLst` |

**Table 5.4.3: chart-group children.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:barDir@val` (`bar`, `col`) | `BarChartGroup.Direction` (`Bar`, `Column`) | Element required. `val` default `col` |
| `c:grouping@val` in bar groups (`clustered`, `stacked`, `percentStacked`, `standard`) | `BarChartGroup.Grouping` (`Clustered`, `Stacked`, `PercentStacked`, `Standard`) | Absent: `Clustered`. `val` default `clustered`. `standard` is meaningful in `c:bar3DChart` only; in `c:barChart` it is kept as declared and treated as `Clustered` |
| `c:grouping@val` in line and area groups (`standard`, `stacked`, `percentStacked`) | `LineChartGroup.Grouping`, `AreaChartGroup.Grouping` (`LineGrouping`) | Absent: `Standard`. `val` default `standard`. Required in line groups, optional in area groups |
| `c:varyColors@val` | `ChartGroup.VaryColors` | Absent: null; the effective value is in table 5.14.1. Allowed in every group except stock and surface groups. Always written where allowed |
| `c:ser` | `ChartGroup.Series` | Tables 5.4.4 and 5.4.5 |
| `c:dLbls` | `ChartGroup.DataLabels` | Group-level label settings inherited by the series (section 6.1). Not allowed in surface groups. Table 5.6.2 |
| `c:gapWidth@val` (`ST_GapAmount`, 0..500) | `BarChartGroup.GapWidth`, `OfPieChartGroup.GapWidth` | `val` default 150 (percent of the bar width) |
| `c:overlap@val` (`ST_Overlap`, -100..100) | `BarChartGroup.Overlap` | 2D bar groups only. `val` default 0. Office writes 100 for stacked and percent-stacked groups (observed) |
| `c:serLines` | `BarChartGroup.SeriesLines`, `OfPieChartGroup.SeriesLines` | Repeatable in the schema: the first maps, later ones are preserved. Drawn for 2D stacked bars and for of-pie connectors |
| `c:gapDepth@val` (`ST_GapAmount`, 0..500) | `GapDepth` of 3D bar, line and area groups | `val` default 150 |
| `c:shape@val` (`box`, `cylinder`, `cone`, `coneToMax`, `pyramid`, `pyramidToMax`) | `BarChartGroup.Shape` (`BarShape`) | 3D bar groups only. `val` default `box` |
| `c:axId@val` (`xsd:unsignedInt`) | `ChartGroup.Axes` | Matched to `ChartAxis.Id` (SR-CHM-033). Not allowed in the pie family |
| `c:dropLines` | `DropLines` of line, area and stock groups | `CT_ChartLines`, table 5.6.5 |
| `c:hiLowLines` | `HighLowLines` of 2D line and stock groups | Table 5.6.5 |
| `c:upDownBars` | `UpDownBars` of 2D line and stock groups | Table 5.6.5 |
| `c:marker@val` (group level, `CT_Boolean`) | `LineChartGroup.ShowMarkers` | 2D line groups only. Not the series `c:marker` (`CT_Marker`). Absent: true (table 5.14.1). Always written |
| `c:smooth@val` (group level) | preserved | 2D line groups only. The series `c:smooth` decides smoothing |
| `c:firstSliceAng@val` (`ST_FirstSliceAng`, 0..360) | `PieChartGroup.FirstSliceAngle`, `DoughnutChartGroup.FirstSliceAngle` | `val` default 0 (degrees clockwise from the top). `c:pie3DChart` has no such element; it rotates through `c:view3D/c:rotY` |
| `c:holeSize@val` (`ST_HoleSize`, 1..90) | `DoughnutChartGroup.HoleSize` | `val` default 10 (percent of the diameter). Element absent: 0, no hole |
| `c:ofPieType@val` (`pie`, `bar`) | `OfPieChartGroup.OfPieType` (`Pie`, `Bar`) | Element required. `val` default `pie` |
| `c:splitType@val` (`auto`, `cust`, `percent`, `pos`, `val`) | `OfPieChartGroup.SplitType` (`Auto`, `Custom`, `Percent`, `Position`, `Value`) | Absent and `val` default: `Auto` |
| `c:splitPos@val` (`xsd:double`) | `OfPieChartGroup.SplitPosition` | Absent: null. A count of points (`pos`), a percentage (`percent`) or a value (`val`) |
| `c:custSplit/c:secondPiePt@val` | `OfPieChartGroup.CustomSplitPoints` | Point indices in file order. A repeated index is dropped with PS1602 |
| `c:secondPieSize@val` (`ST_SecondPieSize`, 5..200) | `OfPieChartGroup.SecondPieSize` | `val` default 75 (percent of the first pie) |
| `c:radarStyle@val` (`standard`, `marker`, `filled`) | `RadarChartGroup.Style` (`RadarStyle`) | Element required. `val` default `standard` |
| `c:scatterStyle@val` (`none`, `line`, `lineMarker`, `marker`, `smooth`, `smoothMarker`) | `ScatterChartGroup.Style` (`ScatterStyle`) | Element required. `val` default `marker`. The series `c:spPr`, `c:marker` and `c:smooth` decide what is drawn (section 6.4) |
| `c:wireframe@val` | `SurfaceChartGroup.Wireframe` | Absent: false |
| `c:bandFmts/c:bandFmt` (`c:idx@val`, `c:spPr`) | `SurfaceChartGroup.BandFormats` (`BandFormat.Index`, `BandFormat.Format`) | Sparse by band index. A repeated index keeps the first with PS1602 |
| `c:bubble3D@val` (group level) | `BubbleChartGroup.Bubble3D` | Absent: false. PowerPoint opens no file with this element (measured), so the writer keeps it only where it was read and otherwise writes the flag on every series |
| `c:bubbleScale@val` (`ST_BubbleScale`, 0..300) | `BubbleChartGroup.BubbleScale` | `val` default 100 (percent of the default size) |
| `c:showNegBubbles@val` | `BubbleChartGroup.ShowNegativeBubbles` | Absent: true |
| `c:sizeRepresents@val` (`area`, `w`) | `BubbleChartGroup.SizeRepresents` (`Area`, `Width`) | `val` default `area` |
| `c:extLst` | section 5.9 (c15 filtered series) | |

**Table 5.4.4: series types and child order.**

| Series type | Used in | Children in schema order |
|---|---|---|
| `CT_BarSer` | bar groups | `c:idx`, `c:order`, `c:tx`, `c:spPr`, `c:invertIfNegative`, `c:pictureOptions`, `c:dPt`*, `c:dLbls`, `c:trendline`*, `c:errBars` (0 or 1), `c:cat`, `c:val`, `c:shape`, `c:extLst` |
| `CT_LineSer` | line and stock groups | `c:idx`, `c:order`, `c:tx`, `c:spPr`, `c:marker`, `c:dPt`*, `c:dLbls`, `c:trendline`*, `c:errBars` (0 or 1), `c:cat`, `c:val`, `c:smooth`, `c:extLst` |
| `CT_AreaSer` | area groups | `c:idx`, `c:order`, `c:tx`, `c:spPr`, `c:pictureOptions`, `c:dPt`*, `c:dLbls`, `c:trendline`*, `c:errBars` (0 to 2), `c:cat`, `c:val`, `c:extLst` |
| `CT_PieSer` | pie, doughnut and of-pie groups | `c:idx`, `c:order`, `c:tx`, `c:spPr`, `c:explosion`, `c:dPt`*, `c:dLbls`, `c:cat`, `c:val`, `c:extLst` |
| `CT_RadarSer` | radar groups | `c:idx`, `c:order`, `c:tx`, `c:spPr`, `c:marker`, `c:dPt`*, `c:dLbls`, `c:cat`, `c:val`, `c:extLst` |
| `CT_ScatterSer` | scatter groups | `c:idx`, `c:order`, `c:tx`, `c:spPr`, `c:marker`, `c:dPt`*, `c:dLbls`, `c:trendline`*, `c:errBars` (0 to 2), `c:xVal`, `c:yVal`, `c:smooth`, `c:extLst` |
| `CT_BubbleSer` | bubble groups | `c:idx`, `c:order`, `c:tx`, `c:spPr`, `c:invertIfNegative`, `c:dPt`*, `c:dLbls`, `c:trendline`*, `c:errBars` (0 to 2), `c:xVal`, `c:yVal`, `c:bubbleSize`, `c:bubble3D`, `c:extLst` |
| `CT_SurfaceSer` | surface groups | `c:idx`, `c:order`, `c:tx`, `c:spPr`, `c:cat`, `c:val`, `c:extLst` |

**Table 5.4.5: series children.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:idx@val` | `ChartSeries.Index` | Required. Unique in the chart (SR-CHM-035). Drives automatic colors (section 6.2) |
| `c:order@val` | `ChartSeries.Order` | Required. Plot and legend order |
| `c:tx` | `ChartSeries.Name` | Absent: `ChartTextKind.None`. Section 5.5 |
| `c:spPr` | `ChartSeries.Format` | Absent: automatic (section 6.1) |
| `c:invertIfNegative@val` | `ChartSeries.InvertIfNegative` | Bar and bubble series. Absent: false (table 5.14.1). Always written for bar series |
| `c:pictureOptions` | `ChartSeries.PictureOptions` | Bar and area series. Table 5.6.1 |
| `c:marker` (`CT_Marker`) | `ChartSeries.Marker` | Line, radar and scatter series. Table 5.6.1 |
| `c:explosion@val` (`xsd:unsignedInt`) | `ChartSeries.Explosion` | Pie-family series. Absent: 0. Percent of the radius |
| `c:dPt` | `ChartSeries.PointFormats` | Table 5.6.1 |
| `c:dLbls` | `ChartSeries.DataLabels` | Table 5.6.2 |
| `c:trendline` | `ChartSeries.Trendlines` | File order. Table 5.6.3 |
| `c:errBars` | `ChartSeries.ErrorBars` | Table 5.6.4 |
| `c:cat`, `c:xVal` | `ChartSeries.Categories` (`XValues`) | Section 5.5 |
| `c:val`, `c:yVal` | `ChartSeries.Values` (`YValues`) | Section 5.5 |
| `c:bubbleSize` | `ChartSeries.BubbleSizes` | Bubble series. Section 5.5 |
| `c:bubble3D@val` (series level) | `ChartSeries.Bubble3D` | Bubble series. Absent: false (table 5.14.1). Always written for bubble series |
| `c:smooth@val` (series level) | `ChartSeries.Smooth` | Line and scatter series. Absent: true (table 5.14.1). Always written for line and scatter series |
| `c:shape@val` (series level) | `ChartSeries.Shape` | 3D bar series. Absent: null (the group shape applies) |
| `c:extLst` | section 5.9 | |

**Table 5.4.6: `c:dTable`.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:showHorzBorder@val` | `ChartDataTable.ShowHorizontalBorder` | Absent: false |
| `c:showVertBorder@val` | `ChartDataTable.ShowVerticalBorder` | Absent: false |
| `c:showOutline@val` | `ChartDataTable.ShowOutline` | Absent: false |
| `c:showKeys@val` | `ChartDataTable.ShowLegendKeys` | Absent: false |
| `c:spPr` | `ChartDataTable.Format` | Absent: automatic |
| `c:txPr` | `ChartDataTable.TextFormat` | Absent: chart text defaults |
| `c:extLst` | preserved | |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CHM-030 | `c:plotArea` MUST map `c:layout` to `PlotArea.Layout`, chart-group elements to `PlotArea.Groups` and `c:valAx`, `c:catAx`, `c:dateAx` and `c:serAx` to `PlotArea.Axes`, each in file order, then `c:dTable`, `c:spPr` and `c:extLst`; the writer MUST write every group before every axis, each in model order (file order for loaded charts), as the schema requires. | P0 | M4 | R, C |
| SR-CHM-031 | Each chart-group element MUST map to the `ChartGroup` subclass of table 5.4.2 with the children, defaults and ranges of table 5.4.3, and MUST be written with the children in the order of table 5.4.2; a child the element's schema does not allow (for example `c:overlap` in `c:bar3DChart` or `c:dLbls` in `c:surfaceChart`) MUST be preserved without being mapped. | P0 | M4 | R, C |
| SR-CHM-032 | Values of the simple types that are unions of an integer and a percentage form (`ST_GapAmount`, `ST_Overlap`, `ST_HoleSize`, `ST_SecondPieSize`, `ST_BubbleScale`, `ST_HPercent`, `ST_DepthPercent`, `ST_LblOffset`, `ST_Thickness`) MUST be read in both forms (`150` and `150%`) and written in the integer form for Transitional output, which is what Office writes, and in the percentage form for Strict output; values outside the element's range MUST be clamped to it with PS1602. | P0 | M4 | U, R |
| SR-CHM-033 | `c:axId` elements MUST map, in order, to `ChartGroup.Axes` by matching `ChartAxis.Id`; a group MUST reference 2 axes (2D groups with axes), 2 or 3 (`c:bar3DChart`, `c:area3DChart`, `c:surfaceChart`), 3 (`c:line3DChart`, `c:surface3DChart`) or none (pie family); an ID that names no axis, a wrong count, or an axis pair of the wrong kinds MUST be reported with PS1604 (except a third `c:axId val="0"` where the third axis is optional: Office writes it in 3D groups without a series axis, and it is ignored without a report) and repaired as section 6.5 states, and the writer MUST write the IDs of `ChartGroup.Axes` in order. | P0 | M4 | U, R |
| SR-CHM-034 | Each `c:ser` MUST map to `ChartSeries` with the children of its series type in the order of table 5.4.4 and the members of table 5.4.5; children that the series type does not allow MUST be preserved without being mapped, series MUST keep their file order within the group, and a `c:stockChart` with fewer than 3 or more than 4 series MUST load with PS1602. | P0 | M4 | R, U |
| SR-CHM-035 | `c:idx` and `c:order` MUST map to `ChartSeries.Index` and `Order` and be written unchanged; a series index already used in the chart (filtered series included) MUST be replaced by the smallest unused index, and an order value already used by the largest order plus one, each with PS1603; repairs MUST be applied in document order so that the result is deterministic. | P0 | M4 | U |
| SR-CHM-036 | `c:dTable` MUST map as table 5.4.6 states, with absent flags read as true and an element without `val` as true, and the writer MUST write all four flags explicitly, as Office does (observed). | P0 | M4 | R |
| SR-CHM-037 | `c15:ser` elements in the c15 filtered-series extensions of a chart group (section 5.9) MUST map to `ChartSeries` with `IsFiltered = true`, using the series mapping of their kind and the group of the extension; a filtered series MUST be written back into the same kind of extension of its group, and the extension MUST keep its position among the group's `c:ext` elements. | P1 | M4 | R |

### 5.5 Data references and caches

A dimension (section 3.1) holds a reference with its cache, a literal, or nothing. References keep the formula text as written. Caches are the values the chart displays when the workbook is not read (invariant 6 of section 3.21).

**Table 5.5.1: data sources.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:ser/c:tx` (`CT_SerTx`: `c:strRef` or `c:v`) | `ChartSeries.Name` (`ChartText`, dimension `SeriesName`) | `c:strRef`: `Kind = Reference`. `c:v`: `Kind = Literal`. Absent: `Kind = None` |
| `c:tx` of titles, display-unit labels, trendline labels, data labels (`CT_Tx`: `c:strRef` or `c:rich`) | `ChartTitle.Text`, `DisplayUnits.Label`, `TrendlineLabel.Text`, `DataLabel.Text` (`ChartText`) | `c:strRef`: `Reference`. `c:rich`: `Rich`. Absent: automatic text |
| `c:cat` (`CT_AxDataSource`) | `ChartSeries.Categories` (dimension `Categories`) | Choice of `c:multiLvlStrRef`, `c:numRef`, `c:numLit`, `c:strRef`, `c:strLit`. Absent: `Source = None` (index categories, section 6.8) |
| `c:xVal` (`CT_AxDataSource`) | `ChartSeries.XValues` (dimension `XValues`) | Same choice as `c:cat`. Text X values plot as 1, 2, 3 … (section 6.8) |
| `c:val` (`CT_NumDataSource`) | `ChartSeries.Values` (dimension `Values`) | Choice of `c:numRef`, `c:numLit` |
| `c:yVal` (`CT_NumDataSource`) | `ChartSeries.YValues` (dimension `YValues`) | Choice of `c:numRef`, `c:numLit` |
| `c:bubbleSize` (`CT_NumDataSource`) | `ChartSeries.BubbleSizes` (dimension `BubbleSizes`) | Choice of `c:numRef`, `c:numLit` |
| `c:errBars/c:plus`, `c:errBars/c:minus` (`CT_NumDataSource`) | `ErrorBars.Plus`, `ErrorBars.Minus` (dimensions `ErrorPlus`, `ErrorMinus`) | Used when `c:errValType` is `cust` |
| `c15:datalabelsRange` (`c15:f`, `c15:dlblRangeCache`) | `DataLabelSettings.ValueFromCellsRange` (dimension `DataLabelRange`) | Section 5.9 |

**Table 5.5.2: references, caches and literals.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:strRef` (`c:f`, `c:strCache`, `c:extLst`) | `ChartValues.Source = Reference`, `IsNumeric` false, `LevelCount` 1 | The element kind read is remembered (SR-CHM-042) |
| `c:numRef` (`c:f`, `c:numCache`, `c:extLst`) | `Source = Reference`, `IsNumeric` true | |
| `c:multiLvlStrRef` (`c:f`, `c:multiLvlStrCache`, `c:extLst`) | `Source = Reference`, `LevelCount` = number of `c:lvl` | Categories only |
| `c:numLit` | `Source = NumberLiterals`, `IsNumeric` true | `CT_NumData` content as in `c:numCache` |
| `c:strLit` | `Source = StringLiterals` | `CT_StrData` content as in `c:strCache` |
| `c:f` (`xsd:string`) | `ChartValues.Formula`, `ChartText.Formula` | Verbatim. A range, a union in parentheses, a defined name or a sheet-qualified name; parsed only for refresh and editing (section 6.11) |
| `c:numCache`, `c:numLit`: `c:formatCode` (`ST_Xstring`) | `ChartValues.FormatCode` | Absent: null, which means General |
| `c:ptCount@val` | `ChartValues.PointCount` | Absent: largest `idx` plus one (SR-CHM-046) |
| `c:pt@idx` (`xsd:unsignedInt`, required) | index of the `ChartValue` | Sparse. Missing indices are `ChartValue.Blank` |
| `c:pt@formatCode` (numeric points) | `ChartValue.FormatCode` | Absent: the cache or literal code |
| `c:pt/c:v` (`ST_Xstring`) | `ChartValue.Number` (numeric data) or `ChartValue.Text` (string data) | Numeric text parsed as `xsd:double`, invariant culture. Error tokens: SR-CHM-043 |
| `c:strCache`, `c:strLit` (`CT_StrData`: `c:ptCount`, `c:pt`*, `c:extLst`) | values of kind Text | |
| `c:multiLvlStrCache` (`CT_MultiLvlStrData`: `c:ptCount`, `c:lvl`*, `c:extLst`) | `GetValue(index, level)` | The first `c:lvl` is level 0, the leaf labels nearest the axis (section 3.6) |
| `c:lvl/c:pt` (`idx`, `c:v`) | values of one level | Higher levels are sparse: a group label sits at the index of the first leaf it spans |
| `c:extLst` of references and caches | section 5.9 (`c15:fullRef`, `c15:levelRef`, `c15:formulaRef`) | |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CHM-040 | `c:ser/c:tx` MUST map `c:strRef` to `ChartText.Kind = Reference` with formula and cached text and `c:v` to `Literal`; `c:tx` of titles, display-unit labels, trendline labels and data labels MUST map `c:strRef` to `Reference` and `c:rich` to `Rich` (a [11](11-text-model.md) text body); an absent `c:tx` MUST map to `Kind = None` for series and to automatic text (a null `Text`) for the other owners. | P0 | M4 | R |
| SR-CHM-041 | Data sources MUST map to `ChartValues` as table 5.5.1 states: references to `Source = Reference`, `c:numLit` to `NumberLiterals`, `c:strLit` to `StringLiterals` and an absent source element to `None`; a string choice inside a numeric-only source MUST be preserved, read as blank values and reported with PS1602. | P0 | M4 | R, U |
| SR-CHM-042 | `c:f` text MUST be kept verbatim in `Formula` and written unchanged until the reference is edited; the reader MUST remember which reference element was read (`c:strRef`, `c:numRef` or `c:multiLvlStrRef`) and the writer MUST re-emit that element, and for new or edited references MUST choose `c:multiLvlStrRef` when `LevelCount` is greater than 1, `c:numRef` when `IsNumeric` is true, and `c:strRef` otherwise. | P0 | M4 | R |
| SR-CHM-043 | `c:numCache` and `c:numLit` MUST map `c:formatCode` to `FormatCode`, `c:ptCount` to `PointCount` and each `c:pt` (`idx`, optional `formatCode`, `c:v`) to a `ChartValue` of kind Number parsed as `xsd:double` with the invariant culture (`INF`, `-INF` and `NaN` read as blank); a `c:v` holding an error token (`#N/A`, `#DIV/0!`, `#VALUE!`, `#REF!`, `#NAME?`, `#NUM!`, `#NULL!`) MUST map to a value of kind `ChartValueKind.Error` with the token as `Text`; any other non-numeric text MUST be kept verbatim for round-trip, read as blank and reported with PS1606. | P0 | M4 | U, R |
| SR-CHM-044 | `c:strCache` and `c:strLit` MUST map `c:ptCount` and each `c:pt` (`idx`, `c:v`) to `ChartValue` of kind Text, decoding `ST_Xstring` escapes (`_xHHHH_`) through [04](04-core-primitives.md) and keeping leading, trailing and inner whitespace; the writer MUST encode text with the same codec. | P0 | M4 | R, U |
| SR-CHM-045 | `c:multiLvlStrCache` MUST map its first `c:lvl` to level 0 (leaf labels) and each following `c:lvl` to the next outer level, with `c:ptCount` giving the leaf count and `LevelCount` the number of levels; sparse group labels MUST be kept at the index where they were read, and the writer MUST write levels in the same order, each level's points in ascending index. | P0 | M4 | R |
| SR-CHM-046 | A cache or literal without `c:ptCount` MUST take the largest `idx` plus one as `PointCount`; a `c:pt` whose `idx` is not below `PointCount` MUST be ignored and dropped on rewrite with PS1605; a repeated `idx` MUST keep the first point with PS1605; indices without a point MUST read as `ChartValue.Blank`. | P0 | M4 | U |
| SR-CHM-047 | The writer MUST write every reference with its cache (refreshed first when `ChartSaveOptions.RefreshStaleCaches` applies, section 6.9) and every cache and literal with `c:ptCount`, points in ascending `idx`, blank points omitted, `c:formatCode` in every numeric cache and literal (`General` when `FormatCode` is null), a point `formatCode` only when it differs from that code, error values as their token, and numbers in the form of SR-CHM-133; non-finite numbers MUST be written as blank points. | P0 | M4 | R, U |

### 5.6 Data points, data labels and decorations

**Table 5.6.1: `c:dPt`, `c:marker` and `c:pictureOptions`.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:dPt/c:idx@val` | `DataPointFormat.Index` | Required. Zero-based point index |
| `c:dPt/c:invertIfNegative@val` | `DataPointFormat.InvertIfNegative` | Absent: null (the series value applies) |
| `c:dPt/c:marker` | `DataPointFormat.Marker` | Absent: null |
| `c:dPt/c:bubble3D@val` | `DataPointFormat.Bubble3D` | Absent: null |
| `c:dPt/c:explosion@val` | `DataPointFormat.Explosion` | Absent: null |
| `c:dPt/c:spPr` | `DataPointFormat.Format` | Absent: inherits the series format (section 6.1) |
| `c:dPt/c:pictureOptions` | `DataPointFormat.PictureOptions` | Absent: null |
| `c:dPt/c:extLst` | preserved (`c16:uniqueId`, section 5.9) | |
| `c:marker/c:symbol@val` (`auto`, `circle`, `dash`, `diamond`, `dot`, `none`, `picture`, `plus`, `square`, `star`, `triangle`, `x`) | `Marker.Symbol` (`MarkerSymbol`) | Element absent: `Auto`. `val` required |
| `c:marker/c:size@val` (`ST_MarkerSize`, 2..72) | `Marker.Size` | Absent: null. `val` default 5 (points) |
| `c:marker/c:spPr` | `Marker.Format` | Absent: automatic marker fill and line |
| `c:marker/c:extLst` | preserved | |
| `c:pictureOptions/c:applyToFront@val`, `c:applyToSides@val`, `c:applyToEnd@val` | `PictureOptions.ApplyToFront`, `ApplyToSides`, `ApplyToEnd` | Absent: true |
| `c:pictureOptions/c:pictureFormat@val` (`stretch`, `stack`, `stackScale`) | `PictureOptions.Format` (`PictureFormat`) | Absent: `Stretch`. `val` required |
| `c:pictureOptions/c:pictureStackUnit@val` (`xsd:double`, greater than 0) | `PictureOptions.StackUnit` | Absent: 1. Used with `stackScale` |

**Table 5.6.2: `c:dLbls` and `c:dLbl`.** The members exist on both `DataLabelSettings` and `DataLabel`. A null member is not declared and inherits from the next level (point, series, group; section 6.1).

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:dLbls/c:dLbl` | `DataLabelSettings.Labels` | Series level only, ascending index. `c:dLbl` children of a group-level `c:dLbls` are preserved |
| `c:dLbls/c:delete@val`, `c:dLbl/c:delete@val` | `IsDeleted` | A choice: a deleted level has no other content except `c:dLbl` children (in `c:dLbls`), `c:idx` (in `c:dLbl`) and `c:extLst` |
| `c:dLbl/c:idx@val` | `DataLabel.Index` | Required |
| `c:dLbl/c:layout` | `DataLabel.Layout` (`X`, `Y`, modes) | Width and height come from `c15:layout` (section 5.9). Absent: null |
| `c:dLbl/c:tx` (`c:rich` or `c:strRef`) | `DataLabel.Text` | Absent: null (text built from the show flags) |
| `c:numFmt@formatCode`, `c:numFmt@sourceLinked` | `NumberFormat` (`AxisNumberFormat.FormatCode`, `SourceLinked`) | Absent: null. `sourceLinked` absent: false |
| `c:spPr` | `Format` | Absent: automatic. Callout geometry: `CalloutShape` (section 5.9) |
| `c:txPr` | `TextFormat` | Absent: chart text defaults |
| `c:dLblPos@val` (`bestFit`, `b`, `ctr`, `inBase`, `inEnd`, `l`, `outEnd`, `r`, `t`) | `Position` (`BestFit`, `Bottom`, `Center`, `InsideBase`, `InsideEnd`, `Left`, `OutsideEnd`, `Right`, `Top`) | Absent: null (automatic). Validity per chart type: SR-CHM-053 |
| `c:showLegendKey@val` | `ShowLegendKey` | Absent: null |
| `c:showVal@val` | `ShowValue` | Absent: null |
| `c:showCatName@val` | `ShowCategoryName` | Absent: null. The X value for scatter and bubble series |
| `c:showSerName@val` | `ShowSeriesName` | Absent: null |
| `c:showPercent@val` | `ShowPercentage` | Absent: null. Pie family |
| `c:showBubbleSize@val` | `ShowBubbleSize` | Absent: null. Bubble series |
| `c:separator` (`xsd:string`) | `Separator` | Absent: null. Text kept verbatim, whitespace included |
| `c:dLbls/c:showLeaderLines@val` | `DataLabelSettings.ShowLeaderLines` | Pie family. Other chart types use the c15 extension (section 5.9) |
| `c:dLbls/c:leaderLines` | `DataLabelSettings.LeaderLines` | `CT_ChartLines`. Pie family |
| `c:dLbls/c:extLst`, `c:dLbl/c:extLst` | section 5.9 | |

**Table 5.6.3: `c:trendline`.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:name` (`xsd:string`) | `Trendline.Name` | Absent: null (automatic name such as "Linear (North)") |
| `c:spPr` | `Trendline.Format` | Absent: automatic |
| `c:trendlineType@val` (`exp`, `linear`, `log`, `movingAvg`, `poly`, `power`) | `Trendline.Type` (`Exponential`, `Linear`, `Logarithmic`, `MovingAverage`, `Polynomial`, `Power`) | Element required. `val` default `linear` |
| `c:order@val` (`ST_Order`, 2..6) | `Trendline.Order` | Polynomial only. `val` default 2 |
| `c:period@val` (`ST_Period`, 2..255) | `Trendline.Period` | Moving average only. `val` default 2 |
| `c:forward@val` (`xsd:double`) | `Trendline.Forward` | Absent: 0. In X-axis units |
| `c:backward@val` (`xsd:double`) | `Trendline.Backward` | Absent: 0 |
| `c:intercept@val` (`xsd:double`) | `Trendline.Intercept` | Absent: null. Exponential, linear and polynomial trendlines |
| `c:dispRSqr@val` | `Trendline.DisplayRSquared` | Absent: false |
| `c:dispEq@val` | `Trendline.DisplayEquation` | Absent: false |
| `c:trendlineLbl` (`c:layout`, `c:tx`, `c:numFmt`, `c:spPr`, `c:txPr`, `c:extLst`) | `Trendline.Label` (`TrendlineLabel.Layout`, `Text`, `NumberFormat`, `Format`, `TextFormat`) | Absent: null. Shown when an equation or R² is displayed |
| `c:extLst` | preserved | |

**Table 5.6.4: `c:errBars`.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:errDir@val` (`x`, `y`) | `ErrorBars.Direction` (`X`, `Y`) | Absent: `Y` |
| `c:errBarType@val` (`both`, `minus`, `plus`) | `ErrorBars.Type` (`Both`, `Minus`, `Plus`) | Element required. `val` default `both` |
| `c:errValType@val` (`cust`, `fixedVal`, `percentage`, `stdDev`, `stdErr`) | `ErrorBars.ValueType` (`Custom`, `Fixed`, `Percentage`, `StandardDeviation`, `StandardError`) | Element required. `val` default `fixedVal` |
| `c:noEndCap@val` | `ErrorBars.NoEndCap` | Absent: true (table 5.14.1, SR-CHM-130). `c:val` is not written for the standard error unless it was read or set, as in PowerPoint |
| `c:plus`, `c:minus` | `ErrorBars.Plus`, `ErrorBars.Minus` | `cust` only. Section 5.5 |
| `c:val@val` (`xsd:double`) | `ErrorBars.Value` | Absent: 0. Amount for `fixedVal`, `percentage` and `stdDev` |
| `c:spPr` | `ErrorBars.Format` | Absent: automatic |
| `c:extLst` | preserved | |

**Table 5.6.5: up/down bars and chart lines.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:upDownBars/c:gapWidth@val` (`ST_GapAmount`, 0..500) | `UpDownBars.GapWidth` | `val` default 150 |
| `c:upDownBars/c:upBars/c:spPr` | `UpDownBars.UpBars` | Absent: automatic |
| `c:upDownBars/c:downBars/c:spPr` | `UpDownBars.DownBars` | Absent: automatic |
| `c:upDownBars/c:extLst` | preserved | |
| `c:dropLines`, `c:hiLowLines`, `c:serLines`, `c:leaderLines`, `c:majorGridlines`, `c:minorGridlines` (`CT_ChartLines`: `c:spPr`) | `ChartLines.Format` of the owning member | The element's presence creates the `ChartLines`. Absent `c:spPr`: automatic line |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CHM-050 | `c:dPt` MUST map to `DataPointFormat` keyed by `c:idx` as table 5.6.1 states; a `c:dPt` with no child other than `c:idx` MUST be dropped on read (invariant 4 of section 3.21), a repeated index MUST keep the first element with PS1602, and the writer MUST write point formats in ascending index with children in the schema order `c:idx`, `c:invertIfNegative`, `c:marker`, `c:bubble3D`, `c:explosion`, `c:spPr`, `c:pictureOptions`, `c:extLst`. | P0 | M4 | R |
| SR-CHM-051 | `c:marker` (`CT_Marker`) MUST map `c:symbol`, `c:size` and `c:spPr` to `Marker` with the tokens and range of table 5.6.1, sizes outside 2..72 clamped with PS1602; `c:pictureOptions` MUST map to `PictureOptions`, with a `c:pictureStackUnit` not greater than 0 replaced by 1 with PS1602, and MUST be written in the schema order `c:applyToFront`, `c:applyToSides`, `c:applyToEnd`, `c:pictureFormat`, `c:pictureStackUnit`. | P0 | M4 | R, U |
| SR-CHM-052 | `c:dLbls` and `c:dLbl` MUST map to `DataLabelSettings` and `DataLabel` as table 5.6.2 states, each shared element to its nullable member and the `c:delete` choice to `IsDeleted`; the writer MUST write `c:dLbl` children first in ascending index, then either `c:delete` or the shared elements in the order `c:numFmt`, `c:spPr`, `c:txPr`, `c:dLblPos`, `c:showLegendKey`, `c:showVal`, `c:showCatName`, `c:showSerName`, `c:showPercent`, `c:showBubbleSize`, `c:separator`, `c:showLeaderLines`, `c:leaderLines`, then `c:extLst` (a `c:dLbl` puts `c:idx`, `c:layout` and `c:tx` before them and has no leader-line elements). | P0 | M4 | R, C |
| SR-CHM-053 | `c:dLblPos` MUST be read for every chart type; a position not in `ChartTypeTraits.AllowedLabelPositions` of the series' chart type MUST be kept as declared, ignored by effective values and reported with PS1617, and the writer MUST NOT write it, because PowerPoint does not open such files (observed). | P0 | M4 | U, R |
| SR-CHM-054 | `c:dLbl/c:tx/c:rich` MUST map to `DataLabel.Text` as a [11](11-text-model.md) text body whose `a:fld` runs of type `VALUE`, `SERIESNAME`, `CATEGORYNAME`, `PERCENTAGE`, `BUBBLESIZE`, `CELLRANGE` and `CELLREF` map to `DataLabelField` members `Value`, `SeriesName`, `CategoryName`, `Percentage`, `BubbleSize`, `CellRange` and `CellReference` (tokens to be verified by T16.16.01 observation, other tokens kept raw); field `id` GUIDs MUST be preserved, and a new field run MUST get a GUID derived deterministically from the chart part name, series index, point index and field position. | P1 | M4 | R, U |
| SR-CHM-055 | `c:trendline` MUST map to `Trendline` as table 5.6.3 states, with `c:order` and `c:period` outside their ranges clamped with PS1602; the writer MUST write `c:order` only for polynomial trendlines and `c:period` only for moving-average trendlines (or when read), `c:intercept` only when set, and `c:dispRSqr` and `c:dispEq` always, as Office does (observed). | P0 | M4 | R |
| SR-CHM-056 | `c:errBars` MUST map to `ErrorBars` as table 5.6.4 states, with absent `c:errDir` read as `Y` and at most one element per direction (a later one in the same direction preserved with PS1602); `c:upDownBars` and the `CT_ChartLines` elements MUST map as table 5.6.5 states; the writer MUST write `c:errDir` for area, scatter and bubble series and whenever it was read, and MUST omit it for bar and line series otherwise. | P0 | M4 | R |

### 5.7 Axes

The four axis elements share the `EG_AxShared` group (table 5.7.1). Kind-specific children follow it (table 5.7.2).

**Table 5.7.1: shared axis children, in schema order.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:axId@val` | `ChartAxis.Id` | Required. Unique within the chart (SR-CHM-060) |
| `c:scaling` | `ChartAxis.Scaling` | Required. Table 5.7.3 |
| `c:delete@val` | `ChartAxis.IsDeleted` | Absent: false. Always written |
| `c:axPos@val` (`b`, `l`, `r`, `t`) | `ChartAxis.Position` (`Bottom`, `Left`, `Right`, `Top`) | Required. Where the axis is drawn also depends on the crossing settings ([17](17-charts-rendering.md)) |
| `c:majorGridlines` | `ChartAxis.MajorGridlines` | Absent: null (no gridlines). Table 5.6.5 |
| `c:minorGridlines` | `ChartAxis.MinorGridlines` | Absent: null |
| `c:title` | `ChartAxis.Title` | Absent: null. Section 5.8 |
| `c:numFmt@formatCode`, `c:numFmt@sourceLinked` | `ChartAxis.NumberFormat` | Absent: null (source-linked General). `sourceLinked` absent: false |
| `c:majorTickMark@val` (`cross`, `in`, `none`, `out`) | `ChartAxis.MajorTickMark` (`Cross`, `Inside`, `None`, `Outside`) | `val` default `cross`. Element absent: table 5.14.1 |
| `c:minorTickMark@val` | `ChartAxis.MinorTickMark` | As `c:majorTickMark` |
| `c:tickLblPos@val` (`high`, `low`, `nextTo`, `none`) | `ChartAxis.TickLabelPosition` (`High`, `Low`, `NextTo`, `None`) | Absent and `val` default: `NextTo` |
| `c:spPr` | `ChartAxis.Format` | Absent: automatic axis line |
| `c:txPr` | `ChartAxis.TextFormat`; `TickLabelRotation` from `a:bodyPr@rot` | Absent: chart text defaults. Section 5.8 |
| `c:crossAx@val` | `ChartAxis.CrossAxis` | Required. The ID of the perpendicular axis |
| `c:crosses@val` (`autoZero`, `max`, `min`) | `ChartAxis.Crosses` (`AutoZero`, `Maximum`, `Minimum`) | A choice with `c:crossesAt`. Both absent: `AutoZero`. `val` required |
| `c:crossesAt@val` (`xsd:double`) | `ChartAxis.CrossesAt` and `Crosses = Value` | In the units of the cross axis |

**Table 5.7.2: kind-specific axis children.** They follow the shared children in the order listed for each element: `c:catAx`: `c:auto`, `c:lblAlgn`, `c:lblOffset`, `c:tickLblSkip`, `c:tickMarkSkip`, `c:noMultiLvlLbl`, `c:extLst`. `c:dateAx`: `c:auto`, `c:lblOffset`, `c:baseTimeUnit`, `c:majorUnit`, `c:majorTimeUnit`, `c:minorUnit`, `c:minorTimeUnit`, `c:extLst`. `c:serAx`: `c:tickLblSkip`, `c:tickMarkSkip`, `c:extLst`. `c:valAx`: `c:crossBetween`, `c:majorUnit`, `c:minorUnit`, `c:dispUnits`, `c:extLst`.

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:auto@val` (category and date axes) | `ChartAxis.AutoCategoryKind` | Absent: true (table 5.14.1). Lets the application choose a date axis for date categories (section 6.8) |
| `c:lblAlgn@val` (`ctr`, `l`, `r`; category axes) | `ChartAxis.LabelAlignment` (`Center`, `Left`, `Right`) | Absent: `Center`. `val` required |
| `c:lblOffset@val` (`ST_LblOffset`, 0..1000; category and date axes) | `ChartAxis.LabelOffset` | `val` default 100 (percent of the default distance) |
| `c:tickLblSkip@val` (`ST_Skip`, at least 1; category and series axes) | `ChartAxis.TickLabelSkip` | Absent: null (automatic) |
| `c:tickMarkSkip@val` (`ST_Skip`; category and series axes) | `ChartAxis.TickMarkSkip` | Absent: null (automatic) |
| `c:noMultiLvlLbl@val` (category axes) | `ChartAxis.NoMultiLevelLabels` | Absent: true |
| `c:baseTimeUnit@val` (`days`, `months`, `years`; date axes) | `ChartAxis.BaseTimeUnit` (`Days`, `Months`, `Years`) | Absent: null (automatic). `val` default `days` |
| `c:majorUnit@val` (`ST_AxisUnit`, greater than 0; date and value axes) | `ChartAxis.MajorUnit` | Absent: null (automatic). Date axes: in `MajorTimeUnit` units |
| `c:majorTimeUnit@val` (date axes) | `ChartAxis.MajorTimeUnit` | Absent: null. `val` default `days` |
| `c:minorUnit@val` (date and value axes) | `ChartAxis.MinorUnit` | Absent: null |
| `c:minorTimeUnit@val` (date axes) | `ChartAxis.MinorTimeUnit` | Absent: null. `val` default `days` |
| `c:crossBetween@val` (`between`, `midCat`; value axes) | `ChartAxis.CrossBetween` (`Between`, `MidpointOfCategory`) | Absent: null (effective value by chart type, section 6.1). `val` required |
| `c:dispUnits` (value axes) | `ChartAxis.DisplayUnits` | Absent: null. Table 5.7.3 |
| `c:extLst` | preserved | |

**Table 5.7.3: `c:scaling` and `c:dispUnits`.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:scaling/c:logBase@val` (`ST_LogBase`, 2..1000) | `AxisScaling.LogBase` | Absent: null (linear scale) |
| `c:scaling/c:orientation@val` (`minMax`, `maxMin`) | `AxisScaling.Orientation` (`MinMax`, `MaxMin`) | Absent and `val` default: `MinMax` |
| `c:scaling/c:max@val` | `AxisScaling.Maximum` | Absent: null (automatic) |
| `c:scaling/c:min@val` | `AxisScaling.Minimum` | Absent: null (automatic) |
| `c:scaling/c:extLst` | preserved | |
| `c:dispUnits/c:custUnit@val` (`xsd:double`, greater than 0) | `DisplayUnits.Custom` | A choice with `c:builtInUnit` |
| `c:dispUnits/c:builtInUnit@val` (`hundreds`, `thousands`, `tenThousands`, `hundredThousands`, `millions`, `tenMillions`, `hundredMillions`, `billions`, `trillions`) | `DisplayUnits.BuiltIn` (`BuiltInDisplayUnit`, same order) | `val` default `thousands` |
| `c:dispUnits/c:dispUnitsLbl` (`c:layout`, `c:tx`, `c:spPr`, `c:txPr`) | `DisplayUnits.Label` (a `ChartTitle` without overlay) and `DisplayUnits.ShowLabel` | `ShowLabel` is true exactly when the element is present. Absent `c:tx`: automatic text ("Thousands" and so on, [17](17-charts-rendering.md) `ChartStrings`) |
| `c:dispUnits/c:extLst` | preserved | |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CHM-060 | `c:catAx`, `c:valAx`, `c:dateAx` and `c:serAx` MUST map to `ChartAxis` with `Kind` `Category`, `Value`, `Date` and `Series` and the members of tables 5.7.1 to 5.7.3, and MUST be written with the shared children in the order of table 5.7.1 followed by the children table 5.7.2 lists for the element; `ChartAxis.Role` MUST be derived from the groups that reference the axis (section 6.5), and an axis ID used by two axes MUST be reported with PS1604, references resolving to the first of them. | P0 | M4 | R, C |
| SR-CHM-061 | `c:scaling` MUST map to `AxisScaling` as table 5.7.3 states, with `c:logBase` outside 2..1000 clamped with PS1602 and a `c:min` that is not below `c:max` kept as declared, treated as automatic by effective values and reported with PS1602; the writer MUST always write `c:scaling` with `c:orientation`, as Office does (observed), in the order `c:logBase`, `c:orientation`, `c:max`, `c:min`, `c:extLst`. | P0 | M4 | R, U |
| SR-CHM-062 | `c:crossAx` MUST resolve to `CrossAxis` by ID, a missing target being reported with PS1604 and repaired as section 6.5 states; the choice of `c:crosses` or `c:crossesAt` MUST map to `Crosses` and `CrossesAt`, `c:crossesAt` meaning `Crosses = Value`, and the writer MUST write `c:crosses` unless `Crosses` is `Value`; `c:crossBetween`, `c:majorUnit` and `c:minorUnit` MUST map to their members, a unit that is not greater than 0 being ignored with PS1602. | P0 | M4 | R, U |
| SR-CHM-063 | `c:dispUnits` MUST map the choice `c:custUnit` or `c:builtInUnit` and the optional `c:dispUnitsLbl` to `DisplayUnits` as table 5.7.3 states; `ChartAxis.TickLabelRotation` MUST map to `c:txPr/a:bodyPr@rot` within -90..90 degrees, where `-60000000`, which Office writes for automatic rotation, maps to null (observed); a null rotation MUST be written as it was read (no `rot`, or `-60000000`) and as `-60000000` for new axes. | P0 | M4 | R, U |
| SR-CHM-064 | `ChartAxis.SetCategoryKind` MUST switch the element written between `c:catAx` and `c:dateAx`, keeping the shared children, `c:auto` and `c:lblOffset`, and keeping in the model, unwritten, the children only the other kind allows (`c:lblAlgn`, `c:tickLblSkip`, `c:tickMarkSkip` and `c:noMultiLvlLbl` for category axes; `c:baseTimeUnit`, `c:majorUnit`, `c:majorTimeUnit`, `c:minorUnit` and `c:minorTimeUnit` for date axes), so that switching back restores them; `c:lblOffset` and the skips outside their ranges MUST be clamped with PS1602. | P1 | M4 | R, U |

### 5.8 Titles, legend, layout and text

**Table 5.8.1: `c:title`** (chart title in `c:chart`, axis titles in the axis elements).

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:tx` | `ChartTitle.Text` | Absent: null, automatic text (section 6.7). `c:rich` or `c:strRef` (section 5.5) |
| `c:layout` | `ChartTitle.Layout` | Absent or empty: null (automatic position) |
| `c:overlay@val` | `ChartTitle.Overlay` | Absent: false. Always written |
| `c:spPr` | `ChartTitle.Format` | Absent: automatic (no fill, no line) |
| `c:txPr` | `ChartTitle.TextFormat` | Absent: chart text defaults. Applies to automatic and referenced text; rich text carries its own run properties |
| `c:extLst` | preserved | |

**Table 5.8.2: `c:legend`.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:legendPos@val` (`b`, `tr`, `l`, `r`, `t`) | `Legend.Position` (`Bottom`, `TopRight`, `Left`, `Right`, `Top`) | Absent and `val` default: `Right`. Always written |
| `c:legendEntry` | `Legend.Overrides` | Ascending index on write |
| `c:legendEntry/c:idx@val` | `LegendEntry.Index` | Required. Entry index, not series index (section 6.6) |
| `c:legendEntry/c:delete@val` | `LegendEntry.IsDeleted` | A choice with `c:txPr` |
| `c:legendEntry/c:txPr` | `LegendEntry.TextFormat` | |
| `c:legendEntry/c:extLst` | preserved | |
| `c:layout` | `Legend.Layout` | Absent or empty: null |
| `c:overlay@val` | `Legend.Overlay` | Absent: false. Always written |
| `c:spPr` | `Legend.Format` | Absent: automatic |
| `c:txPr` | `Legend.TextFormat` | Absent: chart text defaults |
| `c:extLst` | preserved | |

**Table 5.8.3: `c:layout` and `c:manualLayout`** (plot area, titles, legend, data labels, trendline labels, display-units labels).

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:layout` (`c:manualLayout`, `c:extLst`) | `Layout` of the owner | Absent, empty or without `c:manualLayout`: null (automatic) |
| `c:layoutTarget@val` (`inner`, `outer`) | `ManualLayout.Target` (`Inner`, `Outer`) | Absent and `val` default: `Outer`. Plot area only: `inner` positions the area bounded by the axes, `outer` the area including tick labels |
| `c:xMode@val`, `c:yMode@val` (`edge`, `factor`) | `ManualLayout.XMode`, `YMode` (`Edge`, `Factor`) | Absent: `Factor`. `edge`: `x` and `y` are the left and top positions as fractions of the chart space. `factor`: offsets from the automatic position as fractions of the chart space |
| `c:wMode@val`, `c:hMode@val` | `ManualLayout.WidthMode`, `HeightMode` | Absent: `Factor`. `edge`: `w` and `h` are the right and bottom positions. `factor`: width and height as fractions of the chart space |
| `c:x@val`, `c:y@val`, `c:w@val`, `c:h@val` (`xsd:double`) | `ManualLayout.X`, `Y`, `Width`, `Height` | Absent: null (that coordinate is automatic) |
| `c:manualLayout/c:extLst`, `c:layout/c:extLst` | preserved | |

**Table 5.8.4: chart text.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:txPr/a:bodyPr` | `ChartTextFormat.Body` | Through [11](11-text-model.md). `rot="-60000000"` means automatic rotation (SR-CHM-063) |
| `c:txPr/a:lstStyle` | preserved | |
| `c:txPr/a:p` (first)`/a:pPr` | `ChartTextFormat.Paragraph` | |
| `c:txPr/a:p` (first)`/a:pPr/a:defRPr` | `ChartTextFormat.DefaultRun` | The text properties of the element |
| `a:endParaRPr` of the first paragraph, later `a:p`, any `a:r` | preserved | Office writes `a:endParaRPr lang` (observed) |
| `c:rich` (`a:bodyPr`, `a:lstStyle`, `a:p`+) | `ChartText.Rich` (`TextBody`) | Full [11](11-text-model.md) text body, field runs included (SR-CHM-054) |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CHM-070 | `c:title` MUST map as table 5.8.1 states for the chart title and the axis titles, an absent `c:tx` meaning automatic text (section 6.7); the writer MUST write `c:tx`, `c:layout`, `c:overlay`, `c:spPr`, `c:txPr` and `c:extLst` in that order, `c:overlay` always present. | P0 | M4 | R |
| SR-CHM-071 | `c:legend` MUST map as table 5.8.2 states, `c:legendEntry` elements forming `Legend.Overrides` by entry index (section 6.6); an entry index outside the effective entry list MUST be kept, ignored and reported with PS1624; the writer MUST write `c:legendPos`, the overrides in ascending index, `c:layout`, `c:overlay`, `c:spPr`, `c:txPr` and `c:extLst` in that order, `c:legendPos` and `c:overlay` always present. | P0 | M4 | R, U |
| SR-CHM-072 | `c:layout/c:manualLayout` MUST map to `ManualLayout` as table 5.8.3 states, `c:layoutTarget` being ignored outside the plot area; an empty `c:layout` MUST map to a null `Layout` and be re-emitted where it was read, and the writer MUST write `c:layoutTarget` and the four modes only when they were read or differ from `outer` and `factor`, and `c:x`, `c:y`, `c:w` and `c:h` only when not null. | P0 | M4 | R |
| SR-CHM-073 | `c:txPr` MUST map to `ChartTextFormat` and `c:rich` to a [11](11-text-model.md) `TextBody` as table 5.8.4 states; the writer MUST write `a:bodyPr`, `a:lstStyle` and at least one `a:p` in every `c:txPr` and `c:rich`, as the schema requires and PowerPoint needs to open the chart without repair, and MUST re-emit preserved paragraph content after the first paragraph's properties. | P0 | M4 | R, C |

### 5.9 Office extensions

Office 2010 and later store chart features that ECMA-376 does not define in `c:extLst/c:ext` elements, and the chart style in `mc:AlternateContent`. Table 5.9 lists the extensions PowerSharp maps or deliberately preserves. T16.11.01 checked its URIs and host elements against [MS-ODRAWXML] (change page of 2026-10-08).

**Table 5.9: chart extensions.**

| Extension element | Namespace | Host element | Extension URI | Model member |
|---|---|---|---|---|
| `c14:style@val` | `c14` | `c:chartSpace`, inside `mc:AlternateContent` (no `c:ext`) | none | `Chart.Style` (SR-CHM-021) |
| `c14:invertSolidFillFmt` (child `c14:spPr`) | `c14` | `c:ser` of bar and bubble series | `{6F2FDCE9-48DA-4B69-8628-5D25D57E5C99}` | `ChartSeries.InvertedFillColor` |
| `c14:pivotOptions` (`c14:dropZoneFilter`, `c14:dropZoneCategories`, `c14:dropZoneData`, `c14:dropZoneSeries`, `c14:dropZonesVisible`) | `c14` | `c:chartSpace` | `{781A3756-C4B2-4CAC-9D66-4F8BD8637D16}` | preserved |
| `c15:datalabelsRange` (`c15:f`, `c15:dlblRangeCache`) | `c15` | `c:ser` | `{02D57815-91ED-43cb-92C2-25804820EDAC}` | `DataLabelSettings.ValueFromCellsRange` of the series |
| `c15:filteredSeriesTitle` (`c15:tx`) | `c15` | `c:ser` | `{02D57815-91ED-43cb-92C2-25804820EDAC}` | preserved |
| `c15:filteredCategoryTitle` (`c15:cat`) | `c15` | `c:ser` | `{02D57815-91ED-43cb-92C2-25804820EDAC}` | preserved |
| `c15:categoryFilterExceptions` (`c15:categoryFilterException`: `c15:sqref`, `c15:spPr`, `c15:explosion`, `c15:invertIfNegative`, `c15:bubble3D`, `c15:marker`, `c15:dLbl`) | `c15` | `c:ser` | `{02D57815-91ED-43cb-92C2-25804820EDAC}` | preserved |
| `c15:filteredBarSeries`, `c15:filteredLineSeries`, `c15:filteredAreaSeries`, `c15:filteredPieSeries`, `c15:filteredRadarSeries`, `c15:filteredScatterSeries`, `c15:filteredBubbleSeries`, `c15:filteredSurfaceSeries` (each holding one `c15:ser`) | `c15` | the chart-group element of the matching kind (3D groups use the 2D names, stock groups `c15:filteredLineSeries`) | `{02D57815-91ED-43cb-92C2-25804820EDAC}` | `ChartSeries` with `IsFiltered = true` (SR-CHM-037) |
| `c15:fullRef`, `c15:levelRef`, `c15:formulaRef` (each `c15:sqref`) | `c15` | `c:strRef`, `c:numRef`, `c:multiLvlStrRef` | `{02D57815-91ED-43cb-92C2-25804820EDAC}` | preserved (SR-CHM-082) |
| `c15:layout` (child `c:manualLayout`) | `c15` | `c:dLbl` | `{CE6537A1-D6FC-4f65-9D91-7224C49458BB}` | `DataLabel.Layout` `Width` and `Height` |
| `c15:dlblFieldTable` (`c15:dlblFTEntry`: `c15:txfldGUID`, `c15:f`, `c15:dlblFieldTableCache`) | `c15` | `c:dLbl` | `{CE6537A1-D6FC-4f65-9D91-7224C49458BB}` | cell references of the `CELLREF` fields of `DataLabel.Text` |
| `c15:showDataLabelsRange@val` | `c15` | `c:dLbls`, `c:dLbl` | `{CE6537A1-D6FC-4f65-9D91-7224C49458BB}` | `ShowValueFromCells` |
| `c15:spPr` (callout geometry `a:prstGeom`) | `c15` | `c:dLbls`, `c:dLbl` | `{CE6537A1-D6FC-4f65-9D91-7224C49458BB}` | `CalloutShape` |
| `c15:showLeaderLines@val`, `c15:leaderLines` | `c15` | `c:dLbls` outside the pie family | `{CE6537A1-D6FC-4f65-9D91-7224C49458BB}` | `DataLabelSettings.ShowLeaderLines`, `LeaderLines` |
| `c16:uniqueId@val` | `c16` | `c:ser`; also `c:dPt` and `c:dLbl` | `{C3380CC4-5D6E-409C-BE32-E72D297353CC}` | `ChartSeries.UniqueId`; preserved on points and labels |
| `c16:pivotOptions16` (`c16:showExpandCollapseFieldButtons`) | `c16` | `c:chartSpace` | `{E28EC0CA-F0BB-4C9C-879D-F8772B89E7AC}` | preserved |
| `c15:pivotSource` | `c15` | `c:chartSpace` | `{723BEF56-08C2-4564-9609-F4CBC75E7E54}` | preserved |
| `c15:numFmt` | `c15` | the axes | `{F40574EE-89B7-4290-83BB-5DA773EAF853}` | preserved |
| `c15:autoCat` | `c15` | `c:strLit` | `{E218EAE0-A670-482B-9A64-EF95B99D9540}` | preserved |
| `c16r3:dataDisplayOptions16` (child `c16r3:dispNaAsBlank@val`) | `c16r3` | `c:chart` | `{56B9EC1D-385E-4148-901F-78D8002777C0}` | `Chart.DisplayNotAvailableAsBlank` |
| any element in the `c16r2` namespace (`http://schemas.microsoft.com/office/drawing/2015/06/chart`) | `c16r2` | as read | as read | preserved |
| `p15:chartTrackingRefBased@val` | `p15` | `p:presentationPr` (presentation properties part) | `{FD5EFAAD-0ECE-453E-9831-46B23BE46B34}` | `Presentation.ChartPropertiesFollowDataPoint`: chart formatting and labels follow data points by reference rather than by index |
| any other `c:ext` | as read | as read | as read | preserved verbatim |

Children of one extension are read in any order and written in the order read. New children are written in the order of the table rows, except in the c15 data-label extension, whose children are written in the order `c15:tx`, `c15:spPr`, `c15:layout`, `c15:dlblFieldTable`, `c15:xForSave`, `c15:showDataLabelsRange`, `c15:showLeaderLines`, `c15:leaderLines` (the order of [MS-ODRAWXML]; PowerPoint 16.0 build 20625 writes the ones it uses in this order).

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CHM-080 | Every `c:extLst` MUST be read as an ordered list of `c:ext`; a `c:ext` whose host and `uri` match table 5.9 (URIs compared ignoring case and braces, FR-PPTX-103) MUST be handed to its mapping, and every other `c:ext` MUST be preserved verbatim with the namespace declarations it needs (FR-ARC-020); the writer MUST keep extensions in the order read (FR-PPTX-104), write the URIs of table 5.9 in the spelling shown there and append new extensions in table order. | P0 | M4 | R, U |
| SR-CHM-081 | `c14:invertSolidFillFmt/c14:spPr` MUST map the color of its solid fill to `ChartSeries.InvertedFillColor`, other shape properties in it being preserved; the writer MUST write the extension when `InvertIfNegative` is true and `InvertedFillColor` is set, or when it was read, and MUST NOT create it otherwise. | P1 | M4 | R |
| SR-CHM-082 | The c15 series extension MUST map `c15:datalabelsRange` (`c15:f` and `c15:dlblRangeCache`) to `DataLabelSettings.ValueFromCellsRange` as `ChartValues` of dimension `DataLabelRange` with the cache rules of section 5.5, and MUST preserve `c15:filteredSeriesTitle`, `c15:filteredCategoryTitle` and `c15:categoryFilterExceptions`; `c15:fullRef`, `c15:levelRef` and `c15:formulaRef` MUST be preserved, and MUST be dropped when the reference that holds them is edited because they then describe a stale range. | P1 | M4 | R |
| SR-CHM-083 | The c15 data-label extension MUST map `c15:showDataLabelsRange` to `ShowValueFromCells`, `c15:showLeaderLines` and `c15:leaderLines` to `ShowLeaderLines` and `LeaderLines` outside the pie family, `c15:spPr/a:prstGeom@prst` to `CalloutShape`, `c15:layout/c:manualLayout` `c:w` and `c:h` to the label's `Layout.Width` and `Layout.Height`, and `c15:dlblFieldTable` entries to the cell references of `CELLREF` fields; the writer MUST write leader lines of pie-family groups as `c:showLeaderLines` and `c:leaderLines` and those of other groups in the extension. | P1 | M4 | R |
| SR-CHM-084 | `c16:uniqueId@val` MUST map to `ChartSeries.UniqueId` on series and be preserved on points and labels, and MUST be written for new series with the deterministic value of FR-CHM-044; `c16r3:dispNaAsBlank@val` MUST map to `Chart.DisplayNotAvailableAsBlank`; `c14:pivotOptions`, `c16:pivotOptions16` and all `c16r2` content MUST be preserved; `p15:chartTrackingRefBased@val` ([21](21-pptx-io.md) §5.6) MUST map to `Presentation.ChartPropertiesFollowDataPoint`. | P1 | M4 | R |
| SR-CHM-085 | The understood set of [06](06-packaging.md) §6.8 MUST include from M4 the `c14`, `c15`, `c16`, `cs` and `cx` namespaces and the chartex namespaces `cx1` to `cx8` of table 5.2.2 (that the later chartex namespaces carry no construct PowerSharp does not model is to be verified in T16.11.01, [21](21-pptx-io.md) §6.3), while `c16r2` and `c16r3` content is reached only through extension lists; the writer MUST declare an extension namespace on the `c:ext` element that uses it and the `c14` namespace on the style's `mc:Choice`, as Office does, and not on the part root. Kept elements and `mc:AlternateContent` blocks MUST carry the declarations that they need themselves, and a declaration that is in scope already MUST NOT be repeated, so that a changed chart has the same bytes from the first save on (FR-CHM-414). | P0 | M4 | R, U |

### 5.10 Chart style and color style parts

The chart style part (`cs:chartStyle`) records the formatting Office applies to chart elements when they are added or reset. The color style part (`cs:colorStyle`) records the automatic color sequence and its variations (section 6.2). Both are defined in [MS-ODRAWXML] in the namespace `http://schemas.microsoft.com/office/drawing/2012/chartStyle`. Their content is team-mapped from that specification; built-in Office style definitions are not reproduced.

**Table 5.10.1: `cs:chartStyle` entries, in schema order** (to be verified in T16.11.01).

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `cs:chartStyle@id` (`xsd:unsignedInt`) | `ChartStylePart.Id` | Required |
| `cs:axisTitle` | `ChartStyleElement.AxisTitle` | |
| `cs:categoryAxis` | `ChartStyleElement.CategoryAxis` | |
| `cs:chartArea` | `ChartStyleElement.ChartArea` | |
| `cs:dataLabel` | `ChartStyleElement.DataLabel` | |
| `cs:dataLabelCallout` | `ChartStyleElement.DataLabelCallout` | Optional |
| `cs:dataPoint` | `ChartStyleElement.DataPoint` | |
| `cs:dataPoint3D` | `ChartStyleElement.DataPoint3D` | |
| `cs:dataPointLine` | `ChartStyleElement.DataPointLine` | |
| `cs:dataPointMarker` | `ChartStyleElement.DataPointMarker` | |
| `cs:dataPointMarkerLayout` (`symbol`, `size`) | `ChartStyleElement.DataPointMarkerLayout`, `ChartStyleEntry.MarkerLayout` | Optional. `symbol` uses the `c:symbol` tokens; `size` 2..72 |
| `cs:dataPointWireframe` | `ChartStyleElement.DataPointWireframe` | |
| `cs:dataTable` | `ChartStyleElement.DataTable` | |
| `cs:downBar` | `ChartStyleElement.DownBar` | |
| `cs:dropLine` | `ChartStyleElement.DropLine` | |
| `cs:errorBar` | `ChartStyleElement.ErrorBar` | |
| `cs:floor` | `ChartStyleElement.Floor` | |
| `cs:gridlineMajor` | `ChartStyleElement.GridlineMajor` | |
| `cs:gridlineMinor` | `ChartStyleElement.GridlineMinor` | |
| `cs:hiLoLine` | `ChartStyleElement.HighLowLine` | |
| `cs:leaderLine` | `ChartStyleElement.LeaderLine` | |
| `cs:legend` | `ChartStyleElement.Legend` | The member formats the legend as a whole |
| `cs:plotArea` | `ChartStyleElement.PlotArea` | |
| `cs:plotArea3D` | `ChartStyleElement.PlotArea3D` | |
| `cs:seriesAxis` | `ChartStyleElement.SeriesAxis` | |
| `cs:seriesLine` | `ChartStyleElement.SeriesLine` | |
| `cs:title` | `ChartStyleElement.Title` | |
| `cs:trendline` | `ChartStyleElement.Trendline` | |
| `cs:trendlineLabel` | `ChartStyleElement.TrendlineLabel` | |
| `cs:upBar` | `ChartStyleElement.UpBar` | |
| `cs:valueAxis` | `ChartStyleElement.ValueAxis` | |
| `cs:wall` | `ChartStyleElement.Wall` | |
| `cs:extLst` | preserved | |

**Table 5.10.2: content of a style entry (`CT_StyleEntry`), in schema order.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `@mods` (list of `allowNoFillOverride`, `allowNoLineOverride`) | `ChartStyleEntry.Modifiers` | Absent: none. Lets an explicit no-fill or no-line override the style |
| `cs:lnRef@idx` and color | `ChartStyleEntry.LineRef` (`StyleMatrixReference` of [08](08-themes-styles.md)) | Required |
| `cs:lineWidthScale` (`xsd:double`) | `ChartStyleEntry.LineWidthScale` | Absent: null (1) |
| `cs:fillRef@idx` and color | `ChartStyleEntry.FillRef` | Required |
| `cs:effectRef@idx` and color | `ChartStyleEntry.EffectRef` | Required |
| `cs:fontRef@idx` (`major`, `minor`, `none`) and color | `ChartStyleEntry.FontRef` (`FontReference`) | Required |
| `cs:styleClr@val` (`auto` or an index) inside a reference | `ChartStyleEntry.LineStyleColor`, `FillStyleColor`, `EffectStyleColor`, `FontStyleColor` (`ChartStyleColor.Index`, null for `auto`) | The automatic color of the color style part, by series or point (section 6.2) |
| reference `@mods` (`ignoreCSTransforms`) | `ChartStyleColor.IgnoreColorStyleTransforms` | Absent: false |
| `cs:spPr` | `ChartStyleEntry.ShapeProperties` | Absent: null. `phClr` stands for the style color |
| `cs:defRPr` | `ChartStyleEntry.DefaultRun` | Absent: null |
| `cs:bodyPr` | `ChartStyleEntry.Body` | Absent: null |
| `cs:extLst` | preserved | |

**Table 5.10.3: `cs:colorStyle`.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `@meth` (`cycle`, `withinLinear`, `acrossLinear`, `withinLinearReversed`, `acrossLinearReversed`) | `ChartColorStylePart.Method` (`ColorStyleMethod`) | Required. Other tokens are kept raw (`Unknown`) |
| `@id` (`xsd:unsignedInt`) | `ChartColorStylePart.Id` | Required |
| DrawingML color elements (`a:schemeClr`, `a:srgbClr` and the other color choices) | `ChartColorStylePart.Colors` | One or more, in order |
| `cs:variation` (DrawingML color transforms) | `ChartColorStylePart.Variations` | Zero or more, in order. An empty variation leaves the color unchanged |
| `cs:extLst` | preserved | |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CHM-090 | `cs:chartStyle` MUST map `@id` to `ChartStylePart.Id` and each entry element of table 5.10.1 to a `ChartStyleEntry` with the content of table 5.10.2, read in the schema order `cs:lnRef`, `cs:lineWidthScale`, `cs:fillRef`, `cs:effectRef`, `cs:fontRef`, `cs:spPr`, `cs:defRPr`, `cs:bodyPr`, `cs:extLst`, and `cs:dataPointMarkerLayout@symbol` and `@size` to `MarkerLayout`; the writer MUST write entries in the order of table 5.10.1. | P1 | M4 | R |
| SR-CHM-091 | `cs:colorStyle` MUST map `@meth` to `ChartColorStylePart.Method` (unknown tokens kept raw), `@id` to `Id`, the leading color elements to `Colors` and each `cs:variation`, an ordered and possibly empty list of color transforms, to `Variations`, and MUST be written colors first, then variations, then `cs:extLst`. | P1 | M4 | R |
| SR-CHM-092 | Chart style and color style parts MUST be copied verbatim while unchanged; with `ChartSaveOptions.WriteStyleParts = true` the writer MUST also write the style parts a new chart's preset declares (section 6.4), and with `false` it MUST write only the parts that were loaded; a new or changed extended chart that lacks one of the two parts MUST get it in both cases, because PowerPoint 16.0 build 20625 opens no presentation with a chartEx part that lacks one of them, or whose style part lacks an entry of `cs:chartStyle` other than `cs:dataLabelCallout` (measured, T16.14.01); a style part that cannot be parsed MUST be kept unparsed with PS1602 and ignored by effective values. | P1 | M4 | R, U |

### 5.11 Extended charts

The chartEx part (`cx:`, [MS-ODRAWXML]) keeps the data of all series in data blocks and connects each series to a block by ID. Element names, child order and attribute defaults in this section are to be verified in T16.11.01 against the latest [MS-ODRAWXML]; the outline below is the structure PowerSharp maps.

```
cx:chartSpace
├─ cx:chartData: cx:externalData?, cx:data+ (cx:numDim or cx:strDim: cx:f?, cx:nf?, cx:lvl*)
├─ cx:chart: cx:title?, cx:plotArea (cx:plotAreaRegion (cx:plotSurface?, cx:series*), cx:axis*, cx:spPr?), cx:legend?
├─ cx:spPr?, cx:txPr?, cx:clrMapOvr?, cx:fmtOvrs?, cx:printSettings?
└─ cx:extLst?
```

**Table 5.11.1: chart space and data.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `cx:chartData/cx:externalData@r:id` | `Chart.Data` (section 5.12) | The attribute `autoUpdate` maps to `ChartData.AutoUpdate`, absent false. The schema of [MS-ODRAWXML] has it without a prefix; PowerPoint 16.0 build 20625 writes `cx:autoUpdate` and obeys both, so both are read and `cx:autoUpdate` is written |
| `cx:data@id` (`xsd:unsignedInt`) | data block of the series whose `cx:dataId@val` equals it | Required |
| `cx:numDim@type` `val` | `ChartSeries.Values` | Histogram, Pareto, box-and-whisker, waterfall and funnel values |
| `cx:numDim@type` `x`, `y` | `ChartSeries.XValues`, `ChartSeries.YValues` | |
| `cx:numDim@type` `size` | `ChartSeries.Sizes` | Treemap and sunburst sizes |
| `cx:numDim@type` `colorVal` | `ChartSeries.ColorValues` | Region map numeric color values |
| `cx:strDim@type` `cat` | `ChartSeries.Categories` | Hierarchical for treemap and sunburst: one `cx:lvl` per level, the first being the leaf level 0 |
| `cx:strDim@type` `colorStr` | `ChartSeries.ColorValues` | Region map category color values |
| `cx:strDim@type` `entityId` | `ChartSeries.EntityIds` | Region map resolved entity identifiers |
| `cx:f` (text) and `cx:f@dir` (`col`, `row`) | `ChartValues.Formula`; direction kept | `dir` absent: `col` |
| `cx:nf` | preserved (reference of the dimension's name cell) | The series name comes from `cx:tx` |
| `cx:lvl@ptCount` | `ChartValues.PointCount` | Required |
| `cx:lvl@formatCode` (numeric levels) | `ChartValues.FormatCode` | Absent: null (General) |
| `cx:lvl@name` | preserved | Level name, for example the header of a category column |
| `cx:pt@idx` and text content | `ChartValue` at that index and level | Numeric levels: `xsd:double`, invariant culture. Sparse |
| `cx:chart` | table 5.11.2 and table 5.11.6 | Required |
| `cx:spPr` | `Chart.Format` | Absent: automatic |
| `cx:txPr` | `Chart.TextFormat` | Absent: chart text defaults |
| `cx:clrMapOvr` | `Chart.ColorMapOverride` | |
| `cx:fmtOvrs/cx:fmtOvr@idx` (`cx:spPr`) | preserved | Formatting overrides addressed by `cx:series@formatIdx` |
| `cx:printSettings` | preserved | |
| `cx:extLst` | preserved | |

**Table 5.11.2: plot area and series.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `cx:plotArea/cx:plotAreaRegion` | `PlotArea.Groups` (one `ExtendedChartGroup`) | |
| `cx:plotAreaRegion/cx:plotSurface/cx:spPr` | `PlotArea.SurfaceFormat` | Absent: automatic |
| `cx:plotArea/cx:axis` | `PlotArea.Axes` | Table 5.11.5 |
| `cx:plotArea/cx:spPr` | `PlotArea.Format` | Absent: automatic |
| `cx:series@layoutId` (`boxWhisker`, `clusteredColumn`, `funnel`, `paretoLine`, `regionMap`, `sunburst`, `treemap`, `waterfall`) | `ExtendedSeriesSettings.Layout` (`ExtendedSeriesLayout`) | Required. Unknown token: SR-CHM-103 |
| `cx:series@hidden` (`xsd:boolean`) | `ChartSeries.IsFiltered` | Absent: false |
| `cx:series@ownerIdx` (`xsd:unsignedInt`) | link from a `paretoLine` series to its column series | The line's `cx:spPr` becomes `ParetoSettings.LineFormat`; its other content is preserved with the settings |
| `cx:series@uniqueId` | `ChartSeries.UniqueId` | Absent: null |
| `cx:series@formatIdx` (`xsd:unsignedInt`) | `ChartSeries.Index` | Absent: the zero-based series position. Drives automatic colors |
| document order of `cx:series` | `ChartSeries.Order` | |
| `cx:series/cx:tx` (`cx:txData` with `cx:f` and `cx:v`, or `cx:rich`) | `ChartSeries.Name` | `cx:f`: `Reference` with `cx:v` as cached text. `cx:v` alone: `Literal`. `cx:rich`: `Rich` |
| `cx:series/cx:spPr` | `ChartSeries.Format` | |
| `cx:valueColors` (`cx:minColor`, `cx:midColor`, `cx:maxColor`, each a DrawingML color) | `RegionMapSettings.ValueColors` (`ValueColorScale.Min`, `Mid`, `Max`) | Absent: null (automatic gradient) |
| `cx:valueColorPositions@count` (`2` or `3`) with `cx:min`, `cx:mid`, `cx:max` (each `cx:extremeValue`, `cx:number@val` or `cx:percent@val`) | `ValueColorScale.MinPosition`, `MidPosition`, `MaxPosition` (`ColorScalePosition`) | `count` 2: no middle stop. For `cx:number` and `cx:percent` see open question 37 |
| `cx:dataPt` | `ChartSeries.PointFormats` | Table 5.11.6 |
| `cx:dataLabels` | `ChartSeries.DataLabels` | Table 5.11.6 |
| `cx:dataId@val` | data block of the series | Absent in Pareto lines, which use their owner's data |
| `cx:layoutPr` | `ChartSeries.Extended` | Table 5.11.4 |
| `cx:axisId` (text) | `ChartGroup.Axes` of the group, through the series | Zero or more; in the attribute `val`; the text form of the [MS-ODRAWXML] schema is read too, but never written, because PowerPoint refuses it (measured, PowerPoint 16.0 build 20625) |
| `cx:series/cx:extLst` | preserved | |

**Table 5.11.3: chart layout from series layouts.**

| Series layouts | `ExtendedChartLayout` | Settings class |
|---|---|---|
| `clusteredColumn` with `cx:binning`, `cx:aggregation` or neither (automatic binning), no Pareto line | `Histogram` | `HistogramBinning` |
| `clusteredColumn` and a `paretoLine` series whose `ownerIdx` names it | `Pareto` | `ParetoSettings` (`Binning` from the column series, `LineFormat` from the line series) |
| `boxWhisker` | `BoxWhisker` | `BoxWhiskerSettings` |
| `funnel` | `Funnel` | `FunnelSettings` (`GapWidth` is the category axis `CategoryGapWidth`) |
| `regionMap` | `RegionMap` | `RegionMapSettings` |
| `sunburst` | `Sunburst` | `SunburstSettings` |
| `treemap` | `Treemap` | `TreemapSettings` |
| `waterfall` | `Waterfall` | `WaterfallSettings` |

**Table 5.11.4: series layout properties (`cx:layoutPr`).**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `cx:parentLabelLayout@val` (`none`, `banner`, `overlapping`) | `TreemapSettings.ParentLabelLayout` (`None`, `Banner`, `Overlapping`) | Element absent: `Overlapping` (Office default for new treemaps, to be verified by T16.16.01 observation) |
| `cx:regionLabelLayout@val` (`none`, `bestFitOnly`, `showAll`) | `RegionMapSettings.RegionLabels` (`None`, `BestFitOnly`, `ShowAll`) | Element absent: `BestFitOnly` (to be verified by T16.16.01 observation) |
| `cx:visibility@connectorLines` | `WaterfallSettings.ShowConnectorLines` | Attribute absent: true (to be verified by T16.16.01 observation) |
| `cx:visibility@meanLine` | `BoxWhiskerSettings.ShowMeanLine` | Attribute absent: false |
| `cx:visibility@meanMarker` | `BoxWhiskerSettings.ShowMeanMarkers` | Attribute absent: true |
| `cx:visibility@nonoutliers` | `BoxWhiskerSettings.ShowInnerPoints` | Attribute or element absent: true (measured, PowerPoint 16.0 build 20625). A new chart has false and writes it |
| `cx:visibility@outliers` | `BoxWhiskerSettings.ShowOutliers` | Attribute absent: true |
| `cx:aggregation` (empty) | `HistogramBinning.Mode = ByCategory` | A choice with `cx:binning` |
| `cx:binning` | `HistogramBinning.Mode`: `BinWidth` with `cx:binSize`, `BinCount` with `cx:binCount`, `Automatic` with neither | |
| `cx:binning@intervalClosed` (`l`, `r`) | `HistogramBinning.Closure` (`Left`, `Right`) | Absent: `Right` |
| `cx:binning@underflow`, `cx:binning@overflow` (`auto` or `xsd:double`) | `HistogramBinning.Underflow`, `Overflow` (`BinLimit`) | Absent: `BinLimitKind.None`. `auto`: `Automatic`. A number: `Value` |
| `cx:binning/cx:binSize` (text, `xsd:double`, greater than 0) | `HistogramBinning.BinWidth` | Text form read, not written, as for `cx:axisId` |
| `cx:binning/cx:binCount` (text, `xsd:unsignedInt`) | `HistogramBinning.BinCount` | 1..1000; outside: clamped with PS1602. Text form read, not written, as for `cx:axisId` |
| `cx:geography@projectionType` (`mercator`, `miller`, `robinson`, `albers`) | `RegionMapSettings.Projection` | Absent: `Automatic` |
| `cx:geography@viewedRegionType` (`dataOnly`, `postalCode`, `county`, `state`, `countryRegion`, `countryRegionList`, `world`) | `RegionMapSettings.Area` | Absent: `Automatic` |
| `cx:geography@cultureLanguage`, `cx:geography@cultureRegion` | `RegionMapSettings.CultureLanguage`, `CultureRegion` | Kept verbatim. Required by the schema: written empty when a new `cx:geography` has none |
| `cx:geography@attribution` | `RegionMapSettings.Attribution` | Kept verbatim; read-only. Required by the schema, as the culture attributes |
| `cx:geography/cx:geoCache@provider` and content | `RegionMapSettings.Cache` (`GeoCacheBlob`) | Kept byte for byte (SR-CHM-107) |
| `cx:statistics@quartileMethod` (`exclusive`, `inclusive`) | `BoxWhiskerSettings.QuartileMethod` (`Exclusive`, `Inclusive`) | Absent: `Exclusive` |
| `cx:subtotals/cx:idx@val` | `WaterfallSettings.Subtotals`, `ChartDataPoint.IsSubtotal` | Point indices, ascending on write |
| `cx:layoutPr/cx:extLst` | preserved | |

**Table 5.11.5: `cx:axis`.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `cx:axis@id` (`xsd:unsignedInt`) | `ChartAxis.Id` | Required |
| `cx:axis@hidden` | `ChartAxis.IsHidden` | Absent: false |
| `cx:catScaling@gapWidth` (`auto` or a ratio) | `ChartAxis.Kind = Category`, `ChartAxis.CategoryGapWidth` (ratio × 100) | `auto` or absent: null. A choice with `cx:valScaling` |
| `cx:valScaling@max`, `cx:valScaling@min` (`auto` or `xsd:double`) | `ChartAxis.Kind = Value`, `AxisScaling.Maximum`, `Minimum` | `auto` or absent: null |
| `cx:valScaling@majorUnit`, `cx:valScaling@minorUnit` (`auto` or `xsd:double`) | `ChartAxis.MajorUnit`, `MinorUnit` | `auto` or absent: null |
| `cx:title` (`cx:tx`, `cx:spPr`, `cx:txPr`) | `ChartAxis.Title` | Absent: null |
| `cx:units@unit` (`hundreds` … `trillions`, `percentage`) | `DisplayUnits.BuiltIn` (`BuiltInDisplayUnit`, `Percentage` included) | Absent: null. `percentage` is used by the Pareto line's axis |
| `cx:units/cx:unitsLabel` (`cx:tx`, `cx:spPr`, `cx:txPr`) | `DisplayUnits.Label`, `ShowLabel` | |
| `cx:majorGridlines`, `cx:minorGridlines` (`cx:spPr`) | `ChartAxis.MajorGridlines`, `MinorGridlines` | Absent: null |
| `cx:majorTickMarks@type`, `cx:minorTickMarks@type` (`in`, `out`, `cross`, `none`) | `ChartAxis.MajorTickMark`, `MinorTickMark` (`Inside`, `Outside`, `Cross`, `None`) | Element absent: `None` |
| `cx:tickLabels` | `ChartAxis.TickLabelPosition` | Present: `NextTo`. Absent: `None` |
| `cx:numFmt@formatCode`, `cx:numFmt@sourceLinked` | `ChartAxis.NumberFormat` | Absent: null |
| `cx:spPr`, `cx:txPr` | `ChartAxis.Format`, `ChartAxis.TextFormat` | |
| `cx:axis/cx:extLst` | preserved | |

**Table 5.11.6: title, legend, data labels and data points.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `cx:title@pos` (`l`, `t`, `r`, `b`) | `ChartTitle.SidePosition` (`Left`, `Top`, `Right`, `Bottom`) | Absent: `Top` |
| `cx:title@align` (`min`, `ctr`, `max`) | `ChartTitle.SideAlignment` (`Minimum`, `Center`, `Maximum`) | Absent: `Center` |
| `cx:title@overlay` | `ChartTitle.Overlay` | Absent: false |
| `cx:title/cx:tx`, `cx:spPr`, `cx:txPr`, `cx:extLst` | `ChartTitle.Text`, `Format`, `TextFormat`; extension preserved | Absent `cx:tx`: automatic text |
| `cx:legend@pos` | `Legend.Position` (`Left`, `Top`, `Right`, `Bottom`; `TopRight` is not available) | Absent: `Top` (measured, PowerPoint 16.0 build 20625), although the schema has `r` as its default |
| `cx:legend@align` | `Legend.SideAlignment` | Absent: `Center` |
| `cx:legend@overlay` | `Legend.Overlay` | Absent: false |
| `cx:legend/cx:spPr`, `cx:txPr` | `Legend.Format`, `Legend.TextFormat` | |
| `cx:dataLabels@pos` (`ST_DataLabelPos`, the `c:dLblPos` tokens) | `DataLabelSettings.Position` | Absent: null |
| `cx:dataLabels/cx:numFmt` | `DataLabelSettings.NumberFormat` | |
| `cx:dataLabels/cx:spPr`, `cx:txPr` | `DataLabelSettings.Format`, `TextFormat` | |
| `cx:dataLabels/cx:visibility@seriesName`, `@categoryName`, `@value` | `ShowSeriesName`, `ShowCategoryName`, `ShowValue` | Attribute absent: null |
| `cx:dataLabels/cx:separator` | `DataLabelSettings.Separator` | |
| `cx:dataLabels/cx:dataLabel@idx`, `@pos`, children `cx:numFmt`, `cx:spPr`, `cx:txPr`, `cx:visibility`, `cx:separator`, `cx:extLst` | `DataLabelSettings.Labels` (`DataLabel` members) | |
| `cx:dataLabels/cx:dataLabelHidden@idx` | `DataLabel.IsDeleted = true` | |
| `cx:dataPt@idx`, `cx:spPr`, `cx:extLst` | `DataPointFormat.Index`, `Format`; for a parent in a treemap or sunburst `HierarchyLevelFormat.Format` | Numbering: SR-CHM-106 |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CHM-100 | `cx:chartSpace` MUST map `cx:chartData`, `cx:chart`, `cx:spPr`, `cx:txPr`, `cx:clrMapOvr`, `cx:fmtOvrs`, `cx:printSettings` and `cx:extLst` as table 5.11.1 states and be written in that order, and `cx:chart` its `cx:title`, `cx:plotArea`, `cx:legend` and `cx:extLst`; all series of `cx:plotAreaRegion` MUST form one `ExtendedChartGroup` whose `Layout` follows table 5.11.3, series that do not fit the row selected by the first series being kept and reported with PS1602. | P0 | M4 | R, C |
| SR-CHM-101 | `cx:data@id` blocks MUST map to the dimensions of the series whose `cx:dataId@val` names them, by the dimension types of table 5.11.1; `cx:lvl` (`ptCount`, `formatCode`, `name`) and `cx:pt@idx` with its text MUST map with the rules of section 5.5 for `c:` caches, the first `cx:lvl` of a hierarchical `cat` dimension being the leaf level 0 (to be verified by T16.16.01 observation); a `cx:dataId` that names no block MUST be reported with PS1602 and the series read without data. | P0 | M4 | R, U |
| SR-CHM-102 | `cx:f` with `@dir` (`col` when absent, or `row`) and `cx:nf` MUST be kept verbatim; the writer MUST write each dimension with `cx:f` when it has a reference and one `cx:lvl` per level carrying `ptCount` (and `formatCode` on numeric levels), points in ascending index and numbers as SR-CHM-133 states, and MUST write `cx:data` blocks in ascending `id` with dimensions in the order read (new dimensions in the order of table 5.11.1). | P0 | M4 | R |
| SR-CHM-103 | `cx:series` MUST map as table 5.11.2 states, with `@formatIdx` giving `Index` (the zero-based position when absent), the document position giving `Order`, and the children `cx:tx`, `cx:spPr`, `cx:valueColors`, `cx:valueColorPositions`, `cx:dataPt`, `cx:dataLabels`, `cx:dataId`, `cx:layoutPr`, `cx:axisId` and `cx:extLst` written in that order; a series with an unknown `layoutId` MUST be preserved without a model series and reported with PS1616, and the chart type MUST then be derived from the remaining series (`Unknown` when none remain). | P0 | M4 | R, U |
| SR-CHM-104 | `cx:layoutPr` MUST map as table 5.11.4 states; children that the series layout does not use MUST be preserved without being mapped, and the writer MUST write `cx:parentLabelLayout`, `cx:regionLabelLayout`, `cx:visibility`, the choice of `cx:aggregation` or `cx:binning`, `cx:geography`, `cx:statistics`, `cx:subtotals` and `cx:extLst` in that order (to be verified in T16.11.01), writing for each layout only the children it uses. | P0 | M4 | R |
| SR-CHM-105 | `cx:axis` MUST map as table 5.11.5 states, the scaling choice deciding `Kind` (`cx:catScaling`: `Category`, `cx:valScaling`: `Value`), `auto` mapping to null, `cx:catScaling@gapWidth` converting between ratio and percent (the text read kept while the value is unchanged), and the presence of `cx:tickLabels` deciding `TickLabelPosition`; a series `cx:axisId` that names no axis MUST be reported with PS1604. | P0 | M4 | R, U |
| SR-CHM-106 | `cx:title`, `cx:legend`, `cx:dataLabels`, `cx:dataLabel`, `cx:dataLabelHidden` and `cx:dataPt` MUST map as table 5.11.6 states; an index is the index of the point, except in treemap and sunburst charts, where it is the number of a node of the tree, counted from 0 over the rows of the categories with each parent before its children (measured, PowerPoint 16.0 build 20625). There an empty parent cell and a parent cell equal to the one in the row before continue the node of that row unless a parent further out is new; a parent that returns after another one is a new node; an empty parent cell below a new outer parent is no node; a leaf without a name has no number, while its new parents have theirs. Numbers of leaves MUST map to `PointFormats` and `Labels`, numbers of parents to `HierarchyLevelFormat` (level 1 is the parent of the leaf) of every leaf below them, and a number without a node MUST be preserved as it is; the writer MUST compute the numbers from the present categories and leaves out the format of a leaf without a name. | P0 | M4 | R |
| SR-CHM-107 | `cx:geography/cx:geoCache` MUST be kept byte for byte (the `provider` attribute and the `cx:binary` content, or any other cache form) as `RegionMapSettings.Cache`; PowerSharp MUST NOT regenerate or refresh it and MUST NOT access the network for it ([00](00-overview.md) §6), and it MUST be kept when the region data is edited, since applications re-resolve regions that the cache lacks (observed, to be verified by T16.16.01 observation). | P1 | M4 | R, U |

### 5.12 User shapes and external data

User shapes are drawn over the chart and stored in a chart drawing part (ECMA-376-1:2016 §21.3). They use the shape tree of [09](09-shapes-geometry.md) in chart-space coordinates.

**Table 5.12.1: chart drawing (`cdr:`).**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `c:userShapes` (root of the chart drawing part) | `Chart.UserShapes` (`ChartUserShapes.Shapes`) | Anchors in document order give the z-order |
| `cdr:relSizeAnchor` (`cdr:from`, `cdr:to`, one shape) | `ChartShapeAnchor` with `Kind = RelativeSize` | The shape scales with the chart frame |
| `cdr:absSizeAnchor` (`cdr:from`, `cdr:ext`, one shape) | `ChartShapeAnchor` with `Kind = AbsoluteSize` | The shape keeps its size |
| `cdr:from/cdr:x`, `cdr:from/cdr:y` (`ST_MarkerCoordinate`, 0..1) | `ChartShapeAnchor.FromX`, `FromY` | Fractions of the chart-space width and height, from the top-left corner |
| `cdr:to/cdr:x`, `cdr:to/cdr:y` | `ChartShapeAnchor.ToX`, `ToY` | Relative anchors only |
| `cdr:ext@cx`, `cdr:ext@cy` (EMU) | `ChartShapeAnchor.Width`, `Height` (`Length`) | Absolute anchors only |
| `cdr:sp` (`cdr:nvSpPr` with `cdr:cNvPr` and `cdr:cNvSpPr`, `cdr:spPr`, `cdr:style`, `cdr:txBody`) | `AutoShape` ([09](09-shapes-geometry.md), text through [11](11-text-model.md)) | |
| `cdr:sp@macro`, `@textlink`, `@fLocksText`, `@fPublished` | preserved | `fLocksText` absent: true; `fPublished` absent: false |
| `cdr:grpSp` (`cdr:nvGrpSpPr` with `cdr:cNvPr` and `cdr:cNvGrpSpPr`, `cdr:grpSpPr`, child shapes) | `GroupShape` | Children use the group's child coordinate space ([09](09-shapes-geometry.md)) |
| `cdr:graphicFrame` (`@macro`, `@fPublished`, `cdr:nvGraphicFramePr` with `cdr:cNvPr` and `cdr:cNvGraphicFramePr`, `cdr:xfrm`, `a:graphic`) | the `GraphicFrame` subclass chosen by `a:graphicData@uri` ([09](09-shapes-geometry.md)) | |
| `cdr:cxnSp` (`@macro`, `@fPublished`, `cdr:nvCxnSpPr` with `cdr:cNvPr` and `cdr:cNvCxnSpPr`, `cdr:spPr`, `cdr:style`) | `Connector` | |
| `cdr:pic` (`@macro`, `@fPublished`, `cdr:nvPicPr` with `cdr:cNvPr` and `cdr:cNvPicPr`, `cdr:blipFill`, `cdr:spPr`, `cdr:style`) | `PictureFrame` ([14](14-pictures-imaging.md)) | Image relationships of the drawing part |
| other children of an anchor | preserved | |

**Table 5.12.2: external data.**

| Element or attribute | Model member | Default and notes |
|---|---|---|
| no `c:externalData` (or `cx:externalData`) | `ChartData.SourceKind = None` | The chart has caches and literals only. Editing its data creates a workbook as section 6.9 states |
| `@r:id` naming an internal `odr:package` relationship | `SourceKind = EmbeddedWorkbook`, `WorkbookFormat` from the target content type (table 5.1) | Sniffing when the content type is generic: section 5.13 |
| `@r:id` naming an internal `odr:oleObject` relationship | `SourceKind = EmbeddedWorkbook`, `WorkbookFormat = LegacyBiff` (or `Unknown`) | An OLE compound file; read-only (section 1) |
| `@r:id` naming a relationship with `TargetMode="External"` (`odr:oleObject`, or `odr:package` from other producers) | `SourceKind = ExternalWorkbook`, `ChartData.ExternalWorkbook` = target | Target text kept verbatim; `ExternalWorkbook` is null when the text is not a valid URI (PS1602). `WorkbookFormat` from the target's extension, otherwise `Unknown` |
| `@r:id` naming no relationship, or a missing target | `HasWorkbook` false | Section 5.13 (missing workbook) |
| `c:autoUpdate@val` | `ChartData.AutoUpdate` | Absent: false. Meaningful for external workbooks |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CHM-110 | The chart drawing part (root `c:userShapes`) MUST map each `cdr:relSizeAnchor` and `cdr:absSizeAnchor` to a top-level shape of `ChartUserShapes.Shapes` with its `ChartShapeAnchor`, and the anchored `cdr:sp`, `cdr:grpSp`, `cdr:graphicFrame`, `cdr:cxnSp` and `cdr:pic` to the shape kinds of [09](09-shapes-geometry.md) as table 5.12.1 states; anchor fractions outside 0..1 MUST be clamped with PS1602, an anchor without a shape MUST be dropped with PS1602, and other children MUST be preserved. | P1 | M4 | R, U |
| SR-CHM-111 | A top-level user shape MUST be placed by its anchor in chart-space coordinates (left = `FromX` × frame width, top = `FromY` × frame height; relative anchors scale with the frame, absolute anchors keep `cdr:ext`), its own `a:xfrm` being kept but not used for placement; the writer MUST write each anchor with `cdr:from` and `cdr:to` or `cdr:ext`, set the top-level `a:xfrm` consistent with the anchor for the frame size being saved, keep loaded shape IDs, give new shapes IDs unique within the drawing part, and write new anchors as `cdr:relSizeAnchor`. The first shape of a chart makes the drawing part and the `c:userShapes` relationship when the file is saved. | P1 | M4 | R, U |
| SR-CHM-112 | `c:externalData` and `cx:externalData` MUST map `@r:id` and `autoUpdate` (absent: false) to `ChartData` as table 5.12.2 states, the relationship deciding `SourceKind` and `WorkbookFormat`; an external target MUST be kept verbatim, exposed through `ExternalWorkbook`, and never opened at load or save (only through the `IResourceResolver` of [05](05-diagnostics-limits-resources.md) on refresh, section 6.9); the writer MUST write the element with `autoUpdate` whenever the chart has a workbook relationship, and none otherwise. | P0 | M4 | R, U |

### 5.13 Embedded workbook package

The chart workbook is an OPC package ([06](06-packaging.md)) in SpreadsheetML. It uses ECMA-376-1:2016 §18.2 (workbook), §18.3 (worksheets), §18.4 (shared strings), §18.5 (tables), §18.8 (styles), §18.14 (external links) and §18.17 (formulas). It also uses the [MS-XLSX] extensions for future functions and dynamic arrays, and the Excel deviations recorded in [MS-OI29500]. The tables below list what PowerSharp interprets. Everything else is preserved (FR-CHM-280, SR-CHM-129). Elements use the `x` prefix of section 2. Strict packages are read through the namespace normalization of [06](06-packaging.md) §6.9.

Abbreviations used in this section:

- `rel:` stands for `http://schemas.openxmlformats.org/officeDocument/2006/relationships/`.
- `sml:` stands for `application/vnd.openxmlformats-officedocument.spreadsheetml.`.

#### 5.13.1 Parts and relationships

| Part (name written) | Relationship type (source) | Content type | Handling |
|---|---|---|---|
| `/xl/workbook.xml` | `rel:officeDocument` (package) | Xlsx `sml:sheet.main+xml`; Xltx `sml:template.main+xml`; Xlsm `application/vnd.ms-excel.sheet.macroEnabled.main+xml`; Xltm `application/vnd.ms-excel.template.macroEnabled.main+xml` | Read. Rewritten when sheets, defined names or `x:calcPr` change. The content type is kept |
| `/xl/workbook.bin` | `rel:officeDocument` (package) | `application/vnd.ms-excel.sheet.binary.macroEnabled.main` | Detection only (Xlsb). Not editable: `PS1608` and recovery by FR-CHM-343 |
| `/xl/worksheets/sheetN.xml` | `rel:worksheet` (workbook) | `sml:worksheet+xml` | Read lazily. Rewritten when edited |
| Chart sheets, dialog sheets, macro sheets | `rel:chartsheet`, `rel:dialogsheet` and the macro-sheet types (workbook) | As read | Preserved. Not in `Worksheets` |
| `/xl/sharedStrings.xml` | `rel:sharedStrings` (workbook) | `sml:sharedStrings+xml` | Read on first use. Written by SR-CHM-125 |
| `/xl/styles.xml` | `rel:styles` (workbook) | `sml:styles+xml` | Read on first use. Written by SR-CHM-126 |
| `/xl/theme/theme1.xml` | `rel:theme` (workbook) | `application/vnd.openxmlformats-officedocument.theme+xml` | Preserved. Not written for new workbooks |
| `/xl/tables/tableN.xml` | `rel:table` (worksheet) | `sml:table+xml` | Read. Written by SR-CHM-127 |
| `/xl/metadata.xml` | `rel:sheetMetadata` (workbook) | `sml:sheetMetadata+xml` | Read. Written by SR-CHM-128 |
| `/xl/calcChain.xml` | `rel:calcChain` (workbook) | `sml:calcChain+xml` | Ignored on read. Dropped on edit (SR-CHM-129) |
| `/xl/externalLinks/externalLinkN.xml` | `rel:externalLink` (workbook). The linked file is reached through `rel:externalLinkPath` with `TargetMode="External"` | `sml:externalLink+xml` | Cached values used (FR-CHM-346). Preserved. The external target is never resolved |
| `/xl/vbaProject.bin` | `http://schemas.microsoft.com/office/2006/relationships/vbaProject` (workbook) | `application/vnd.ms-office.vbaProject` | Preserved byte for byte in Xlsm and Xltm. Never parsed or run |
| `/docProps/core.xml`, `/docProps/app.xml`, `/docProps/custom.xml` | Core, extended and custom properties (package), as [06](06-packaging.md) defines | As [06](06-packaging.md) | Preserved. Not written for new workbooks |
| Any other part | Any | Any | Preserved byte for byte with its relationships |

#### 5.13.2 Workbook part (`x:workbook`, §18.2)

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `x:fileVersion`, `x:fileSharing` | — | Preserved |
| `x:workbookPr@date1904` | `ChartWorkbook.DateSystem` | Default false (`Excel1900`). Written only when true (SR-CHM-122) |
| `x:workbookPr@dateCompatibility` | — | Default true. Preserved. Serials use the 1900 compatibility base that Excel uses (verify against [MS-OI29500], element `workbookPr`) |
| Other `x:workbookPr` attributes (`codeName`, `defaultThemeVersion`, `filterPrivacy` and the rest) | — | Preserved |
| `x:workbookProtection` | — | Preserved. Not enforced |
| `x:bookViews` | — | Preserved. A new workbook gets one `x:workbookView` |
| `x:sheets/x:sheet@name` | `Worksheet.Name` | Required. Rules of FR-CHM-277 |
| `x:sheet@sheetId` | Internal | Kept. A new sheet gets the largest value plus one |
| `x:sheet@state` | Internal | Default `visible`. `hidden` and `veryHidden` are kept, and such worksheets stay in `Worksheets` |
| `x:sheet@r:id` | Sheet part | Relationship to the sheet part |
| `x:functionGroups` | — | Preserved |
| `x:externalReferences/x:externalReference@r:id` | External-link parts | Position n (1-based, document order) is the `[n]` of external references |
| `x:definedNames/x:definedName` (text) | `DefinedName.Formula` | Formula text without `=` |
| `x:definedName@name` | `DefinedName.Name` | Required. The `_xlnm.` prefix is kept |
| `x:definedName@localSheetId` | `DefinedName.LocalSheetIndex` | Absent means workbook scope. The value indexes `x:sheets` and is translated to the worksheet index |
| `x:definedName@hidden` | `DefinedName.Hidden` | Default false |
| `x:definedName@comment`, `@customMenu`, `@description`, `@help`, `@statusBar`, `@function`, `@vbProcedure`, `@xlm`, `@functionGroupId`, `@shortcutKey`, `@publishToServer`, `@workbookParameter` | — | Preserved. Names with `function` or `xlm` set are macro names: they are never evaluated, and a reference to one is unsupported (`PS1610`) |
| `x:calcPr@calcId` | — | Preserved. Omitted for new workbooks |
| `x:calcPr@calcMode` | — | Default `auto`. Preserved. PowerSharp follows `ChartWorkbookOptions.Calculation` instead |
| `x:calcPr@fullCalcOnLoad` | — | Default false. Set by SR-CHM-122 |
| `x:calcPr@iterate`, `@iterateCount`, `@iterateDelta` | — | Defaults false, 100 and 0.001. Preserved. `iterate="1"` is reported with `PS1623` |
| `x:calcPr@fullPrecision` | — | Default true. `false` (precision as displayed) is preserved but not emulated: values keep full precision |
| `x:calcPr@refMode` | — | Default `A1`. Preserved. Files always store A1 formulas |
| `x:calcPr@calcCompleted`, `@calcOnSave`, `@concurrentCalc`, `@concurrentManualCount`, `@forceFullCalc` | — | Preserved |
| `x:oleSize`, `x:customWorkbookViews`, `x:pivotCaches`, `x:smartTagPr`, `x:smartTagTypes`, `x:webPublishing`, `x:fileRecoveryPr`, `x:webPublishObjects`, `x:extLst` | — | Preserved in schema order |

#### 5.13.3 Worksheet part (`x:worksheet`, §18.3)

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `x:sheetPr` | — | Preserved |
| `x:dimension@ref` | `Worksheet.UsedRange` (hint only) | Recomputed on write. `A1` when the sheet is empty |
| `x:sheetViews`, `x:sheetFormatPr` | — | Preserved. A new worksheet gets one `x:sheetView@workbookViewId="0"` and `x:sheetFormatPr@defaultRowHeight="15"` |
| `x:cols/x:col@min`, `@max` | Column span | Required. 1-based |
| `x:col@hidden` | `Worksheet.IsColumnHidden`, `Cell.IsHidden` | Default false |
| `x:col@style` | Column style | Default 0. Used by FR-CHM-274 |
| `x:col@width`, `@customWidth`, `@bestFit`, `@outlineLevel`, `@collapsed`, `@phonetic` | — | Preserved. Shifted by structural edits |
| `x:sheetData/x:row@r` | Row index | 1-based in the file, zero-based in the API. Absent means the previous row plus one |
| `x:row@hidden` | `Worksheet.IsRowHidden`, `Cell.IsHidden` | Default false. Excel also sets it for rows hidden by filters and by outline collapse |
| `x:row@s`, `@customFormat` | Row style | Defaults 0 and false. Used by FR-CHM-274 |
| `x:row@spans` | — | An optimization hint. Ignored on read, omitted on write |
| `x:row@ht`, `@customHeight`, `@outlineLevel`, `@collapsed`, `@thickTop`, `@thickBot`, `@ph` | — | Preserved |
| `x:row/x:c` | Cells | Section 5.13.4 |
| `x:sheetCalcPr`, `x:sheetProtection`, `x:protectedRanges`, `x:scenarios`, `x:autoFilter`, `x:sortState`, `x:dataConsolidate`, `x:customSheetViews` | — | Preserved. Protection is not enforced |
| `x:mergeCells/x:mergeCell@ref` | — | Preserved. Shifted by structural edits. A merged range's value is the value of its top-left cell |
| `x:phoneticPr` | — | Preserved |
| `x:conditionalFormatting@sqref`, `x:dataValidations/x:dataValidation@sqref`, `x:hyperlinks/x:hyperlink@ref` | — | Preserved. Their ranges are shifted by structural edits |
| `x:printOptions`, `x:pageMargins`, `x:pageSetup`, `x:headerFooter`, `x:rowBreaks`, `x:colBreaks`, `x:customProperties`, `x:cellWatches`, `x:ignoredErrors`, `x:smartTags`, `x:drawing`, `x:legacyDrawing`, `x:legacyDrawingHF`, `x:drawingHF`, `x:picture`, `x:oleObjects`, `x:controls`, `x:webPublishItems` | — | Preserved in schema order |
| `x:tableParts/x:tablePart@r:id` | `Worksheet.Tables` | Section 5.13.8 |
| `x:extLst` | — | Preserved (`x14` and later extensions) |

#### 5.13.4 Cells and values (`x:c`)

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `x:c@r` | `Cell.Row`, `Cell.Column` | A1 address. Absent means the column after the previous cell |
| `x:c@s` | Cell style | Default 0 |
| `x:c@t` | `CellValue.Kind` | Default `n`. See the value table below |
| `x:c@cm` | Dynamic-array anchor | 1-based index into `x:cellMetadata` (section 5.13.9) |
| `x:c@vm` | — | Value metadata (rich values, linked data types). Preserved together with the cached value |
| `x:c@ph` | — | Preserved |
| `x:c/x:f` | `Cell.Formula` | Section 5.13.5 |
| `x:c/x:v` | `Cell.Value` | The cached value. In a formula cell, absence means there is no cached value |
| `x:c/x:is` | `Cell.Value` | Inline string (`x:t`, or `x:r` runs) |
| `x:c/x:extLst` | — | Preserved |

Value table:

| `c@t` | `x:v` content | `CellValue` | Written |
|---|---|---|---|
| Absent or `n` | `xsd:double`, invariant | Number. `INF`, `-INF` and `NaN` load as `#NUM!` | For numbers, without `t`, in the shortest round-trip form. Negative zero is written as `0` |
| `s` | Zero-based index into `x:sst` | Text | For every text constant |
| `str` | Text | Text (formula result) | For formula cells with a text result, including empty text (`<v></v>`) |
| `inlineStr` | None (text in `x:is`) | Text | Never; written as `s` |
| `b` | `0` or `1` | Boolean | `t="b"` |
| `e` | Error literal | Error | `t="e"` with the literal |
| `d` | ISO 8601 date, time or date-time | Number: the serial of section 6.14. A time-zone offset is ignored and the clock time is used | Never; written as a number |

#### 5.13.5 Formulas (`x:f`)

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `x:f` (text) | `Cell.Formula` | Without `=`. Future-function prefixes are stripped in the API (FR-CHM-300) |
| `x:f@t` | Formula kind | Default `normal`. The others are `shared`, `array` and `dataTable` |
| `x:f@ref` | Range | The shared group's range (on the anchor), the array range, or the spill range of a dynamic-array anchor |
| `x:f@si` | Shared group | Required with `t="shared"`. Members carry no text |
| `x:f@ca` | — | Default false ("calculate always"). Kept |
| `x:f@aca` | — | Preserved |
| `x:f@dt2D`, `@dtr`, `@del1`, `@del2`, `@r1`, `@r2` | — | Data-table formulas. Preserved and treated as constants (FR-CHM-273) |
| `x:f@bx` | — | Preserved |

#### 5.13.6 Shared strings (`x:sst`, §18.4)

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `x:sst@count` | — | Recomputed: the number of cells with `t="s"` |
| `x:sst@uniqueCount` | — | Recomputed: the number of `x:si` entries |
| `x:si/x:t` | Text | `xml:space="preserve"` is honoured |
| `x:si/x:r` (`x:rPr`, `x:t`) | Text | The value is the concatenated `x:t` text. Runs are preserved for unchanged strings |
| `x:si/x:rPh`, `x:si/x:phoneticPr` | — | Phonetic text. Ignored for values, preserved |
| `x:sst/x:extLst` | — | Preserved |
| `_xHHHH_` in any `x:t` | — | Decoded on read, encoded on write (simple type `ST_Xstring`) |

#### 5.13.7 Styles and number formats (`x:styleSheet`, §18.8)

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `x:numFmts/x:numFmt@numFmtId` | `Cell.BuiltInNumberFormatId` when below 164 | Custom IDs start at 164. A `x:numFmt` with a built-in ID overrides the built-in code |
| `x:numFmt@formatCode` | `Cell.NumberFormatCode` | Kept verbatim |
| `x:fonts`, `x:fills`, `x:borders`, `x:cellStyleXfs` | — | Preserved. Referenced by index |
| `x:cellXfs/x:xf@numFmtId` | `Cell.NumberFormatCode` | Default 0 (`General`) |
| `x:xf@applyNumberFormat` | — | Ignored on read (FR-CHM-274). `1` on new `x:xf` entries |
| `x:xf@fontId`, `@fillId`, `@borderId`, `@xfId`, `@applyFont`, `@applyFill`, `@applyBorder`, `@applyAlignment`, `@applyProtection`, `@quotePrefix`, `@pivotButton`, `x:alignment`, `x:protection` | — | Preserved. Copied to new `x:xf` entries (SR-CHM-126) |
| `x:cellStyles`, `x:dxfs`, `x:tableStyles` | — | Preserved |
| `x:colors/x:indexedColors/x:rgbColor@rgb` | Palette of `NumberFormatColor` | Default: the indexed-color table of §18.8, element `indexedColors` |
| `x:colors/x:mruColors`, `x:styleSheet/x:extLst` | — | Preserved |

#### 5.13.8 Tables (`x:table`, §18.5)

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `x:table@id` | — | Required. Unique in the workbook |
| `x:table@name`, `@displayName` | `SpreadsheetTable.Name`, `SpreadsheetTable.DisplayName` | Required and unique. New tables are named `Table<n>` |
| `x:table@ref` | `SpreadsheetTable.Range` | Required. Includes the header and totals rows |
| `x:table@headerRowCount` | `SpreadsheetTable.HeaderRowCount` | Default 1 |
| `x:table@totalsRowCount` | `SpreadsheetTable.TotalsRowCount` | Default 0 |
| `x:table@totalsRowShown`, `@tableType`, `@comment`, `@insertRow`, `@insertRowShift`, `@published`, `@connectionId`, and the dxf and cell-style attributes | — | Preserved |
| `x:autoFilter@ref` | — | Header and data rows, without the totals row. Rewritten on resize |
| `x:sortState` | — | Preserved |
| `x:tableColumns@count` | — | Recomputed |
| `x:tableColumn@id` | — | Unique within the table. A new column gets the largest value plus one |
| `x:tableColumn@name` | `SpreadsheetTable.Columns` | Equals the header cell text (SR-CHM-127) |
| `x:tableColumn@uniqueName`, `@totalsRowFunction`, `@totalsRowLabel`, `@queryTableFieldId`, the dxf and style attributes, `x:calculatedColumnFormula`, `x:totalsRowFormula`, `x:xmlColumnPr` | — | Preserved |
| `x:tableStyleInfo` | — | Preserved. Omitted in the template |
| `x:table/x:extLst` | — | Preserved |

#### 5.13.9 Sheet metadata for dynamic arrays (`x:metadata`, [MS-XLSX])

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `x:metadataTypes/x:metadataType@name="XLDAPR"` | Dynamic-array metadata type | Written with `minSupportedVersion="120000"` and with `copy`, `pasteAll`, `pasteValues`, `merge`, `splitFirst`, `rowColShift`, `clearFormats`, `clearComments`, `assign`, `coerce` and `cellMeta` set to `1`, as Excel writes them (observed Excel behaviour, verified by a TR row in section 10) |
| `x:futureMetadata@name="XLDAPR"/x:bk/x:extLst/x:ext@uri` | — | `{bdbb8cdc-fa1e-496e-a857-3c3f30c029c3}` (verify against the latest [MS-XLSX]) |
| `xda:dynamicArrayProperties@fDynamic` | Dynamic-array anchor | Namespace `http://schemas.microsoft.com/office/spreadsheetml/2017/dynamicarray`. `1` for a dynamic array |
| `xda:dynamicArrayProperties@fCollapsed` | — | Default `0`. Kept |
| `x:cellMetadata/x:bk/x:rc@t` | — | 1-based index of the metadata type |
| `x:rc@v` | — | Zero-based index into that type's future-metadata blocks |
| `x:valueMetadata`, `x:mdxMetadata`, other metadata types | — | Preserved |

#### 5.13.10 Calculation chain and external links

| Element or attribute | Model member | Default and notes |
|---|---|---|
| `x:calcChain/x:c@r`, `@i`, `@l`, `@s`, `@a`, `@t` | — | Ignored on read. The part is dropped on edit |
| `x:externalLink/x:externalBook@r:id` | — | Relationship `rel:externalLinkPath` with `TargetMode="External"`. Never resolved |
| `x:externalBook/x:sheetNames/x:sheetName@val` | — | The sheet names used by `[n]Sheet` references |
| `x:externalBook/x:definedNames/x:definedName@name`, `@refersTo`, `@sheetId` | — | External names. Evaluated through `refersTo` against the cached cells; `#REF!` when no cached cell matches |
| `x:externalBook/x:sheetDataSet/x:sheetData@sheetId`, `@refreshError`, `x:row@r`, `x:cell@r`, `@t`, `@vm`, `x:v` | — | The cached values used by FR-CHM-346. `t` follows the value table of section 5.13.4 |
| `x:ddeLink`, `x:oleLink` | — | Preserved. References to them are unsupported (`PS1610`) and keep their cached values |

#### 5.13.11 New-workbook template

The template is authored by the PowerSharp team. It holds the minimum that Excel and PowerPoint need to open and edit chart data; FR-CHM-284 verifies that.

| Part | Content |
|---|---|
| `[Content_Types].xml` | `Default` entries for `rels` and `xml`, and one `Override` per part below |
| `/_rels/.rels` | `rId1`: `rel:officeDocument` to `xl/workbook.xml` |
| `/xl/workbook.xml` | `x:workbookPr` (with `date1904="1"` only for the 1904 system); `x:bookViews/x:workbookView`; `x:sheets/x:sheet` with `name="Sheet1"`, `sheetId="1"` and `r:id="rId1"`; `x:definedNames` only when names exist; no `x:calcPr` |
| `/xl/_rels/workbook.xml.rels` | `rId1` to `rIdN` for the worksheets in order, then styles, shared strings and sheet metadata |
| `/xl/worksheets/sheet1.xml` | `x:dimension`; `x:sheetViews/x:sheetView` with `workbookViewId="0"`; `x:sheetFormatPr` with `defaultRowHeight="15"`; `x:sheetData`; `x:tableParts` with one `x:tablePart` with `r:id="rId1"` |
| `/xl/worksheets/_rels/sheet1.xml.rels` | `rId1`: `rel:table` to `../tables/table1.xml` |
| `/xl/tables/table1.xml` | `id="1"`, `name="Table1"`, `displayName="Table1"`; `ref` is the data range; `headerRowCount` 1; `x:autoFilter` over the same range; `x:tableColumns` named from the header cells; no `x:tableStyleInfo` |
| `/xl/styles.xml` | `x:numFmts` with the custom codes in first-use order, omitted when there are none; `x:fonts` with one font (Calibri, 11 pt, family 2); `x:fills` with `none` and `gray125`, the two fills Excel reserves; `x:borders` with one empty border; `x:cellStyleXfs` with one `x:xf`; `x:cellXfs` with `x:xf` 0 (`General`) followed by one entry per number format in first-use order; `x:cellStyles` with `Normal` (`builtinId="0"`) |
| `/xl/sharedStrings.xml` | Strings in order of first use (SR-CHM-125) |
| `/xl/metadata.xml` | Written only when a dynamic-array formula exists (SR-CHM-128) |

No theme part, document-property parts or calculation chain is written.

#### 5.13.12 Rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CHM-120 | The reader MUST locate the workbook part through the package relationship `officeDocument` (Transitional or Strict), and the other parts through the relationship types of section 5.13.1. It MUST classify the package as Xlsx, Xlsm, Xltx or Xltm from the workbook part's content type, and as Xlsb from the binary workbook content type. An edited Strict workbook MUST be written back in Strict form through the namespace mapping of [06](06-packaging.md). New workbooks MUST be Transitional. | P0 | M4 | U, R |
| SR-CHM-121 | A new workbook MUST be written with the part names, relationship IDs and content of the template in section 5.13.11. Its package entries MUST be in this order: `[Content_Types].xml`; `/_rels/.rels`; `/xl/workbook.xml` and its relationships; each worksheet in workbook order, followed by its relationships; the tables; `/xl/styles.xml`; `/xl/sharedStrings.xml`; and `/xl/metadata.xml` when needed. An edited workbook MUST keep the source package's part order and relationship IDs. A new relationship in it MUST take the next free `rId<n>` under the rule of [06](06-packaging.md), and a new part MUST take the lowest free part number. | P0 | M4 | U, R |
| SR-CHM-122 | The workbook part MUST be written in schema order. `x:workbookPr@date1904="1"` MUST be written only for the 1904 system. Existing `sheetId` values MUST be kept, and a new sheet MUST get the largest value plus one. `x:definedNames` MUST keep the order read, with new names appended in creation order. `x:calcPr` MUST be kept as read, with one exception: `fullCalcOnLoad="1"` MUST be added when a formula cell holds a value PowerSharp could not compute (an unsupported function or unparsed text) after an edit to its precedents, so that Excel recalculates on open. | P0 | M4 | U, R |
| SR-CHM-123 | A rewritten worksheet MUST write `x:row` elements in ascending row order. On each row, `r` MUST always be written, `hidden`, `ht`, `customHeight`, `s` and `customFormat` MUST be kept, and `spans` MUST be omitted. `x:c` elements MUST be written in ascending column order, with `r` always written and `s` written only when it is not 0. `t` and `x:v` MUST follow the value table of section 5.13.4. Inline strings and `t="d"` MUST be read but never written. `x:dimension@ref` MUST be recomputed from the used range, and MUST be `A1` when the sheet is empty. | P0 | M4 | U, R |
| SR-CHM-124 | A formula cell MUST be written with `x:f` holding the text without the leading `=` and with the future-function prefixes of section 6.11. `x:v` MUST follow, holding the cached value when one exists. A shared-formula group whose cells are all unchanged MUST be written as read. A group with any changed cell MUST be written as normal formulas, one per cell. Legacy array formulas MUST keep `t="array"` and `ref`. A dynamic-array anchor MUST be written with `t="array"`, with `ref` set to its current spill range and with `cm` pointing at the dynamic-array cell metadata. Spilled cells MUST be written with values only. `ca` MUST be kept as read. | P0 | M4 | U, R |
| SR-CHM-125 | The shared-string part MUST keep the source entries in their order, including rich-text runs. New strings MUST be appended in order of first use: worksheets in workbook order, then rows, then columns. `count` (string cells) and `uniqueCount` (entries) MUST be written. `x:t` MUST carry `xml:space="preserve"` when the text has leading or trailing white space or a line break. Characters that XML 1.0 does not allow, and `_x` sequences that would otherwise read as escapes, MUST be written as `_xHHHH_` escapes (ECMA-376-1:2016, simple type `ST_Xstring`). | P0 | M4 | U, R |
| SR-CHM-126 | Styles MUST keep every existing `x:numFmt` and `x:xf` with its index. A new format code MUST get its built-in ID when it equals one of the culture-independent codes of IDs 0 to 4, 9 to 13, 45, 46, 48 or 49. Any other new code MUST get a custom `numFmtId` one greater than the largest in use and at least 164, in order of first use. A cell whose format changes MUST reference an existing `x:cellXfs/x:xf` that differs from its previous entry only in `numFmtId`. If none exists, a new `x:xf` MUST be appended with `applyNumberFormat="1"`, copying the previous entry's `fontId`, `fillId`, `borderId`, `xfId`, alignment and protection. A new workbook's styles part MUST hold the minimal style sheet of section 5.13.11. | P0 | M4 | U, R |
| SR-CHM-127 | Table parts MUST be read and written with `x:table@id`, `@name`, `@displayName`, `@ref`, `@headerRowCount` and `@totalsRowCount`, `x:autoFilter@ref`, `x:tableColumns@count`, and `x:tableColumn@id` and `@name`. All other attributes and children MUST be preserved. Table IDs MUST be unique in the workbook, and a new table MUST get the largest ID plus one. A resize (FR-CHM-283) MUST rewrite `ref`, `autoFilter@ref` (which excludes a totals row), the column list and `count`. New columns get new IDs and names, and removed columns are dropped. Header cell text and `x:tableColumn@name` MUST stay equal. An empty header gets the name `Column<n>`, where n is the column's position in the table. A duplicate header gets the next free number appended. Both follow the names Excel generates (observed Excel behaviour, verified by a TR row in section 10). | P0 | M4 | U, R |
| SR-CHM-128 | A dynamic-array anchor MUST be recognised by a `c@cm` that references an `x:cellMetadata/x:bk/x:rc` of the `XLDAPR` metadata type whose future-metadata block holds `xda:dynamicArrayProperties@fDynamic="1"` (section 5.13.9). When dynamic-array formulas exist, the writer MUST write `/xl/metadata.xml` with that type and one cell-metadata block, adding them to the part when it exists without them. It MUST set each anchor's `cm` to that block's 1-based index. Value metadata (`c@vm`) and other metadata types MUST be kept unchanged. | P2 | M4 | U, R |
| SR-CHM-129 | Editing a workbook MUST drop `/xl/calcChain.xml` together with its relationship and its content-type override. Every part that is not rewritten MUST be copied byte for byte with its relationships. This includes the theme, document properties, `vbaProject.bin` of Xlsm and Xltm, printer settings, drawings, comments, pivot caches and tables, query tables, connections, custom XML and external links. Unknown elements, unknown attributes and `x:extLst` content of rewritten parts MUST be re-emitted at their anchors in schema order ([01](01-architecture.md) §6.4). This covers `x14`, `x15` and later extensions, conditional formatting, data validation, hyperlinks, merged cells, sheet views and protection. Structural edits MUST NOT adjust preserved content, except for the ranges FR-CHM-278 lists. | P0 | M4 | R |

### 5.14 Defaults, Office deviations and write rules

Table 5.14.1 lists, for each element whose absence matters, the schema default of `val`, the Office behaviour when the element is absent, the value the reader uses, and when the writer writes it. For most elements ECMA-376 states no value for an absent element; the `val` default applies only to an element that is present without `val`. Office behaviour comes from [MS-OI29500] where it documents the element, and is otherwise observed. The observations are in [the notes](../notes/chart-observations.md) (T16.16.01). The booleans that are true when absent are false when absent in a file of Office 2007 (SR-CHM-130). The values that a *new* element of the model has are those of section 6.8, not those of the reader.

In the Writer column, "Always" means the element is written in every owner that allows it, with its effective value (SR-CHM-131). "Declared" means the element is written when the model declares it or it was read (SR-CHM-132).

**Table 5.14.1: defaults.**

| Element | `val` default | Office, element absent | Reader default | Writer |
|---|---|---|---|---|
| `c:date1904` | true | 1900 date system | false | Always |
| `c:roundedCorners` | true | rounded corners | true | Always |
| `c:style`, `c14:style` | none | style 2 | 2 | New chart: both; a chart that was read: the forms it had (SR-CHM-021) |
| `c:autoTitleDeleted` | true | deleted: no automatic title | true | Always |
| `c:varyColors` | true | colors vary by point | null; effective true (section 6.2) | Always |
| `c:plotVisOnly` | true | only visible cells plotted | true | Always |
| `c:dispBlanksAs` | `zero` | `zero` | `Zero` | Always |
| `c:showDLblsOverMax` | true | shown | true | Always |
| `c:marker` (2D line group) | true | no effect: the markers of the series decide | true | Always |
| `c:smooth` (line and scatter series) | true | smoothed | true | Always |
| `c:invertIfNegative` (bar and bubble series) | true | inverted | true | Always |
| `c:bubble3D` (bubble series) | true | flat bubbles | false | Always |
| `c:bubble3D` (bubble group), `c:wireframe` | true | false | false | Declared |
| `c:showNegBubbles` (bubble group) | true | negative bubbles shown | true | Always |
| `c:delete` (axis) | true | deleted | true | Always |
| `c:auto` (category and date axes) | true | automatic date detection | true | Always |
| `c:noMultiLvlLbl` | true | levels not drawn as groups | true | Always |
| `c:overlay` (title, legend) | true | overlaid | true | Always |
| `c:legendPos` | `r` | right | `Right` | Always |
| six `c:show…` flags (`c:dLbls`, `c:dLbl`) | true | true: an element that is not deleted shows every part that its kind has. Office writes all six | true | Always, in non-deleted elements |
| `c:showLeaderLines` (pie family) | true | leader lines for labels that were moved | null; effective true | Declared |
| `c:dTable` flags | true | shown | true | Always in `c:dTable` |
| `c:protection` children | true | not protected | false | Always in `c:protection` |
| `c:rAngAx` | true | by chart type | null (section 6.1) | Declared |
| `c:rotX`, `c:hPercent`, `c:rotY`, `c:depthPercent`, `c:perspective` | 0, 100, 0, 100, 30 | by chart type | null | Declared |
| `c:barDir`, `c:ofPieType`, `c:radarStyle`, `c:scatterStyle` | `col`, `pie`, `standard`, `marker` | required elements | `Column`, `Pie`, `Standard`, `Marker` | Always (required) |
| `c:grouping` (bar groups) | `clustered` | clustered | `Clustered` | Always |
| `c:grouping` (line and area groups) | `standard` | standard | `Standard` | Always |
| `c:gapWidth`, `c:gapDepth` | 150 | 150 | 150 | Declared |
| `c:overlap` | 0 | 0 | 0 | Declared |
| `c:holeSize` | 10 | no hole | 0 | Always |
| `c:firstSliceAng` | 0 | 0 | 0 | Declared |
| `c:secondPieSize` | 75 | 75 | 75 | Declared |
| `c:splitType` | `auto` | automatic split | `Auto` | Declared |
| `c:bubbleScale` | 100 | 100 | 100 | Declared |
| `c:sizeRepresents` | `area` | area | `Area` | Declared |
| `c:shape` (3D bar group) | `box` | box | `Box` | Declared |
| `c:majorTickMark`, `c:minorTickMark` | `cross` | cross | `Cross` | Declared |
| `c:tickLblPos` | `nextTo` | next to the axis | `NextTo` | Declared |
| `c:crosses`, `c:crossesAt` | none (required `val`) | automatic zero | `AutoZero` | Always, as `c:crosses`, or as `c:crossesAt` when `Crosses` is `Value` (SR-CHM-062) |
| `c:crossBetween` | none | by chart type | null (section 6.1) | Declared |
| `c:lblAlgn` | none | centered | `Center` | Declared |
| `c:lblOffset` | 100 | 100 | 100 | Declared |
| `c:orientation` | `minMax` | minimum to maximum | `MinMax` | Always |
| `c:baseTimeUnit`, `c:majorTimeUnit`, `c:minorTimeUnit` | `days` | automatic | null | Declared |
| `c:symbol`, `c:size` (marker) | none, 5 | automatic symbol, size 5 | `Auto`, null | Declared |
| `c:order`, `c:period` (trendline) | 2 | 2 | 2 | For the applicable type (SR-CHM-055) |
| `c:dispRSqr`, `c:dispEq` | true | displayed | true | Always |
| `c:errDir` | none | Y direction | `Y` | SR-CHM-056 |
| `c:errBarType`, `c:errValType` | `both`, `fixedVal` | required elements | `Both`, `Fixed` | Always (required) |
| `c:noEndCap` | true | no end caps | true | Always |
| `c:layoutTarget`, `c:xMode`, `c:yMode`, `c:wMode`, `c:hMode` | `outer`, `factor` | outer, factor | `Outer`, `Factor` | When read or not the default |
| `c:pictureFormat` | none | stretch | `Stretch` | Declared |
| `c:applyToFront`, `c:applyToSides`, `c:applyToEnd` | true | applied | true | Declared |
| `c:numFmt@sourceLinked` | none | not linked | false | Always with `c:numFmt` |
| `c:autoUpdate` | true | no automatic update | false | Always with `c:externalData` |

Office behaviours that shape the writer rules:

- PowerPoint displays chart caches and reads the workbook only when the data is edited (observed). The writer therefore always writes caches (SR-CHM-047).
- PowerPoint does not open a file with a data-label position that the chart type does not allow (observed, SR-CHM-053).
- Office writes `CT_Boolean@val` as `1` or `0`, writes percentage unions in the integer form, writes the chart style twice in `mc:AlternateContent`, writes `rot="-60000000"` for automatic text rotation and declares extension namespaces on `c:ext` (observed). PowerSharp writes the same forms.
- Excel writes some cache numbers with 17 significant digits (observed). They read to the same `double` as the shortest round-trip form.
- In files that Office 2007 wrote (`AppVersion` 12.x), PowerPoint reads a `CT_Boolean` element without `val`, and an absent one whose default is true, as false.

Write rules stated in earlier subsections and collected here: caches for every reference and `c:ptCount` in every cache and literal (SR-CHM-047); series indices, plot order and point indices kept (SR-CHM-035, SR-CHM-134); label positions valid for the chart type (SR-CHM-053); the style block (SR-CHM-021); the chartEx alternate content and fallback (SR-CHM-012 to SR-CHM-014); extension order (SR-CHM-080); percentage unions (SR-CHM-032).

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CHM-130 | Absent elements and attributes MUST read as the "Reader default" column of table 5.14.1 and the defaults of the tables of sections 5.3 to 5.12; a `CT_Boolean` element without `val` MUST read as true, except in documents whose extended properties name an Office 2007 application (`AppVersion` 12.x), where it, and an absent element that table 5.14.1 gives as true, MUST read as false. | P0 | M4 | U |
| SR-CHM-131 | The writer MUST always write, with their effective values (section 6.1), the elements whose Writer column in table 5.14.1 says "Always": among them `c:date1904`, `c:roundedCorners`, the style block, `c:autoTitleDeleted`, `c:varyColors` where the group allows it, `c:plotVisOnly`, `c:dispBlanksAs`, the group `c:marker` of 2D line groups, series `c:smooth`, `c:invertIfNegative` and `c:bubble3D` where the table lists them, axis `c:delete` and `c:auto`, title and legend `c:overlay`, `c:legendPos`, and the six `c:show…` flags of every non-deleted `c:dLbls` and `c:dLbl`, so that the way Office handles an absent element never decides the result. | P0 | M4 | R, C |
| SR-CHM-132 | Other optional elements and attributes MUST be written when the model declares them or they were present on read, and omitted otherwise, even when the value equals the schema default; the reader MUST record which optional elements were present for this purpose, and the writer MUST write children in schema order and attributes in schema declaration order. | P0 | M4 | R, C |
| SR-CHM-133 | Values MUST be written culture-invariant: `CT_Boolean@val` as `1` or `0` and never omitted; integers without sign or leading zeros; `xsd:double` values in the shortest form that round-trips (`double.ToString("R", CultureInfo.InvariantCulture)`), so that `1.1000000000000001` read from a file is written as `1.1`; never `NaN` or infinities; and percentage unions as SR-CHM-032 states. | P0 | M4 | U |
| SR-CHM-134 | Series `c:idx` and `c:order`, point, label and legend-entry indices and axis IDs MUST be written as the model holds them; a new axis MUST get the largest axis ID of the chart plus one (1 for the first axis), and a new series the smallest unused `c:idx` and the largest `c:order` plus one, unless the operation that creates it states otherwise (section 4.17). | P0 | M4 | U, R |
| SR-CHM-135 | Unknown elements, attributes and extensions in every chart-family part (`c:`, `cx:`, `cs:` and the chart drawing) MUST be re-emitted at their anchors ([01](01-architecture.md) §6.4) with the relationship references inside them remapped (FR-PPTX-108), and preserved content MUST be deleted or cloned with its node. | P0 | M4 | R |
| SR-CHM-136 | A chart, chartEx, chart style, color style, chart drawing, theme-override or embedded-workbook part MUST be copied byte for byte when it and its relationship targets are unchanged since load (FR-ARC-050, [21](21-pptx-io.md) §6.6); a chart part MUST become dirty when any of its model nodes, caches (a refresh at save included) or relationships change, and the hosting part MUST become dirty when the frame, its `mc:AlternateContent` block or its fallback changes. | P0 | M4 | R |
| SR-CHM-137 | Chart output MUST be byte-identical for identical model, options and services (constraint C8): chart-family parts MUST declare on their root element only the root namespace (`c`, `cx` or `cs`; `c` and `cdr` for chart drawings), then `a`, `r` and `mc` when used ([06](06-packaging.md) FR-PKG-280), with extension namespaces on their `c:ext` (SR-CHM-085); GUIDs the writer creates (new field runs, and `cx:series@uniqueId` if T16.16.01 observation shows that PowerPoint needs one) MUST be derived from the part name and the element position; and identical charts MUST produce identical snapshot requests. | P0 | M4 | R, U |

## 6. Behaviour and algorithms

### 6.1 Effective formatting chain

Effective values are computed by the effective-value resolver of [01](01-architecture.md) §6.3. Each property group of a chart element is resolved separately: fill, line, effects, 3D, marker, label settings and each run property. The first level that declares the property wins.

1. **Declared**: on the element itself (`c:spPr`, `c:txPr`, `c:marker`, `c:dLbl`, `cx:dataPt` and so on).
2. **Inherited**: declared on the element's inheritance parent, following the parent chain in the table below.
3. **Automatic**: derived from the chart style (`c14:style`, else `c:style`, else 2) and the series or point color index (section 6.2), for data elements and for structural elements (chart area, plot area, walls, floor, gridlines, axes, up/down bars, lines).
4. **Theme**: theme fonts and colors ([08]), through the chart's theme override and color map override when present.
5. **Default**: the built-in defaults of section 6.3 and table 5.14.1.

The chart style and color style parts (`cs:`) are not consulted for effective values. PowerPoint draws absent formatting from `c:style`, and Office writes explicit formatting whenever it applies a style part (observed behaviour, verified by TR-CHM-008). The parts are used only by the style operations of FR-CHM-202.

| Element | Inheritance parent chain (level 2) |
|---|---|
| Data point (`c:dPt`) | Series |
| Point marker | Series marker. The `c:marker` of a 2D line group has no effect (observed) |
| Point data label (`c:dLbl`) | Series `c:dLbls`, then group `c:dLbls` |
| Series data labels | Group `c:dLbls` |
| Legend entry text | Legend `txPr`, then chart-space `txPr` |
| Axis title, display-unit label | Chart-space `txPr` (an axis's own `txPr` applies to tick labels only) |
| Tick labels | Axis `txPr`, then chart-space `txPr` |
| Trendline label | Chart-space `txPr` |
| Data table text | Data table `txPr`, then chart-space `txPr` |
| Chart title | Chart-space `txPr`, whose size counts 1.2 times (observed) |
| Any other text | Chart-space `txPr` |

For text, a rich body's own run properties come first, then its paragraph's `a:pPr/a:defRPr`, then the chain above.

The resolver returns `EffectiveShapeFormat` and `EffectiveRunProperties`. Each carries its source level (Declared, Inherited, Automatic, Theme, Default) and the contributing node, which serves the explain API (FR-CHM-194, FR-CHM-401).

### 6.2 Automatic colors and formatting

PowerPoint's automatic chart formatting is not published by a standard. The rules below were measured in charts that the team wrote and PowerPoint drew ([notes](../notes/chart-observations.md)): all 48 styles, 1 to 60 series and three themes, within 2 of 255 per channel. Those of extended charts are provisional. Every constant lives in the internal `AutomaticChartFormatting` table, so calibration does not change code.

**Color index.** The index k is the series `c:idx`. When the effective `VaryColors` is true and the chart has exactly one plotted series, or the group belongs to the pie family, k is the point index.

**Style number.** N = `c14:style` − 100 when present and understood, else `c:style`, else 2. The style's column is c = ((N − 1) mod 8) + 1 and its row is r = ((N − 1) div 8) + 1.

In the tables, `shade p` and `tint p` are the DrawingML transforms with p percent.

| Column c | Palette |
|---|---|
| 1 | Grayscale: `tx1` with `tint` 88, 55, 78, 92, 70, 30 for k mod 6 (row 6: 5, 55, 78, 15, 70, 30) |
| 2 | Colorful: `accent((k mod 6) + 1)` |
| 3–8 | Monochrome on `accent(c − 2)` |

**Ramp.** Let n be the number of color indices in use: the highest index of the chart plus one. The ramp R(color, i, m) gives color i of m. With d = m + 1 and p = 2(i + 1):

- p < d: `shade` ⌊(30d + 70p) / d⌋;
- p = d: the color itself;
- p > d: `tint` ⌈(30d + 140(m − i)) / d⌉.

The monochrome columns use R(accent, k, n). Columns 1 and 2 vary the color of each cycle of six: R(color, k div 6, n div 6 + 1).

**Rows.** The row selects entries of the theme's format scheme, with the index color as placeholder color:

| Row r | Fill | Line of filled elements | Effect | Width of series lines, in widths of the first theme line |
|---|---|---|---|---|
| 1 | 1 | none | none | 3 |
| 2 | 1 | first theme line in `bg1` | 1 | 5 |
| 3 | 3 | none | 2 | 5 |
| 4 | 3 | none | 3 | 7 |
| 5 | 1 | first theme line, `shade 50` of the index color (columns 1 and 3–8: of the palette's base color) | none | 5 |
| 6 | 3 | none | 3 | 5 |

**Per-kind automatic formatting**

- **Bars, areas, pie slices, bubbles, surfaces:** fill, line and effect of the row.
- **Lines** (line, scatter, radar): the first theme line in the index color with the width of the row; round joins and round ends, also when the theme line is flat.
- **Markers:** the fill and effect of the row, with the first theme line in the index color. The symbol cycles diamond, square, triangle, x, star, circle, plus, dot, dash by k mod 9; when the points of a line vary, k is the index of the point. An automatic size is twice the width of the series line, declared or automatic, plus 3 pt without the fraction; a declared symbol without a size has 5 pt.
- **Inverted negatives:** when `InvertIfNegative` is true, negative points use `InvertedFillColor` when set, else white (`FFFFFF`, not a theme color), with the first theme line in `tx1` (row 5: the line of the row).
- **Surface bands:** band b uses color index b, unless the first series has a fill or a line, which all bands then have (measured); a new surface or contour chart therefore gets no series formats. A contour chart uses the same bands seen from above.
- **Structural elements**, with lines of the first theme line:

| Element | Rows 1–4 | Row 5 | Row 6 |
|---|---|---|---|
| Chart area | no fill, no line | `bg1`; line `tx1 tint 75` | `tx1`; no line |
| Plot area, walls, floor | no fill | `tx1 tint 20` (columns 1, 2) or `accent tint 20` | `tx1 tint 95` |
| Axis lines, major gridlines | `tx1` | `tx1` | `bg1` |
| Minor gridlines | `tx1 tint 50` | `tx1 tint 50` | `tx1 tint 90` |
| Data table lines | `tx1 tint 75` | `tx1 tint 75` | `bg1` |
| High-low, drop, series and leader lines, error bars, trendlines | `tx1` | `tx1` (columns 1, 2) or `tx1 shade 25` | `bg1` |

  In a file of Office 2007, and in every chart that has `c14:style` (measured in PowerPoint 16.0 build 20625), axis lines and major gridlines are `tx1 tint 75` in rows 1–5.
- **Up and down bars** take fill and effect of the row in these colors, with the first theme line in `tx1` in rows 1 and 2, in `tx1` or `accent shade 25` in row 5, and none in the others:

| Columns | Up | Down |
|---|---|---|
| 1 | `tx1 tint 25` | `tx1 tint 85` |
| 2 | `tx1 tint 5` (row 6 `bg1`) | `tx1 tint 95` (row 6 `tx1`) |
| 3–8 | `accent tint 25` | `accent shade 25` |

  In row 5 the up bars are `bg1`.
- **Extended charts:**
  - Treemap and sunburst: the color index is the top-level branch index, and descendants use the branch color (sunburst rings lighten by `lumMod 80000 lumOff 20000` per level, provisional).
  - Waterfall: Increase `accent1`, Decrease `accent2`, Total `accent3` (observed, verified by TR-CHM-009).
  - Histogram: `accent1`. The Pareto line `accent2`.
  - Funnel: `accent1`, or per point when varied.
  - Box-and-whisker: per series.
  - Region map: a two-color scale from `accent1` at `lumMod 20000 lumOff 80000` to `accent1` unless `ValueColors` is declared.

### 6.3 Chart text defaults

| Element | Font | Size | Bold | Color |
|---|---|---|---|---|
| Chart title | Theme minor font, by script | [17] §6.2.1 | [17] §6.2.1 | `tx1` (rows 1–5), `bg1` (row 6) |
| Axis titles, display-unit labels | Theme minor font | 10 pt | yes | as above |
| Tick labels, legend, data labels, data table, trendline labels | Theme minor font | 10 pt | no | as above |

- These defaults apply only when neither the element nor its chain declares the property (section 6.1). They describe PowerPoint's behaviour for files without explicit text formatting (observed behaviour, verified by TR-CHM-010). A chart-space size reaches all text; chart titles are 1.2 times as large ([17] §6.2.1).
- Rich text whose first paragraph has no `a:defRPr` takes nothing from the chart: it is 18 pt, regular, in Arial (measured). PowerSharp therefore writes an empty `a:defRPr` with the rich text that it creates.
- `Chart.SetTextProperties(RunProperties properties, bool clearOverrides = false)` gives the declared properties to the chart-space `txPr`. With `clearOverrides`, the titles, labels, axes, the legend and the data table lose their own values of these properties.
- The effective language of chart text is the run's `lang`, else the chart's `c:lang`, else the presentation's default language ([11]).
- Numbers in labels use `ChartWorkbookOptions.FormatCulture` (default invariant, constraint C7).
- Automatic names use these English defaults; chapter 17's `ChartStrings` may localize them at render time:
  - Series: "SeriesN".
  - Trendlines: "Linear (S)", "Expon. (S)", "Log. (S)", "Poly. (S)", "Power (S)", "P per. Mov. Avg. (S)", where S is the series name and P the period.
  - Title placeholder: "Chart Title".

### 6.4 Chart type presets

`Chart.Type` and `ChartSeries.Type` are derived with this table, and `AddChart` and `SetType` create its configurations. "Markers" means the series' effective marker symbol is not None; "lines" means the series' effective line is not `a:noFill`. Every preset not listed as 3D uses the 2D group element.

| ChartType | Group element and settings | Series features | Axes |
|---|---|---|---|
| ClusteredColumn | `c:barChart`, barDir col, grouping clustered, gapWidth 219, overlap −27 (provisional new-chart defaults) | | cat + val |
| StackedColumn | barChart col stacked, overlap 100 | | cat + val |
| PercentStackedColumn | barChart col percentStacked, overlap 100 | | cat + val |
| ClusteredColumn3D | `c:bar3DChart` col clustered, shape box | | cat + val |
| StackedColumn3D | bar3DChart col stacked, box | | cat + val |
| PercentStackedColumn3D | bar3DChart col percentStacked, box | | cat + val |
| Column3D | bar3DChart col standard, box | | cat + val + ser |
| ClusteredCylinder, StackedCylinder, PercentStackedCylinder | bar3DChart col clustered, stacked or percentStacked, shape cylinder | | cat + val |
| Cylinder3D | bar3DChart col standard, cylinder | | cat + val + ser |
| ClusteredCone, StackedCone, PercentStackedCone | bar3DChart col, shape cone | | cat + val |
| Cone3D | bar3DChart col standard, cone | | cat + val + ser |
| ClusteredPyramid, StackedPyramid, PercentStackedPyramid | bar3DChart col, shape pyramid | | cat + val |
| Pyramid3D | bar3DChart col standard, pyramid | | cat + val + ser |
| Line, StackedLine, PercentStackedLine | `c:lineChart` grouping standard, stacked or percentStacked; group marker true | markers None | cat + val |
| LineWithMarkers, StackedLineWithMarkers, PercentStackedLineWithMarkers | lineChart as above | markers present | cat + val |
| Line3D | `c:line3DChart` standard | | cat + val + ser |
| Pie | `c:pieChart`, varyColors true | explosion 0 | none |
| Pie3D | `c:pie3DChart`, varyColors true | explosion 0 | none |
| PieOfPie | `c:ofPieChart` ofPieType pie | | none |
| BarOfPie | ofPieChart ofPieType bar | | none |
| ExplodedPie | pieChart | series explosion greater than 0 | none |
| ExplodedPie3D | pie3DChart | series explosion greater than 0 | none |
| ClusteredBar, StackedBar, PercentStackedBar | barChart barDir bar, clustered, stacked or percentStacked | | cat (left) + val (bottom) |
| ClusteredBar3D, StackedBar3D, PercentStackedBar3D | bar3DChart bar, box | | cat + val |
| ClusteredHorizontalCylinder, StackedHorizontalCylinder, PercentStackedHorizontalCylinder | bar3DChart bar, cylinder | | cat + val |
| ClusteredHorizontalCone, StackedHorizontalCone, PercentStackedHorizontalCone | bar3DChart bar, cone | | cat + val |
| ClusteredHorizontalPyramid, StackedHorizontalPyramid, PercentStackedHorizontalPyramid | bar3DChart bar, pyramid | | cat + val |
| Area, StackedArea, PercentStackedArea | `c:areaChart` standard, stacked or percentStacked | | cat + val |
| Area3D | `c:area3DChart` standard | | cat + val + ser |
| StackedArea3D, PercentStackedArea3D | area3DChart stacked or percentStacked | | cat + val |
| ScatterWithMarkers | `c:scatterChart` scatterStyle lineMarker | lines absent (`a:noFill`), markers | val + val |
| ScatterWithStraightLinesAndMarkers | scatterChart lineMarker | lines, markers, smooth false | val + val |
| ScatterWithStraightLines | scatterChart lineMarker | lines, markers None, smooth false | val + val |
| ScatterWithSmoothLinesAndMarkers | scatterChart smoothMarker | lines, markers, smooth true | val + val |
| ScatterWithSmoothLines | scatterChart smoothMarker | lines, markers None, smooth true | val + val |
| HighLowClose | `c:stockChart` with three series, hiLowLines | lines absent, markers on the close series | cat (or date) + val |
| OpenHighLowClose | stockChart with four series, hiLowLines, upDownBars | lines absent | cat + val |
| VolumeHighLowClose | barChart clustered (volume) on primary + stockChart with three series on secondary | | cat + val, cat (deleted) + val |
| VolumeOpenHighLowClose | barChart (volume) + stockChart with four series, upDownBars | | as above |
| Surface3D | `c:surface3DChart` wireframe false | | cat + val + ser |
| WireframeSurface3D | surface3DChart wireframe true | | cat + val + ser |
| Contour | `c:surfaceChart` wireframe false, view3D rotX 90, rotY 0, rAngAx 0, perspective 0 (PowerPoint takes an absent `c:rAngAx` as 1 and draws the chart from the side, measured) | | cat + val + ser |
| WireframeContour | surfaceChart wireframe true, same view | | cat + val + ser |
| Doughnut | `c:doughnutChart` holeSize 50 (new charts), varyColors true | explosion 0 | none |
| ExplodedDoughnut | doughnutChart | series explosion greater than 0 | none |
| Bubble | `c:bubbleChart` | bubble3D false | val + val |
| BubbleWith3D | bubbleChart | bubble3D true | val + val |
| Radar | `c:radarChart` radarStyle marker | markers None | cat + val |
| RadarWithMarkers | radarChart marker | markers present | cat + val |
| FilledRadar | radarChart filled | | cat + val |
| Treemap | `cx:` series layoutId treemap | | none |
| Sunburst | `cx:` sunburst | | none |
| Histogram | `cx:` clusteredColumn with `cx:binning` (or aggregation) | | cat + val |
| Pareto | `cx:` clusteredColumn with binning or aggregation + paretoLine (`ownerIdx`) | | cat + val + val (percentage) |
| BoxAndWhisker | `cx:` boxWhisker | | cat + val |
| Waterfall | `cx:` waterfall | | cat + val |
| Funnel | `cx:` funnel | | cat |
| RegionMap | `cx:` regionMap | | none |
| Combination | more than one distinct series type | | per group |
| Unknown | any configuration not listed (for example a bar3DChart mixing series shapes) | | per file |

Matching rules:

1. A series' type is found by its group's row first and then its features.
2. For bar3DChart, a series `c:shape` overrides the group shape.
3. A chart's type is the common type of its plotted series, or Combination.
4. Allowed data-label positions per kind:
   - clustered bars: Center, InsideEnd, InsideBase, OutsideEnd
   - stacked bars: Center, InsideEnd, InsideBase
   - line, scatter, bubble: Center, Left, Right, Top, Bottom
   - pie, also in 3D, and of-pie: BestFit, Center, InsideEnd, OutsideEnd (measured in PowerPoint 16.0)
   - area, doughnut, radar, surface, the other 3D kinds and extended charts: none, so the label sits at the default position (verified by TR-CHM-007).

### 6.5 Combination rules and axis groups

**Axis roles**

1. Axis pairs are taken from the groups in file order. The pair of the first group with axes is primary; any other pair is secondary.
2. Within a pair, the category or date axis is the category role and the value axis the value role.
3. For scatter and bubble groups, both axes are value axes. The one whose position is bottom or top is the X axis (category role), and the other the Y axis (value role).
4. The third axis of a 3D group is the series axis.
5. `GetAxis` returns the axis for a role, or null.

**Rules for editing.** Reading accepts any combination the schema allows (FR-CHM-245).

| Rule | Statement | Violation |
|---|---|---|
| R1 | A 3D group is the only group of its plot area | Mixed2DAnd3D |
| R2 | An extended chart holds only extended series of one layout; the only pairing allowed is clusteredColumn with paretoLine | ExtendedNotCombinable |
| R3 | Bubble and surface groups are alone | TypeNotCombinable |
| R4 | Pie-family groups (pie, doughnut, of-pie) are alone | AxesNotCombinable |
| R5 | A radar group combines only with radar series, which join the same group | AxesNotCombinable |
| R6 | A stock group combines with at most one bar group: the bar group on the primary axis group, the stock group on the secondary | TypeNotCombinable |
| R7 | At most two axis groups, at most one group of a kind per axis group, and scatter series only on an axis group that has no category-based group | TooManyAxisGroups or AxesNotCombinable |

**Secondary axes**

- Moving a series to the secondary axis group of an axis-based kind creates, when missing:
  - a secondary value axis positioned right (top for bar direction) that crosses the secondary category axis at its maximum;
  - a secondary category axis positioned bottom (left for bar direction) and deleted;
  - each referencing the other through `c:crossAx`.
- Axis IDs are allocated deterministically from the chart's largest ID plus one.
- When the last series leaves the secondary axis group, the secondary axes are removed.

### 6.6 Legend entries and indexing

1. **Point-based legend.** The legend lists points when either holds:
   - the chart's only plotted group is pie-family (for doughnuts with several series, one entry for each category up to the longest series);
   - the chart has exactly one plotted series and its group's effective `VaryColors` is true.

   Entry text is the category label: blank when the categories have none for the point, and the point number, from 1, when the series has no categories.
2. **Series-based legend.** Otherwise the legend lists series in plot order (`Chart.Series`); entry text is the effective series name.
3. **Trendlines.** After all series, one entry per trendline, series by series, with its effective name.
4. **Surface charts.** One entry per value band, the top band first, with text "a-b" formatted with the value axis's format. The model lists the bands when the value axis declares its minimum, maximum and major unit; otherwise they follow from the automatic scale, which depends on the layout, so the renderer passes them, and the reader does not report an entry index with PS1624.
5. **Extended charts.**
   - Waterfall lists Increase, Decrease and Total.
   - Treemap and sunburst list top-level branches.
   - Region maps list the color scale.
   - The other layouts list series.

The entry index is the zero-based position in this enumeration, deleted entries included. `c:legendEntry@idx` refers to that position (observed). When a series is removed or moved, overrides are re-indexed so that each override stays with its series, trendline or point. Overrides whose target disappears are dropped. An override index beyond the enumeration is preserved and reported as PS1624.

### 6.7 Automatic title

1. **No `c:title` element.** If `AutoTitleDeleted` is false and the chart has exactly one plotted series, an automatic title shows that series' effective name. Otherwise there is no title.
2. **`c:title` without `c:tx`.** The text is the series name when exactly one series is plotted, otherwise "Chart Title".
3. **`c:title` with `c:tx`.** The rich text or the reference's cached text is shown.
4. **Extended charts.** The same rules apply to `cx:title`.

These rules are observed PowerPoint behaviour. `GetEffectiveText` and DeckView return the resulting text, or null when no title shows.

### 6.8 Data API semantics and workbook layout

**Default layout of a new chart's workbook.** It is on `Sheet1` with `PlotBy` Columns, which is PowerPoint's arrangement (observed). A table part `Table1` covers A1 to the last used cell.

| Kind | Layout |
|---|---|
| Category charts (column, bar, line, area, pie, doughnut, radar, surface, stock without volume) | A1 empty. Series names in B1, C1, …. Categories in A2 down. Each series' values below its name |
| Multi-level categories | Outer levels in columns left of the leaf column; series columns start after the leaf column |
| Scatter | X values in column A from A2; each series' Y values in its own column with the name in row 1; every series shares the X range unless given its own |
| Bubble | Column A X values. For each series, a Y column and a size column; the name sits over the Y column |
| Stock | Dates or categories in column A, then Volume (volume types), Open (OHLC types), High, Low and Close |
| Treemap and sunburst | Hierarchy levels outer to inner from column A, then the size column |
| Histogram and Pareto | One value column per series |
| Box-and-whisker | Category column, then one value column per series |
| Waterfall and funnel | Category column and one value column |
| Region map | Geography columns (country or region, then state, county, postal code) followed by the value column |

**References.** Series names reference their header cell (`Sheet1!$B$1`). Categories reference `Sheet1!$A$2:$A$n`, and values `Sheet1!$B$2:$B$n`. All are absolute, and sheet names are quoted when needed.

**Editing.**

- `AddSeries` inserts a column after the last series column (a row under `PlotBy` Rows) and shifts any cells to the right through `Worksheet.InsertColumns`, so formulas stay valid.
- `RemoveSeries` with `clearCells` deletes that column.
- `SetValues` with a longer or shorter list moves the end of the range, and the table is resized (FR-CHM-283).
- Category edits change the shared category range of every series in the axis group.

**Sample data.** When `AddChart` receives no data, it writes a team-authored sample: four categories, "Category 1" to "Category 4", and three series, "Series 1" to "Series 3", with fixed values chosen to show the chart type clearly. Kind-specific samples are provided for scatter, bubble, stock, surface and the extended layouts. Data are given with `NewChartData` and `NewChartSeries`.

**Extended charts.** New treemaps and sunbursts show category names, new waterfalls and funnels values. Gap widths are 50 for waterfalls, 6 for funnels and 0 for histograms and Pareto charts. `SwitchRowColumn` is refused. A new extended chart takes its look from its style part, not from explicit formats.

**New-chart defaults.**

- Automatic title shown (`c:title` without `c:tx`).
- Legend at the bottom for multi-series and pie-family charts; no legend for other single-series charts.
- Major gridlines on the value axis.
- No tick marks on either axis (`c:majorTickMark` and `c:minorTickMark` none). They are written, because an absent element means cross.
- Explicit formatting from the PowerSharp default style.
- `c:roundedCorners` false.
- `c:dispBlanksAs` gap.

**Date categories.** When every non-blank category of the first series is a number whose effective format is a date format (section 6.13), `SetCategoryKindAutomatically` turns the category axis into a date axis with `c:auto` true. Otherwise it is a text category axis. Text X values in scatter series plot as 1, 2, 3 … ([17]).

**Data range.** `GetDataRange` returns the smallest rectangle containing every series name, category and value reference when they all lie on one sheet and form exactly that rectangle in the layout above; otherwise it returns null. `SetDataRange(range, plotBy)` rebinds all series from the rectangle in the layout above, keeps the formatting of series that keep their position, creates series for new columns or rows, and removes series beyond the new range.

### 6.9 Cache refresh and workbook recovery

**Refresh.** `Refresh` (FR-CHM-340) runs these steps:

1. Recalculate per `ChartWorkbookOptions.Calculation` (section 6.12).
2. For each reference in the chart (series names, categories, values, X, Y, sizes, color values, entity IDs, error values, label ranges, title and label text references), resolve its cells and rewrite its cache from them (FR-CHM-341, section 6.15 for hidden cells, blanks and errors).
3. Set `IsCacheStale` false and increment the version once.

**Recovery.** Recovery (FR-CHM-343) builds a new Xlsx workbook from caches. It applies when the embedded workbook is missing, unreadable or not editable, or when `SourceKind` is None but reference dimensions exist.

1. Create `Sheet1` and a table from the default template (section 5.13).
2. For every distinct reference formula, take its sheet and cell addresses from the formula when they parse. Write the cache values into those cells, creating sheets by name.
3. When a formula does not parse, lay the values out in the default layout of section 6.8 instead, and rewrite the formula to the new cells.
4. Store number formats from cache format codes.
5. Report PS1607 or PS1608, and record in DeckView Full that the workbook was recovered.

Literal-only charts are not recovered unless `CreateWorkbookFromCaches` is called (FR-CHM-255). That call follows the same steps with the default layout.

### 6.10 Switch row and column

`SwitchRowColumn` transposes the chart's data rectangle.

1. Require `GetDataRange` to be non-null. Otherwise throw `InvalidOperationException` ("series references do not form one rectangle").
2. Flip `PlotBy`. The former categories become series names, and the former series names become categories.
3. Rebind every series by the layout of section 6.8 for the new orientation.
4. Keep the formatting of series by position: new series k takes the explicit format of old series k when it exists, and automatic formatting otherwise. Drop point-level overrides, because points change meaning.
5. Refresh the caches.

The workbook cells themselves are not moved.

### 6.11 Formula grammar and function set

Formula text follows ECMA-376-1:2016 §18.17, which defines formula syntax, operators, error values and the predefined functions. The [MS-XLSX] extensions for future functions and dynamic arrays also apply. Where Excel behaves in a way that neither publishes, this section says so, and a TR row in section 10 checks the behaviour against workbooks the team creates in Excel.

The members below complete section 3.15 for sections 4.18 to 4.21 and 6.11 to 6.14.

```csharp
namespace PowerSharp.Spreadsheet;

public sealed class ChartWorkbook                        // additions to section 3.15
{
    public DefinedName AddDefinedName(string name, string formula, int? localSheetIndex = null);
    public void RemoveDefinedName(DefinedName name);
}
public sealed record DefinedName(string Name, string Formula, int? LocalSheetIndex, bool Hidden);   // Formula without '='

public sealed class Worksheet                            // additions to section 3.15; zero-based indices
{
    public void InsertRows(int row, int count);
    public void DeleteRows(int row, int count);
    public void InsertColumns(int column, int count);
    public void DeleteColumns(int column, int count);
}

public sealed class SpreadsheetTable
{
    public string Name { get; }
    public string DisplayName { get; }
    public CellRange Range { get; }                      // header, data and totals rows
    public int HeaderRowCount { get; }                   // 0 or 1
    public int TotalsRowCount { get; }                   // 0 or 1
    public IReadOnlyList<string> Columns { get; }        // x:tableColumn@name in order
}

public sealed class Cell                                 // addition to section 3.15
{
    public EvaluationTrace Explain(EvaluationTraceOptions? options = null);   // Enhancement, section 6.12.9
}

namespace PowerSharp.Charts;
public sealed record ExternalWorkbookLinkOptions        // ChartData.LinkExternalWorkbook
{
    public bool UpdateChartData { get; init; } = true;
    public bool AutoUpdate { get; init; }
}
```

#### 6.11.1 Tokens

Formula text is stored without the leading `=`.

| Token | Form | Notes |
|---|---|---|
| Number | Digits, an optional `.` and digits, and an optional exponent (`E` or `e`, an optional sign, digits) | Invariant: `.` is the decimal point and there are no group separators. A sign is a unary operator |
| String | `"` characters `"`, with `""` standing for one quote | At most 255 characters, as in Excel. A longer string is a syntax error |
| Boolean | `TRUE`, `FALSE` (any case) | `TRUE(` and `FALSE(` are function calls |
| Error | `#NULL!`, `#DIV/0!`, `#VALUE!`, `#REF!`, `#NAME?`, `#NUM!`, `#N/A`, `#GETTING_DATA`, `#SPILL!`, `#CALC!` (any case) | Error constants |
| Array constant | `{`, rows separated by `;`, values separated by `,`, `}` | Values are numbers (with an optional leading `-`), strings, booleans and errors. Rows have equal length. No references and no nesting |
| Cell | An optional `$`, 1 to 3 column letters (any case), an optional `$`, row digits | Columns A to XFD and rows 1 to 1,048,576. A letters-then-digits token outside the grid is a name |
| Column or row range | `A:C`, `$A:$C`, `1:3`, `$1:$3` | Whole columns or rows |
| Sheet prefix | `Name!`, `'Quoted name'!`, `Sheet1:Sheet3!`, `[n]Sheet1!` | A name is written unquoted only when it consists of letters, digits, `_` and `.`, does not start with a digit, and does not look like an A1 or R1C1 reference. Other names are quoted, with `'` doubled. `[n]` is the 1-based position in `x:externalReferences` |
| Name | A letter, `_` or `\`, then letters, digits, `_`, `.` or `\` | Up to 255 characters, case-insensitive. `R`, `C` (any case) and text that reads as an A1 or R1C1 reference are not names |
| Function call | A name followed by `(` | Arguments are separated by `,`. An empty argument is a missing argument. At most 255 arguments |
| Prefixes | `_xlfn.`, `_xlfn._xlws.`, `_xlpm.` | Read case-insensitively and stripped in `Cell.Formula`. Written as the stored-as column of section 6.11.8 states |
| Structured reference (P2) | `Table1[Column]`, `Table1[#All]`, `Table1[[#This Row],[Column]]`, `Table1[[Col1]:[Col3]]` | In column names, `'` escapes `[`, `]`, `#` and `'` |
| Spill reference (P2) | A reference followed by `#` | Stored as `_xlfn.ANCHORARRAY(reference)` |
| Implicit intersection (P2) | `@` before an operand | Stored as `_xlfn.SINGLE(operand)` |
| White space | Spaces, CR and LF | Kept in the stored text. A space between two references is the intersection operator |

#### 6.11.2 Grammar and precedence

The grammar below uses `/` for alternatives, `*( )` for zero or more repetitions and `[ ]` for an optional part. Rules are listed from the lowest to the highest precedence.

```
formula        = expression
expression     = comparison
comparison     = concat *( compare-op concat )
compare-op     = "=" / "<>" / "<=" / ">=" / "<" / ">"
concat         = additive *( "&" additive )
additive       = multiplicative *( ( "+" / "-" ) multiplicative )
multiplicative = power *( ( "*" / "/" ) power )
power          = percent *( "^" percent )
percent        = unary *( "%" )
unary          = *( "+" / "-" ) [ "@" ] union
union          = intersection *( "," intersection )   ; see the comma rule below
intersection   = range *( " " range )
range          = primary *( ":" primary ) [ "#" ]
primary        = number / string / boolean / error / array-constant
               / cell-reference / area-reference / structured-reference / name
               / function-call / "(" expression ")"
function-call  = [ prefix ] function-name "(" [ argument *( "," argument ) ] ")"
argument       = [ expression ]                        ; empty means a missing argument
```

The comma rule:

- Inside a function's argument list, a comma separates arguments. A union inside an argument must therefore be parenthesized, as in `SUM((A1,C1))`.
- Inside other parentheses, and at the top level of a defined name or chart reference, a comma is the union operator.
- At the top level of a cell formula, a comma is a syntax error.

| Level | Operators | Meaning | Notes |
|---|---|---|---|
| 1 (highest) | `:` | Range: the smallest range containing both operands | Both operands are references on one worksheet; otherwise `#VALUE!` |
| 2 | space | Intersection | An empty intersection gives `#NULL!` |
| 3 | `,` | Union (multi-area reference) | Only where the comma rule allows it |
| 4 | prefix `-`, `+`, `@` | Negation, identity, implicit intersection | Binds tighter than `^`: `-2^2` is 4 |
| 5 | postfix `%` | Division by 100 | `50%` is 0.5 |
| 6 | `^` | Exponentiation | Left-associative: `2^3^2` is 64 |
| 7 | `*`, `/` | Multiplication, division | Division by zero gives `#DIV/0!` |
| 8 | `+`, `-` | Addition, subtraction | |
| 9 | `&` | Concatenation | A result over 32,767 code units gives `#VALUE!` |
| 10 (lowest) | `=`, `<>`, `<`, `<=`, `>`, `>=` | Comparison | Section 6.11.4 |

#### 6.11.3 Coercion

| Value | As a number | As text | As a boolean |
|---|---|---|---|
| Number x | x | Section 6.11.3.1 | TRUE when x ≠ 0 |
| Text s | Section 6.11.7, else `#VALUE!` | s | `TRUE` or `FALSE` in any case, else `#VALUE!` |
| Boolean | 1 or 0 | `TRUE` or `FALSE` | Itself |
| Empty cell or missing argument | 0 | Empty text | FALSE |
| Error | The error | The error | The error |
| Single-cell reference | Coerces the cell's value | Coerces the cell's value | Coerces the cell's value |
| Multi-cell reference or array, where one value is expected | By implicit intersection or lifting (section 6.12.7) | Same | Same |

6.11.3.1 Number to text. A number becomes the shortest text that shows it rounded to 15 significant digits. Trailing zeros and a trailing decimal point are removed, and no group separators are used. The text is in fixed notation when the decimal exponent e of the rounded value satisfies −10 < e < 15. Otherwise it is in scientific notation, `d.ddddddddddddddE+dd`, with trailing mantissa zeros removed. So `1/3&""` gives `0.333333333333333` and `10^15&""` gives `1E+15`. The exponent thresholds are observed Excel behaviour, verified by a TR row in section 10.

#### 6.11.4 Comparison

1. Errors propagate; the left operand's error wins.
2. An empty operand takes the type of the other operand, as 0, empty text or FALSE. Two empty operands are equal.
3. Values of different types order as numbers, then text, then booleans. For such a pair `=` is FALSE and `<>` is TRUE.
4. Numbers are equal when both round to the same 15-significant-digit decimal (observed Excel behaviour, verified by a TR row in section 10). Otherwise they compare by numeric value.
5. Text compares case-insensitively. Both operands are upper-cased by the invariant mapping of each UTF-16 code unit, then compared ordinally. This is a documented deviation: Excel orders `<` and `>` by a locale collation, so the two can differ for punctuation and accented letters. `=` and `<>` agree with Excel whenever two texts differ only in letter case.
6. FALSE orders before TRUE.

#### 6.11.5 Aggregate arguments

Aggregates treat a value differently depending on whether it was reached through a reference or array, or passed directly as an argument.

The first table applies to SUM, PRODUCT, AVERAGE, MIN, MAX, MEDIAN, the STDEV and VAR families, SUMPRODUCT entries, and the array arguments of LARGE, SMALL, RANK, PERCENTILE and QUARTILE.

| Value | In a reference or array | As a direct argument |
|---|---|---|
| Number | Used | Used |
| Boolean | Ignored | Used as 1 or 0 |
| Text | Ignored | Converted by section 6.11.7, else `#VALUE!` |
| Empty cell | Ignored | Not applicable |
| Missing argument (`SUM(1,)`) | Not applicable | Used as 0 |
| Error | Propagates | Propagates |

The second table covers the counting and logical functions.

| Function | In a reference or array | As a direct argument |
|---|---|---|
| COUNT | Counts numbers. Ignores errors without propagating them | Counts numbers, booleans and text that converts to a number |
| COUNTA | Counts every non-empty value, including errors and empty text from formulas | Counts every argument that is not missing |
| AND, OR | Use booleans and numbers. Ignore text and empty cells. Errors propagate | Use booleans, numbers, and the text `TRUE` or `FALSE`. Other text gives `#VALUE!`. Errors propagate |

AND and OR give `#VALUE!` when no usable value remains.

#### 6.11.6 Criteria

These rules apply to SUMIF, SUMIFS, COUNTIF, COUNTIFS, AVERAGEIF, AVERAGEIFS, MAXIFS and MINIFS.

1. A criterion that is a number or boolean matches cells equal to it. A criterion that is an error matches cells holding the same error. Errors in a criteria range match nothing else.
2. A text criterion is split into an optional operator prefix (`=`, `<>`, `<`, `<=`, `>` or `>=`) and an operand.
3. When the operand converts to a number by section 6.11.7 (dates included), the comparison is numeric against numeric cells. Text cells whose content converts to that number also match `=` (observed Excel behaviour, verified by a TR row in section 10). `<>` matches every cell that does not match `=`.
4. Otherwise the comparison is textual and case-insensitive. With `=` or no prefix, `*` matches any sequence, `?` matches one character, and `~` makes the next character literal. With `<`, `<=`, `>` and `>=`, text cells are ordered by section 6.11.4.
5. The empty criterion `""` matches empty cells and empty text. The criterion `"="` matches empty cells only. The criterion `"<>"` matches non-empty cells.
6. Criteria ranges, and the sum or average range, are aligned by position from their top-left cells (FR-CHM-306).

#### 6.11.7 Text to number

These rules apply to VALUE, to criteria, and to arithmetic on text. They are tried in order, and each one uses `ChartWorkbookOptions.FormatCulture`.

1. Remove leading and trailing U+0020 spaces.
2. Number. A number is an optional sign (`+` or `-`), or enclosing parentheses meaning negative; then an optional currency symbol of the culture, before or after the digits; then digits, with group separators allowed only between groups of three; then an optional decimal separator with digits; then an optional exponent; then an optional trailing `%`, which divides by 100.
3. Time: `h:mm`, `h:mm:ss` or `h:mm:ss.fff`, optionally followed by a space and the culture's AM or PM designator. The result is a fraction of a day.
4. Date: ISO 8601 `yyyy-mm-dd`, the culture's short date pattern (`m/d/yyyy` for `Invariant`), `d mmm yyyy`, `d-mmm-yyyy` or `mmm d, yyyy`, with full or abbreviated month names of the culture. The result is a serial in the workbook date system (section 6.14). A date may be followed by a space and a time.
5. Anything else gives `#VALUE!`. This is a documented deviation: Excel accepts further forms that depend on the system locale.

#### 6.11.8 Supported functions

The stored-as column gives the name written in files. Functions without a prefix there are stored as named. "Volatile" marks functions recalculated only under the rules of section 6.12.6. Argument names follow Excel's.

P0 functions (16):

| Function | Stored as | Arguments | Result |
|---|---|---|---|
| SUM | `SUM` | number1, [number2], … (1 to 255) | Sum of the numbers by section 6.11.5 |
| AVERAGE | `AVERAGE` | number1, … | The sum divided by the count; `#DIV/0!` when there are no numbers |
| MIN | `MIN` | number1, … | The smallest number; 0 when there are none |
| MAX | `MAX` | number1, … | The largest number; 0 when there are none |
| COUNT | `COUNT` | value1, … | The count of numbers by section 6.11.5 |
| COUNTA | `COUNTA` | value1, … | The count of non-empty values by section 6.11.5 |
| IF | `IF` | logical_test, [value_if_true], [value_if_false] | Only the chosen branch is evaluated. With two arguments, a false test gives FALSE. An empty argument gives 0. A text test other than `TRUE` or `FALSE` gives `#VALUE!` |
| AND | `AND` | logical1, … | TRUE when every value is TRUE (section 6.11.5) |
| OR | `OR` | logical1, … | TRUE when any value is TRUE (section 6.11.5) |
| NOT | `NOT` | logical | The negation of the coerced boolean |
| ROUND | `ROUND` | number, num_digits | Half away from zero at num_digits decimals (negative num_digits rounds left of the point). It is applied to the 15-significant-digit decimal value, so `ROUND(2.675,2)` is 2.68. num_digits is truncated to an integer |
| ABS | `ABS` | number | The absolute value |
| CONCAT | `_xlfn.CONCAT` | text1, … | The text of every value joined, with ranges and arrays in row-major order and empty cells as empty text. `#VALUE!` over 32,767 code units |
| CONCATENATE | `CONCATENATE` | text1, … (1 to 255) | The text of the arguments joined. A multi-cell range is intersected in legacy formulas and lifted element-wise in dynamic-array formulas |
| TRUE | `TRUE` | None | TRUE |
| FALSE | `FALSE` | None | FALSE |

P1 math functions (17):

| Function | Stored as | Arguments | Result |
|---|---|---|---|
| ROUNDUP | `ROUNDUP` | number, num_digits | Rounded away from zero, on the 15-significant-digit decimal value |
| ROUNDDOWN | `ROUNDDOWN` | number, num_digits | Rounded toward zero, on the 15-significant-digit decimal value |
| INT | `INT` | number | The largest integer not greater than number |
| TRUNC | `TRUNC` | number, [num_digits = 0] | Truncated toward zero at num_digits decimals |
| SIGN | `SIGN` | number | −1, 0 or 1 |
| MOD | `MOD` | number, divisor | number − divisor × INT(number ÷ divisor), so the result has the divisor's sign. `#DIV/0!` when the divisor is 0 |
| POWER | `POWER` | number, power | As `^`. `0^0`, and a negative base with a non-integer power, give `#NUM!`. Zero to a negative power gives `#DIV/0!`. Overflow gives `#NUM!` |
| SQRT | `SQRT` | number | `#NUM!` for a negative number |
| EXP | `EXP` | number | e raised to number. Overflow gives `#NUM!` |
| LN | `LN` | number | The natural logarithm. `#NUM!` for number ≤ 0 |
| LOG | `LOG` | number, [base = 10] | `#NUM!` when number or base is ≤ 0. `#DIV/0!` when base is 1 |
| LOG10 | `LOG10` | number | `#NUM!` for number ≤ 0 |
| PI | `PI` | None | The binary64 value nearest π |
| PRODUCT | `PRODUCT` | number1, … | The product by section 6.11.5. 0 when there are no numbers |
| SUMPRODUCT | `SUMPRODUCT` | array1, [array2], … | The sum of element-wise products. Arrays must have equal dimensions, else `#VALUE!`. Non-numeric entries count as 0, and errors propagate |
| RAND | `RAND` | None | Volatile. A number in [0, 1) from the generator of section 6.12.6 |
| RANDBETWEEN | `RANDBETWEEN` | bottom, top | Volatile. An integer from bottom rounded up to top rounded down, from the same generator. `#NUM!` when that range is empty |

P1 conditional functions (7):

| Function | Stored as | Arguments | Result |
|---|---|---|---|
| SUMIF | `SUMIF` | range, criteria, [sum_range] | The sum of the sum_range cells (default: range) whose range cell meets the criteria (section 6.11.6). sum_range is sized to range from its top-left cell |
| SUMIFS | `SUMIFS` | sum_range, criteria_range1, criteria1, … | The sum over positions that meet every criterion. All ranges must have equal shapes, else `#VALUE!` |
| COUNTIF | `COUNTIF` | range, criteria | The number of cells that meet the criteria |
| COUNTIFS | `COUNTIFS` | criteria_range1, criteria1, … | The number of positions that meet every criterion. Equal shapes |
| AVERAGEIF | `AVERAGEIF` | range, criteria, [average_range] | The mean of the matching numbers. `#DIV/0!` when there are none |
| AVERAGEIFS | `AVERAGEIFS` | average_range, criteria_range1, criteria1, … | As AVERAGEIF with several criteria. Equal shapes |
| COUNTBLANK | `COUNTBLANK` | range | The number of empty cells and cells holding empty text |

P1 statistical functions (15):

| Function | Stored as | Arguments | Result |
|---|---|---|---|
| MEDIAN | `MEDIAN` | number1, … | The middle value, or the mean of the two middle values. `#NUM!` when there are no numbers |
| STDEV, STDEV.S | `STDEV`, `_xlfn.STDEV.S` | number1, … | The sample standard deviation √(Σ(x − mean)² ÷ (n − 1)). `#DIV/0!` when n < 2 |
| STDEV.P | `_xlfn.STDEV.P` | number1, … | The population standard deviation √(Σ(x − mean)² ÷ n). `#DIV/0!` when n = 0 |
| VAR, VAR.S | `VAR`, `_xlfn.VAR.S` | number1, … | The sample variance. `#DIV/0!` when n < 2 |
| VAR.P | `_xlfn.VAR.P` | number1, … | The population variance. `#DIV/0!` when n = 0 |
| LARGE | `LARGE` | array, k | The k-th largest number. `#NUM!` when k < 1 or k > n. Non-integer k follows observed Excel behaviour, verified by a TR row in section 10 |
| SMALL | `SMALL` | array, k | The k-th smallest number, as LARGE |
| RANK, RANK.EQ | `RANK`, `_xlfn.RANK.EQ` | number, ref, [order = 0] | The 1-based rank among the numbers of ref: descending for order 0, ascending otherwise. Ties share the best rank. `#N/A` when number is not in ref |
| PERCENTILE, PERCENTILE.INC | `PERCENTILE`, `_xlfn.PERCENTILE.INC` | array, k | With the values sorted as x[0] to x[n−1], h = (n − 1) × k and i = ⌊h⌋, the result is x[i] + (h − i) × (x[i+1] − x[i]). `#NUM!` when k is outside [0, 1] or there are no numbers |
| QUARTILE, QUARTILE.INC | `QUARTILE`, `_xlfn.QUARTILE.INC` | array, quart | quart is truncated and must be 0 to 4 (else `#NUM!`). The result is PERCENTILE.INC(array, quart ÷ 4) |

P1 logical and information functions (10):

| Function | Stored as | Arguments | Result |
|---|---|---|---|
| IFERROR | `IFERROR` | value, value_if_error | value, unless it is an error |
| IFNA | `_xlfn.IFNA` | value, value_if_na | value, unless it is `#N/A` |
| ISBLANK | `ISBLANK` | value | TRUE only for an empty cell, not for empty text |
| ISNUMBER, ISTEXT, ISLOGICAL | As named | value | Type tests without coercion |
| ISERROR | `ISERROR` | value | TRUE for any error |
| ISERR | `ISERR` | value | TRUE for any error except `#N/A` |
| ISNA | `ISNA` | value | TRUE for `#N/A` |
| NA | `NA` | None | `#N/A` |

P1 text functions (13):

| Function | Stored as | Arguments | Result |
|---|---|---|---|
| TEXT | `TEXT` | value, format_text | value formatted by section 6.13 in Cell mode with `ChartWorkbookOptions.FormatCulture`. format_text uses the invariant token set. This is a documented deviation: Excel reads format_text in its user-interface language |
| VALUE | `VALUE` | text | A number by section 6.11.7. Numbers pass through. `#VALUE!` otherwise |
| LEFT, RIGHT | As named | text, [num_chars = 1] | The first or last num_chars code units, or the whole text when it is shorter. `#VALUE!` when num_chars < 0 |
| MID | `MID` | text, start_num, num_chars | `#VALUE!` when start_num < 1 or num_chars < 0. Empty text when start_num is past the end |
| LEN | `LEN` | text | The number of UTF-16 code units |
| FIND | `FIND` | find_text, within_text, [start_num = 1] | The case-sensitive 1-based position, without wildcards. Empty find_text gives start_num. `#VALUE!` when not found or when start_num is out of range |
| SEARCH | `SEARCH` | find_text, within_text, [start_num = 1] | As FIND, but case-insensitive and with the wildcards `*`, `?` and `~` |
| UPPER, LOWER | As named | text | Invariant case mapping |
| TRIM | `TRIM` | text | Removes leading and trailing U+0020 and reduces inner runs of U+0020 to one. Other white space is kept, as in Excel |
| SUBSTITUTE | `SUBSTITUTE` | text, old_text, new_text, [instance_num] | Case-sensitive replacement of every occurrence, or only of the instance_num-th. `#VALUE!` when instance_num < 1. Empty old_text leaves text unchanged |
| REPT | `REPT` | text, number_times | number_times is truncated. `#VALUE!` when it is negative or when the result exceeds 32,767 code units |

P1 date and time functions (13):

| Function | Stored as | Arguments | Result |
|---|---|---|---|
| DATE | `DATE` | year, month, day | By section 6.14.7. `#NUM!` outside the date system |
| TIME | `TIME` | hour, minute, second | Arguments are truncated. The result is (hour × 3,600 + minute × 60 + second) seconds as a fraction of a day, modulo 1. `#NUM!` when the total is negative |
| YEAR, MONTH, DAY | As named | serial_number | Calendar parts by section 6.14.2, so YEAR(0) is 1900, MONTH(0) is 1 and DAY(0) is 0. `#NUM!` for a negative serial or one past the maximum |
| HOUR, MINUTE, SECOND | As named | serial_number | Time parts of the day fraction, rounded to the nearest second (observed Excel behaviour, verified by a TR row in section 10) |
| EDATE | `EDATE` | start_date, months | The same day of the month, months later (months truncated), clipped to the last day of that month. `#NUM!` outside the date system |
| EOMONTH | `EOMONTH` | start_date, months | The last day of the month, months later |
| WEEKDAY | `WEEKDAY` | serial_number, [return_type = 1] | Numbering of section 6.14.5. Type 1: Sunday 1 to Saturday 7. Type 2: Monday 1 to Sunday 7. Type 3: Monday 0 to Sunday 6. Types 11 to 17: weeks starting Monday to Sunday respectively, numbered from 1. `#NUM!` for other types |
| TODAY | `TODAY` | None | Volatile. The local date as an integer serial (section 6.12.6) |
| NOW | `NOW` | None | Volatile. The local date and time as a serial |

P1 lookup and reference functions (9):

| Function | Stored as | Arguments | Result |
|---|---|---|---|
| INDEX | `INDEX` | array, row_num, [column_num]; or reference, row_num, [column_num], [area_num] | 1-based. 0 selects a whole row or column, which is an array result. A reference argument gives a reference result. `#REF!` out of range |
| MATCH | `MATCH` | lookup_value, lookup_array, [match_type = 1] | The 1-based position in a one-row or one-column array. Type 1: the largest value ≤ lookup_value (ascending data). Type 0: an exact match, with wildcards for text. Type −1: the smallest value ≥ lookup_value (descending data). Case-insensitive. `#N/A` when not found |
| VLOOKUP | `VLOOKUP` | lookup_value, table_array, col_index_num, [range_lookup = TRUE] | An approximate match (binary search in the first column) or an exact match (wildcards for text); returns the value from column col_index_num. `#VALUE!` when col_index_num < 1, `#REF!` when it exceeds the width, `#N/A` when not found |
| HLOOKUP | `HLOOKUP` | lookup_value, table_array, row_index_num, [range_lookup = TRUE] | As VLOOKUP, along the first row |
| CHOOSE | `CHOOSE` | index_num, value1, … (1 to 254) | The index_num-th value (index_num truncated). Only that value is evaluated. `#VALUE!` out of range |
| ROW, COLUMN | As named | [reference] | The 1-based row or column of the reference's top-left cell, or of the formula cell |
| ROWS, COLUMNS | As named | array | The number of rows or columns |

P2 modern-Excel functions (12):

| Function | Stored as | Arguments | Result |
|---|---|---|---|
| XLOOKUP | `_xlfn.XLOOKUP` | lookup_value, lookup_array, return_array, [if_not_found], [match_mode = 0], [search_mode = 1] | match_mode: 0 exact, −1 exact or next smaller, 1 exact or next larger, 2 wildcard. search_mode: 1 first to last, −1 last to first, 2 binary ascending, −2 binary descending. Returns the matching row or column of return_array. When nothing matches, returns if_not_found, or `#N/A` |
| XMATCH | `_xlfn.XMATCH` | lookup_value, lookup_array, [match_mode = 0], [search_mode = 1] | The 1-based position, with XLOOKUP's modes |
| IFS | `_xlfn.IFS` | logical_test1, value1, … | The value of the first TRUE test. `#N/A` when there is none |
| SWITCH | `_xlfn.SWITCH` | expression, value1, result1, …, [default] | The result for the first value equal to expression; otherwise default, or `#N/A` |
| MAXIFS, MINIFS | `_xlfn.MAXIFS`, `_xlfn.MINIFS` | max_range or min_range, criteria_range1, criteria1, … | The largest or smallest matching number. 0 when there is none. Equal shapes |
| TEXTJOIN | `_xlfn.TEXTJOIN` | delimiter, ignore_empty, text1, … | The values joined with delimiter, skipping empty values when ignore_empty is TRUE. `#VALUE!` over 32,767 code units |
| LET | `_xlfn.LET` | name1, value1, …, calculation | Names (stored with `_xlpm.`) are bound in order. Each value is evaluated once and is visible to later values and to calculation |
| SEQUENCE | `_xlfn.SEQUENCE` | rows, [columns = 1], [start = 1], [step = 1] | An array of rows × columns numbers in row-major order. `#CALC!` when rows or columns is below 1 |
| FILTER | `_xlfn._xlws.FILTER` | array, include, [if_empty] | The rows (or columns) of array whose include entry is TRUE. `#VALUE!` when include does not fit array. When nothing remains, returns if_empty, or `#CALC!` |
| SORT | `_xlfn._xlws.SORT` | array, [sort_index = 1], [sort_order = 1], [by_col = FALSE] | A stable sort by one row or column: ascending for 1, descending for −1. Numbers sort before text, text before booleans, booleans before errors, and empty cells last |
| UNIQUE | `_xlfn.UNIQUE` | array, [by_col = FALSE], [exactly_once = FALSE] | The distinct rows or columns in first-occurrence order, compared case-insensitively. With exactly_once, only those that occur once |

The stored-as column was checked against the future-function list of [MS-XLSX] revision 31.0 (2026-11-18) by T16.20.05. All prefixed entries above match the list, with these exceptions. `XMATCH` is in neither the Functions table nor the formula grammar of [MS-XLSX]; it stays `_xlfn.XMATCH` because Excel writes it so. The grammar lists `FORECAST.ETS`, `FORECAST.ETS.CONFINT`, `FORECAST.ETS.SEASONALITY`, `FORECAST.LINEAR` and `FORECAST.ETS.STAT` unprefixed while the Functions table lists them with `_xlfn.`; the table is followed. `COPILOT` and `LONGTEXT` appear in the grammar only and are stored with `_xlfn.`. `ECMA.CEILING`, `ISO.CEILING`, `NETWORKDAYS.INTL` and `WORKDAY.INTL` carry no prefix. LET parameters are stored with `_xlpm.`, and `ANCHORARRAY` and `SINGLE` keep their `_xlfn.` prefix in `Cell.Formula`.

#### 6.11.9 Unsupported functions

Every function that is not in section 6.11.8 is unsupported and is handled by FR-CHM-313. The cell keeps its cached value, `PS1610` is reported, and caches are not overwritten. The table names the cases that need a decision or a security statement.

| Function or family | Reason | Planned |
|---|---|---|
| INDIRECT | Volatile. Builds references from text at run time | P3 candidate |
| OFFSET | Volatile. Computes references from offsets, and is often used for dynamic chart ranges | P3 candidate |
| WEBSERVICE | Network access | Never |
| FILTERXML | Processes XML retrieved from web services | Never |
| IMAGE | Downloads images | Never |
| STOCKHISTORY, TRANSLATE, DETECTLANGUAGE and other functions backed by online services | Network access | Never |
| CALL, REGISTER.ID | Load and call native code | Never |
| RTD | Real-time data servers | Never |
| CUBEKPIMEMBER, CUBEMEMBER, CUBEMEMBERPROPERTY, CUBERANKEDMEMBER, CUBESET, CUBESETCOUNT, CUBEVALUE | Connections to OLAP data sources | Never |
| PY | Runs Python in a cloud service | Never |
| INFO, CELL | Return information about the host environment and the file | Not planned |
| LAMBDA, MAP, REDUCE, SCAN, BYROW, BYCOL, MAKEARRAY, ISOMITTED, and names defined as a LAMBDA | User-defined functions | Not planned |
| VBA, XLL and automation add-in functions; macro-sheet names (`function` or `xlm` set) | Code execution | Never |
| `[n]Sheet!A1` references beyond the cached values of the external-link part; DDE and OLE links | Would need file, network or inter-process access | Never: cached values only (FR-CHM-346) |
| Every other function: the financial, engineering, database and web families, the remaining statistical functions, GETPIVOTDATA, RANDARRAY, SORTBY, TEXTSPLIT, GROUPBY, PIVOTBY and the rest | Outside the chart-workbook subset | Only by an owner decision |

#### 6.11.10 Chart references

`c:f` and `cx:f` hold references, not general formulas. The engine accepts four forms:

1. A cell or range, usually worksheet-qualified (`Sheet1!$B$2:$B$5`, `'Q1 data'!$A$2:$A$9`). A reference without a sheet addresses the first worksheet.
2. A parenthesized union of references on one worksheet (`(Sheet1!$B$2,Sheet1!$B$4:$B$6)`). Its cells are taken in area order.
3. A defined name that resolves to a reference. It may be unqualified, sheet-qualified (`Sheet1!Sales`), or workbook-qualified with `[0]!` (observed Excel behaviour, verified by a TR row in section 10).
4. A spill reference (`Sheet1!$A$2#`, P2), which resolves to the anchor's current spill range.

Cells of a one-column area are taken top to bottom, and cells of a one-row area left to right. Multi-level categories use two-dimensional areas, with one level per column or row (FR-CHM-341).

Any other text is kept verbatim, yields no cells, and leaves the caches as they are. Reference text is rewritten only by sheet renames (FR-CHM-277), structural edits (FR-CHM-278) and the data API (section 6.8). For a chart linked to an external workbook, references address the linked workbook.

### 6.12 Recalculation and circular references

```csharp
namespace PowerSharp.Spreadsheet;

public enum CalculationMode { Manual, OnRefresh, OnEdit }

public sealed record RecalculationOptions
{
    public bool Full { get; init; }                         // false: dirty cells and their dependants only
    public bool? IncludeVolatile { get; init; }             // null: ChartWorkbookOptions.RecalculateVolatileFunctions
    public bool? ThrowOnCircularReference { get; init; }    // null: ChartWorkbookOptions.ThrowOnCircularReference
    public ulong RandomSeed { get; init; }                  // RAND and RANDBETWEEN, section 6.12.6
    public TimeProvider? Time { get; init; }                // TODAY and NOW; null: the load or create options' TimeProvider
    public IProgress<ProgressInfo>? Progress { get; init; } // [05] §3.4, unit Items
}

public sealed record RecalculationResult(
    int EvaluatedCells, int ChangedCells, int ErrorCells,
    IReadOnlyList<string> ChangedCellReferences, bool ChangedCellReferencesTruncated,   // at most 1,000
    IReadOnlyList<FormulaCycle> Cycles, IReadOnlyList<string> UnsupportedFunctions);

public sealed record FormulaCycle(IReadOnlyList<string> Cells);   // worksheet-qualified A1 references or names

// Enhancement (FR-CHM-327)
public sealed record EvaluationTraceOptions(int MaxSteps = 200, int MaxDepth = 32, int MaxRangeValues = 10);
public sealed record EvaluationTrace(string Cell, CellValue Value, EvaluationStep Root, bool Truncated);
public sealed record EvaluationStep(
    string Expression, CellValue Value, string? Reference, string? Function,
    EvaluationStepKind Kind, IReadOnlyList<EvaluationStep> Children);
public enum EvaluationStepKind { Constant, Reference, Range, Name, Operator, Function, CachedValueKept, ErrorOrigin, Spill }
```

#### 6.12.1 Calculation modes

| Mode | When evaluation happens | Chart caches |
|---|---|---|
| `Manual` | Only in `ChartWorkbook.Recalculate` and `Cell.Calculate` | `ChartData.Refresh` rewrites caches from the current cell values without recalculating |
| `OnRefresh` (default) | Also at the start of `ChartData.Refresh`, at the save-time refresh of stale caches (FR-CHM-342), and in data-API edits before the caches they touch are rewritten | Rewritten after the recalculation |
| `OnEdit` | Also after every cell edit, incrementally | Direct edits mark them stale (FR-CHM-342); refresh rewrites them |

In every mode except `Manual`, a formula cell without a cached value is evaluated when it is first read, and the value is committed. `Cell.Calculate` evaluates the cell and its dirty precedents, commits them, marks the cell's dependants dirty and returns the value. Volatile cells are TODAY, NOW, RAND and RANDBETWEEN cells and every cell that depends on one. They are evaluated only when volatile recalculation is enabled (FR-CHM-324), or when they have no cached value.

#### 6.12.2 Dependency graph

- Nodes are formula cells, defined names and dynamic-array anchors.
- The precedents of a formula are found statically in its syntax tree:
  - each cell, range, whole row or column, and three-dimensional reference (one area per worksheet);
  - each defined name, through the name's node;
  - each structured reference, through the table's current range;
  - each spill reference, through its anchor node and the anchor's current spill range;
  - for an expression that returns a reference (INDEX with a reference argument, `:` with a function operand), all of its reference arguments. This over-approximates the precedents and keeps the evaluation order correct.
- Single-cell precedents are indexed in a hash map from cell to dependants. Range precedents are indexed per worksheet in an interval structure. The dependants of a changed cell are then found without expanding ranges, so a whole-column reference costs one entry, not 1,048,576.
- The graph is built on the first recalculation or edit after load. A formula edit removes the formula's old edges and adds the new ones. A structural edit rebuilds the edges of the formulas it rewrote.

#### 6.12.3 Dirty marking

1. A value or formula edit marks the cell as changed. Number formats do not affect values.
2. Every transitive dependant of a changed cell is marked dirty. The walk is breadth-first over the reverse edges, with an explicit queue, and visits each node once.
3. A table resize, a sheet rename or a defined-name change marks every formula that refers to it dirty.
4. Incremental recalculation evaluates only dirty cells. A full recalculation first marks every formula cell dirty.

#### 6.12.4 Recalculation algorithm

1. Collect the set S. For a full recalculation, S is every formula cell; otherwise it is the dirty cells. In both cases S also includes the volatile cells, when volatile recalculation is enabled, and every formula cell without a cached value.
2. Sort S by (worksheet index, row, column).
3. Run Tarjan's strongly connected components algorithm, with an explicit stack, over the subgraph that S induces. Take roots in the order of step 2. Visit each node's precedents in (worksheet index, row, column) order, with names after cells, in ordinal order. Tarjan's algorithm emits each component after every component it depends on, which is the evaluation order.
4. A component with more than one node, or a node with an edge to itself, is a cycle. Extract its reported cycle by section 6.12.5.
   - With `ThrowOnCircularReference`, throw `FormulaCircularReferenceException` now, before anything is evaluated.
   - Otherwise, record the cycle, report `PS1611`, and fix each cell of the component at its cached value, or at 0 when it has none.
5. Evaluate the remaining components in emission order. Results go into a pending buffer; a read takes the pending value when there is one and the committed value otherwise. When an evaluation meets an unsupported function or unparsed text, record the function name and keep the cell's cached value (FR-CHM-313).
6. When a dynamic-array anchor's result extent differs from its previous spill range, run the spill algorithm of section 6.12.8. The cells that leave or enter the spill range change value, so add their dependants outside S to a follow-up set, and repeat steps 1 to 6 on that set. Stop when the set is empty, or after as many passes as there are anchors, plus one; any anchor still changing then becomes `#SPILL!`.
7. Every 1,024 evaluations, check the `CancellationToken` and report progress.
8. Commit the pending buffer to the cells. Mark the chart caches that cover changed cells stale, unless the caller is `ChartData.Refresh`, which rewrites them next.
9. Build the `RecalculationResult`.

#### 6.12.5 Cycle reporting

1. In the cycle's component, start at the node that sorts first: cells in (worksheet index, row, column) order, then names in ordinal order.
2. From the current node, step to its first precedent inside the component, in the same order. Repeat until a node is reached a second time.
3. The reported cycle runs from the first visit of the repeated node to the node just before it is reached again. It is then rotated so that it starts with its first node in the order of step 1. A cell that refers to itself is a cycle of one cell.
4. Cells are written as worksheet-qualified A1 references without `$` (`Sheet1!B2`, `'Q1 data'!B2`). Names are written as their names. Each entry's formula refers to the next entry, and the last entry's formula refers to the first.

#### 6.12.6 Volatile functions and the random generator

- TODAY and NOW read `RecalculationOptions.Time`, or else the `TimeProvider` of the load or create options. They call `GetLocalNow()`, so the time zone is the provider's `LocalTimeZone`. NOW is the serial (section 6.14.3) of that local date and time; TODAY is its integer part. Volatile cells keep their cached values unless volatile recalculation is enabled, so the default configuration reads no clock (constraint C8 of [00](00-overview.md)).
- RAND and RANDBETWEEN draw from a counter-based generator. Each call is identified by the cell's worksheet index w, row r and column c, and by k, the 0-based count of RAND and RANDBETWEEN calls before it in the formula's evaluation order. The generator computes a number u in [0, 1) with 64-bit unsigned wrapping arithmetic:

```
h = SplitMix64(RandomSeed xor w)
h = SplitMix64(h xor r)
h = SplitMix64(h xor c)
h = SplitMix64(h xor k)
u = (h >> 11) × 2^-53

SplitMix64(x):  z = x + 0x9E3779B97F4A7C15
                z = (z xor (z >> 30)) × 0xBF58476D1CE4E5B9
                z = (z xor (z >> 27)) × 0x94D049BB133111EB
                return z xor (z >> 31)
```

- RAND returns u. RANDBETWEEN(bottom, top) returns b + ⌊u × (t − b + 1)⌋, where b is bottom rounded up and t is top rounded down. It returns `#NUM!` when b > t.
- The values depend only on the seed, the cell and the call position. They do not depend on evaluation order, on incremental versus full recalculation, or on threads.

#### 6.12.7 Evaluation semantics

- Arithmetic is IEEE 754 binary64 with round-to-nearest-even. NaN and infinite results become `#NUM!`, and negative zero becomes zero when stored.
- PowerSharp does not emulate Excel's adjustment that sets the result of a final addition or subtraction to zero when that result is only a rounding residue. Such results can differ from Excel in the last digits; display rounding to 15 digits (section 6.13.8) hides the difference.
- Operands are evaluated left to right. An operator returns the first error among its operands.
- IF, IFS, SWITCH, IFERROR, IFNA and CHOOSE evaluate only the arguments they select. AND and OR evaluate every argument.
- Legacy semantics apply to formulas without dynamic-array metadata. There, a multi-cell range or array in a position that expects one value is reduced by implicit intersection. For a single-column range, the result is the cell in the formula's row; for a single-row range, the cell in the formula's column. Otherwise, or when there is no such cell, the result is `#VALUE!`. An array constant gives its top-left element.
- In dynamic-array formulas, operators and scalar functions are lifted element-wise over arrays. A single row or column is broadcast. Positions outside the smaller operand get `#N/A`. A `@` operand is reduced by implicit intersection.
- `SetFormula` creates a dynamic-array formula when the result is an array of more than one cell, and a normal formula otherwise, as Excel does.

| `CellError` | Literal | Produced when |
|---|---|---|
| `Null` | `#NULL!` | An intersection is empty |
| `Div0` | `#DIV/0!` | Division by zero; MOD with a zero divisor; a mean or deviation of too few numbers |
| `Value` | `#VALUE!` | An operand of the wrong type; text that does not convert; arguments of the wrong shape; a text result longer than 32,767 code units |
| `Ref` | `#REF!` | A reference to deleted cells or outside the grid; an INDEX, VLOOKUP or HLOOKUP position out of range; a missing external-link value |
| `Name` | `#NAME?` | An undefined name; an unknown or unsupported function, when there is no cached value (FR-CHM-313) |
| `Num` | `#NUM!` | An invalid numeric argument; a non-finite result; a date or serial outside the date system |
| `NA` | `#N/A` | No match in a lookup; NA(); array positions with no source value |
| `GettingData` | `#GETTING_DATA` | Never produced; read and kept |
| `Spill` | `#SPILL!` | A spill blocked under section 6.12.8 |
| `Calc` | `#CALC!` | An empty array result (FILTER without if_empty, SEQUENCE with a size below 1); a nested array |

#### 6.12.8 Spill algorithm

1. A dynamic-array formula at anchor (r, c) returns an array of h rows and w columns. A 1 × 1 result is stored in the anchor and does not spill.
2. The target range is (r, c) to (r + h − 1, c + w − 1). The anchor gets `#SPILL!` if that range passes row 1,048,576 or column XFD.
3. The anchor also gets `#SPILL!` if any target cell other than the anchor holds a value or formula, belongs to another anchor's spill range, lies in a table, or lies in a merged range.
4. Otherwise the array values are written to the target cells as spilled values, which hold no formula, and the target range becomes the anchor's spill range.
5. Cells that were in the previous spill range but are not in the new one become empty.
6. A spill reference `A1#` addresses the current spill range of the anchor `A1`. It gives `#REF!` when `A1` is not a dynamic-array anchor, and it propagates `#SPILL!` when the anchor is blocked.
7. A direct edit of a spilled cell blocks the spill: the anchor becomes `#SPILL!` at the next recalculation.

#### 6.12.9 Evaluation trace (Enhancement)

`Cell.Explain` evaluates the cell's formula on a snapshot of the committed values and writes nothing.

- Each `EvaluationStep` is one syntax-tree node, in evaluation order. It holds the node's formula text and value, the reference it read (for references and names), and the function name (for calls).
- `Kind` marks constants, references, ranges, names, operators and functions. It also marks where a cached value was kept (an unsupported function or unparsed text), where an error was first produced, and where a value came from a spill range.
- A range step lists at most `MaxRangeValues` values.
- The tree stops at `MaxSteps` steps or `MaxDepth` levels, with `Truncated` set.
- The trace is deterministic. Agents (section 12) and lint use it to explain chart values.

### 6.13 Number-format engine

The engine implements format codes as ECMA-376-1:2016 §18.8 (element `numFmt`) defines them and as Excel interprets them. It serves chart labels and axes ([17](17-charts-rendering.md)), DeckView summaries, string caches (FR-CHM-341), `TEXT`, and the workbook view of [31](31-import.md). Codes in files always use the invariant token set; only the output depends on `NumberFormatCulture`.

The members below complete section 3.17.

```csharp
namespace PowerSharp.Spreadsheet;

public enum GeneralFormatMode { Chart, Cell }

public readonly record struct NumberFormatColor(int Number)      // 1..56; [Black] is 1 … [Cyan] is 8
{
    public string? Name { get; }                                 // "Red" for the eight named colors, else null
    public Rgb24 GetRgb(IReadOnlyList<Rgb24>? indexedColors = null);   // [04] Rgb24; null: the default table
}

public sealed record NumberFormatCulture                         // additions to section 3.17
{
    public string LongDatePattern { get; init; } = "dddd, mmmm d, yyyy";   // [$-F800]
    public string LongTimePattern { get; init; } = "h:mm:ss AM/PM";        // [$-F400]
    public IReadOnlyDictionary<int, string> BuiltInCodes { get; init; }    // culture codes of IDs 5–8, 14, 22, 27–36, 41–44, 50–81
    public static NumberFormatCulture FromLanguageTag(string languageTag); // Enhancement, section 6.13.12
    public static NumberFormatCulture FromLcid(int lcid);                  // Enhancement
}
```

#### 6.13.1 Code structure and tokens

A code holds one to four sections, separated by `;` characters that are outside quotes, brackets and escapes.

| Token | Meaning | Notes |
|---|---|---|
| `General` (any case) | The General format of section 6.13.7 | May share a section with colors and literals, as in `[Red]General` |
| `0`, `#`, `?` | Digit placeholders | Section 6.13.4 |
| `.` | Decimal separator | Only the first `.` of a numeric section; a later one is a literal |
| `,` | Thousands separator or scaling | Between integer placeholders it groups thousands. After the last digit placeholder of the integer part, each comma divides by 1,000 |
| `%` | Percent | Each occurrence multiplies by 100 and is shown |
| `E+`, `E-`, `e+`, `e-` | Scientific notation | Must be followed by digit placeholders (section 6.13.5) |
| `/` | Fraction | Between digit placeholders (section 6.13.6); a literal elsewhere |
| `"text"` | Literal text | |
| `\c` | The literal character c | |
| `_c` | One U+0020 space | Excel reserves the width of c; plain text output uses one space |
| `*c` | Fill | Emits nothing (FR-CHM-361) |
| `@` | The text value | Text sections only |
| `y`, `m`, `d`, `h`, `s` (any case) | Date and time parts | Section 6.13.9 |
| `AM/PM`, `am/pm`, `A/P`, `a/p` | 12-hour clock designator | |
| `[h]`, `[m]`, `[s]`, with the letter repeated in any case | Elapsed time | |
| `[Black]`, `[Blue]`, `[Cyan]`, `[Green]`, `[Magenta]`, `[Red]`, `[White]`, `[Yellow]`, `[ColorN]` | Section color | Any case. N is 1 to 56 (section 6.13.10) |
| `[=n]`, `[<>n]`, `[<n]`, `[<=n]`, `[>n]`, `[>=n]` | Section condition | n is an invariant number (section 6.13.3) |
| `[$sym-LCID]`, `[$sym]`, `[$-LCID]` | Currency symbol and locale | Section 6.13.12 |
| `$`, `-`, `+`, `(`, `)`, `:`, `!`, `^`, `&`, `'`, `~`, `{`, `}`, `<`, `>`, `=`, space, and any non-ASCII character without a token meaning | Literal | No escape needed |
| Any other ASCII letter without a token meaning | Literal | Accepted leniently. Excel's editor requires quotes, but files from other tools contain such letters |

Unsupported tokens are replaced as follows (FR-CHM-361):

| Token | Meaning in Excel | Equivalent used |
|---|---|---|
| `[DBNum1]` to `[DBNum4]`, `[NatNum1]` and the other `NatNum` tags | East Asian numeral systems | Ignored: Western digits |
| `B1`, `B2` before a date | Gregorian or Hijri calendar | Ignored: Gregorian calendar |
| `g`, `gg`, `ggg` | Era name | Nothing |
| `e`, `ee` | Era year | Four-digit year |
| `aaa`, `aaaa` | East Asian day names | The culture's abbreviated or full day names |

A code is invalid in the following cases. It then parses as `General` with `Errors` set (FR-CHM-360).

- It has more than four sections.
- A quote or a bracket is not closed.
- A bracket holds a token not listed above.
- The fourth (text) section has a condition.
- A section mixes `@` with digit placeholders or with date tokens.
- `E+` or `E-` is not followed by a digit placeholder.

A condition in the third section is ignored, because that section already applies to every value the first two do not match.

#### 6.13.2 Classification

- `IsGeneral` is true when the code is `General` in any case, or when the code is invalid.
- `IsDateTime` is true when the first section has date or time tokens.
- `IsPercent` is true when the first section has `%` outside literals.
- `IsText` is true when the code has one section, that section has `@`, and it has no digit placeholders.
- `Sections` lists the parsed sections in order. `Text` is the code as given.

#### 6.13.3 Section selection

1. Booleans display as `TRUE` or `FALSE` and errors as their literals, without any section.
2. Text values use the text section: the fourth section, or the only section when `IsText` is true. Without a text section, text displays unchanged and without color.
3. Numbers, in a code without conditions:
   - One section: every number.
   - Two sections: the first for values ≥ 0, the second for values < 0.
   - Three or four sections: the first for values > 0, the second for values < 0, the third for zero.

   The value is compared before rounding (FR-CHM-367).
4. Numbers, in a code with conditions:
   - When the first section has a condition, it applies if the condition holds. Otherwise the second section applies if it has no condition or its condition holds. Otherwise the third section applies, if there is one.
   - When only the second section has a condition, the second section applies if the condition holds, and the first applies otherwise.
   - When no section applies, `Overflow` is set and the value is formatted as `General` (FR-CHM-371).

   These rules are observed Excel behaviour, verified by a TR row in section 10.
5. A negative number is shown with a leading minus sign. The exception is a number that selected the second section as the implicit negative section of rule 3; that section's own literals show the sign, as in `#,##0;(#,##0)`. A section chosen by a condition shows the minus sign (observed Excel behaviour, verified by a TR row in section 10).

#### 6.13.4 Numeric sections

1. Let v be the absolute value. Section 6.13.3 handles the sign.
2. Multiply v by 100 for each `%` outside literals.
3. Divide v by 1,000 for each scaling comma. A scaling comma follows the last integer placeholder, with no digit placeholder between it and the decimal point or the end of the numeric part.
4. Count the fraction placeholders f, which are the placeholders after the decimal point.
5. Round v to f decimals by section 6.13.8. This gives integer digits I and fraction digits F.
6. Integer part. Distribute I over the integer placeholders from the right, skipping literals between them.
   - A `0` placeholder without a digit shows `0`, a `?` shows a space, and a `#` shows nothing.
   - Digits beyond the leftmost placeholder are all shown in front of it.
   - When the integer value is 0 and every integer placeholder is `#`, nothing is shown, so `#.00` formats 0.5 as `.50`.
7. Thousands grouping. When the integer part has a grouping comma, insert `NumberFormatCulture.GroupSeparator` every three digits from the right, between shown digits only.
8. Decimal point. Emit `NumberFormatCulture.DecimalSeparator` whenever the section has a decimal point, even when no digit follows it, so `#.##` formats 5 as `5.`.
9. Fraction part. Distribute F over the fraction placeholders from the left. Trailing zeros are removed for `#`, replaced by spaces for `?`, and kept for `0`.
10. Emit literals, spaces and colors in place. Digits keep their positions across literals, so `000-00-0000` formats 123456789 as `123-45-6789`.

#### 6.13.5 Scientific notation

1. Let k be the number of integer placeholders in the mantissa, and E = ⌊log10 v⌋.
2. When those placeholders are all `0`, the exponent is E − (k − 1), so the mantissa has exactly k integer digits.
3. When they include `#` or `?`, the exponent is the largest multiple of k that is not greater than E, so `##0.0E+0` uses exponents that are multiples of 3.
4. With no integer placeholders, the exponent is E + 1, and the mantissa is below 1.
5. Format the mantissa v ÷ 10^exponent by section 6.13.4, with the section's integer and fraction placeholders, rounding by section 6.13.8. When rounding carries into a new digit (9.99 becoming 10.0), recompute the exponent once.
6. Show the exponent with at least as many digits as it has `0` placeholders. Negative exponents show a minus sign. Positive exponents show a plus sign only for `E+` and `e+`. The letter keeps the case written.
7. Zero formats as a zero mantissa with exponent 0.

Rules 2 to 4 are observed Excel behaviour, verified by a TR row in section 10.

#### 6.13.6 Fractions

1. When the section has integer placeholders before the fraction, split v into the whole part w = ⌊v⌋ and the remainder r = v − w. Otherwise w = 0 and r = v.
2. Fixed denominator D (digits written after `/`): the numerator n is r × D, rounded half away from zero.
3. Variable denominator with d placeholders after `/`: find the fraction n ÷ q, with 1 ≤ q ≤ 10^d − 1, that is closest to r. Use the continued-fraction convergents and semiconvergents of r; on a tie, take the smaller q.
4. When n equals the denominator, add 1 to w and set n to 0.
5. Show the whole part by section 6.13.4. A whole part of zero under `#` placeholders is omitted when a fraction is shown.
6. Pad the numerator and denominator to their placeholder counts. `?` pads with spaces, the numerator on the left and the denominator on the right. `0` pads with zeros.
7. When n is 0 and a whole part is shown, replace the fraction with spaces of the same width. When n is 0 and no whole part is shown, the result is `0` followed by those spaces.

Rules 5 to 7 are observed Excel behaviour, verified by a TR row in section 10.

#### 6.13.7 General

Both modes first round to 15 significant digits (section 6.13.8). Let e = ⌊log10 x⌋ for the rounded absolute value x. Zero formats as `0`. A negative value is preceded by a minus sign that the width does not count.

| Parameter | `Chart` mode | `Cell` mode |
|---|---|---|
| Used by | Chart labels and axes ([17](17-charts-rendering.md)), DeckView summaries | `TEXT(value, "General")`, string caches, the workbook view of [31](31-import.md) |
| Significant digits | At most 10 | As many as the width allows |
| Width | No limit | 11 characters |
| Fixed notation | When −5 ≤ e ≤ 9 | When the fixed form fits the width and shows at least as many significant digits as the scientific form |
| Scientific notation | Otherwise. The mantissa has at most 6 significant digits; the exponent has at least two digits, as in `1.23457E+10` | Otherwise. The mantissa has as many significant digits as fit the width, at most 6; the exponent has at least two digits, as in `1.23457E+11` or `1E-10` |
| Trailing zeros | Removed, together with a decimal point that nothing follows | Removed, together with a decimal point that nothing follows |

The digit counts, the exponent range and the width are observed behaviour, verified by a TR row in section 10. That row calibrates the `Cell` column against Excel cells of standard width, and the `Chart` column against PowerPoint chart labels.

`Cell` mode examples: 1/3 gives `0.333333333`; 12345678901 gives `12345678901`; 123456789012 gives `1.23457E+11`; 0.000012345678 gives `1.23457E-05`; 0.00001 gives `0.00001`.

#### 6.13.8 Rounding

1. Round the exact decimal expansion of the binary64 value, half away from zero, to 15 significant digits. The result is a decimal digit string and an exponent.
2. Round that digit string, half away from zero, to the precision the section displays. That precision is the section's fraction placeholders, the mantissa digits in scientific notation, the denominator rule for fractions, or the smallest time unit shown.
3. Every rounding works on decimal digit strings, never by multiplying binary values. So 1.005 with `0.00` gives `1.01`: the stored binary value, 1.00499999999999989…, rounds to the 15-digit decimal 1.00500000000000 and then to 1.01, as Excel shows. Likewise 0.285 with `0.00` gives `0.29`.
4. The section is chosen from the value before rounding (FR-CHM-367). Negative zero formats as zero. A negative value that rounds to zero keeps its minus sign, so −0.2 with `0` gives `-0` (observed Excel behaviour, verified by a TR row in section 10).

#### 6.13.9 Dates and times

1. A serial below 0, or at or above the limit of section 6.14.1, sets `Overflow`, and the value is formatted as `General`. Elapsed-time sections accept any serial of 0 or more.
2. Round the serial to the smallest unit the section shows: to 10^−k second when it shows k fractional-second digits, and to the nearest second otherwise. The carry goes into minutes, hours and days.
3. Split the rounded serial into the day number n and the time of day. Convert n to year, month and day by section 6.14.2, which includes 1900-01-00 and 1900-02-29. Compute the weekday by section 6.14.5.
4. Emit the tokens as follows.

| Token | Output |
|---|---|
| `y`, `yy` | Two-digit year |
| `yyy`, `yyyy` or longer | Four-digit year |
| `m`, `mm` | Month 1 to 12, or the same with two digits |
| `mmm` | Abbreviated month name |
| `mmmm`, or six or more `m` | Full month name |
| `mmmmm` | First letter of the full month name |
| `d`, `dd` | Day of the month, or the same with two digits |
| `ddd` | Abbreviated day name |
| `dddd` or longer | Full day name |
| `h`, `hh` | Hour 0 to 23, or 1 to 12 when the section has a 12-hour designator; `hh` adds a leading zero |
| `m`, `mm` as minutes | Minutes. `m` means minutes when the nearest date or time token before it is an hour token, or the nearest one after it is a seconds token |
| `s`, `ss` | Seconds |
| `.0`, `.00`, `.000` after seconds | Fractional seconds, truncated after the rounding of step 2 |
| `AM/PM` | `NumberFormatCulture.AMDesignator` or `PMDesignator` |
| `am/pm` | `am` or `pm` |
| `A/P`, `a/p` | `A` or `P`, in the case written |
| `[h]`, `[m]`, `[s]` | Total elapsed hours, minutes or seconds, truncated. Later `m` and `s` tokens show the remainder |

Names come from the `MonthNames`, `AbbreviatedMonthNames`, `DayNames` and `AbbreviatedDayNames` of `NumberFormatCulture`.

Under step 2, `h:mm` shows 10:29:59 as `10:29`, while both `h:mm` and `h:mm:ss` round 10:29:59.6 up to 10:30 (observed Excel behaviour, verified by a TR row in section 10).

#### 6.13.10 Colors

| Token | Number | Default RGB |
|---|---|---|
| `[Black]` | 1 | `000000` |
| `[White]` | 2 | `FFFFFF` |
| `[Red]` | 3 | `FF0000` |
| `[Green]` | 4 | `00FF00` |
| `[Blue]` | 5 | `0000FF` |
| `[Yellow]` | 6 | `FFFF00` |
| `[Magenta]` | 7 | `FF00FF` |
| `[Cyan]` | 8 | `00FFFF` |
| `[ColorN]` | N, from 1 to 56 | Legacy indexed color N + 7 of the default indexed-color table (ECMA-376-1:2016 §18.8, element `indexedColors`) |

`NumberFormatColor.GetRgb` uses the workbook's `x:colors/x:indexedColors` when given, and the default table otherwise. Chart labels use the default table (observed PowerPoint behaviour, verified by a TR row in section 10).

#### 6.13.11 Built-in formats

The table lists the built-in IDs of ECMA-376-1:2016 §18.8 (element `numFmt`), with the code that Office uses for `Invariant` (en-US).

| ID | Code for `Invariant` | Notes |
|---|---|---|
| 0 | `General` | |
| 1 | `0` | |
| 2 | `0.00` | |
| 3 | `#,##0` | |
| 4 | `#,##0.00` | |
| 5 | `$#,##0_);($#,##0)` | Culture code. `$` stands for `CurrencySymbol` (observed Excel behaviour, verified by a TR row in section 10) |
| 6 | `$#,##0_);[Red]($#,##0)` | Culture code, as for 5 |
| 7 | `$#,##0.00_);($#,##0.00)` | Culture code, as for 5 |
| 8 | `$#,##0.00_);[Red]($#,##0.00)` | Culture code, as for 5 |
| 9 | `0%` | |
| 10 | `0.00%` | |
| 11 | `0.00E+00` | |
| 12 | `# ?/?` | |
| 13 | `# ??/??` | |
| 14 | `m/d/yyyy` | Culture code: `ShortDatePattern`. The standard gives `mm-dd-yy`; Office uses the locale's short date ([MS-OI29500], element `numFmt`; verify) |
| 15 | `d-mmm-yy` | |
| 16 | `d-mmm` | |
| 17 | `mmm-yy` | |
| 18 | `h:mm AM/PM` | |
| 19 | `h:mm:ss AM/PM` | |
| 20 | `h:mm` | |
| 21 | `h:mm:ss` | |
| 22 | `m/d/yyyy h:mm` | Culture code: `ShortDatePattern` followed by ` h:mm`. The standard gives `m/d/yy h:mm` |
| 23 to 26 | None | Reserved. `GetCode` returns null |
| 27 to 36 | None for `Invariant` | East Asian codes, from `BuiltInCodes` when the culture defines them |
| 37 | `#,##0_);(#,##0)` | The standard gives `#,##0 ;(#,##0)`; both produce the same text |
| 38 | `#,##0_);[Red](#,##0)` | The standard gives `#,##0 ;[Red](#,##0)`; same text |
| 39 | `#,##0.00_);(#,##0.00)` | The standard gives `#,##0.00;(#,##0.00)`, which has no trailing space after positive values (observed Excel behaviour, verified by a TR row in section 10) |
| 40 | `#,##0.00_);[Red](#,##0.00)` | As for 39 |
| 41 | `_(* #,##0_);_(* (#,##0);_(* "-"_);_(@_)` | Culture code (accounting without a symbol). Parentheses need no escape |
| 42 | `_($* #,##0_);_($* (#,##0);_($* "-"_);_(@_)` | Culture code (accounting). `$` stands for `CurrencySymbol` |
| 43 | `_(* #,##0.00_);_(* (#,##0.00);_(* "-"??_);_(@_)` | Culture code |
| 44 | `_($* #,##0.00_);_($* (#,##0.00);_($* "-"??_);_(@_)` | Culture code |
| 45 | `mm:ss` | |
| 46 | `[h]:mm:ss` | |
| 47 | `mm:ss.0` | The standard gives `mmss.0`; Excel shows `mm:ss.0` (observed Excel behaviour, verified by a TR row in section 10) |
| 48 | `##0.0E+0` | |
| 49 | `@` | |
| 50 to 81 | None for `Invariant` | East Asian and Thai codes, from `BuiltInCodes` when the culture defines them |
| 82 and above | None | `GetCode` returns null |

#### 6.13.12 Cultures and locale tags

`NumberFormatCulture.Invariant` holds:

| Member | Value |
|---|---|
| `DecimalSeparator`, `GroupSeparator` | `.` and `,` |
| `MonthNames` | January to December |
| `AbbreviatedMonthNames` | Jan to Dec |
| `DayNames` | Sunday to Saturday |
| `AbbreviatedDayNames` | Sun to Sat |
| `AMDesignator`, `PMDesignator` | `AM`, `PM` |
| `CurrencySymbol` | `$` |
| `ShortDatePattern` | `m/d/yyyy` |
| `LongDatePattern` | `dddd, mmmm d, yyyy` |
| `LongTimePattern` | `h:mm:ss AM/PM` |
| `BuiltInCodes` | The culture codes of section 6.13.11 |

`FromCultureInfo` copies a `CultureInfo`'s separators, names and designators. It converts the .NET date patterns to format tokens as follows:

- `yyyy` and `yy` stay as they are.
- `MMMM`, `MMM`, `MM` and `M` become `mmmm`, `mmm`, `mm` and `m`.
- `dddd`, `ddd`, `dd` and `d` stay as they are.
- `HH` and `H` become `hh` and `h`.
- `hh` and `h` become `hh` and `h` with `AM/PM`.
- `mm` and `ss` stay as they are.
- `tt` becomes `AM/PM`.
- Literals are quoted.

It derives IDs 14 and 22 from the short date pattern, and IDs 5 to 8 and 41 to 44 from the currency patterns.

The LCID table below serves `[$-LCID]` tags and the Enhancement members `FromLcid` and `FromLanguageTag` (FR-CHM-372). The LCID values are those of [MS-LCID].

| Language tag | LCID | Language tag | LCID |
|---|---|---|---|
| en-US | 0x0409 | pl-PL | 0x0415 |
| en-GB | 0x0809 | cs-CZ | 0x0405 |
| de-DE | 0x0407 | ru-RU | 0x0419 |
| fr-FR | 0x040C | uk-UA | 0x0422 |
| es-ES | 0x0C0A | tr-TR | 0x041F |
| it-IT | 0x0410 | ja-JP | 0x0411 |
| pt-BR | 0x0416 | zh-CN | 0x0804 |
| pt-PT | 0x0816 | zh-TW | 0x0404 |
| nl-NL | 0x0413 | ko-KR | 0x0412 |
| sv-SE | 0x041D | da-DK | 0x0406 |
| fi-FI | 0x040B | nb-NO | 0x0414 |

Tags are handled as follows.

1. `[$sym-LCID]`, for example `[$€-407]`, inserts `sym` as a literal. When the table lists the LCID, the section uses that culture's names.
2. `[$sym]` inserts `sym`.
3. `[$-LCID]` selects names only.
4. Hexadecimal digits above the low 16 bits of an LCID select calendars and number systems, and are ignored.
5. An LCID the table does not list uses the context culture's names.
6. `[$-F800]` and `[$-x-sysdate]` replace the rest of their section with `LongDatePattern`. `[$-F400]` and `[$-x-systime]` replace it with `LongTimePattern`. Verify the `x-` forms against Excel files in the TR corpus.

`FromLanguageTag` accepts the tags in the table, case-insensitively. A bare language subtag maps to the listed region (`de` to `de-DE`), and so do script subtags (`zh-Hans` to `zh-CN`, `zh-Hant` to `zh-TW`). Any other tag returns `Invariant`.

### 6.14 Date systems and serials

```csharp
namespace PowerSharp.Spreadsheet;

public readonly record struct SerialDateParts(int Year, int Month, int Day, int Hour, int Minute, int Second, int Millisecond);

public static class DateSerial
{
    public static double FromDateTime(DateTime value, DateSystem system);    // clock components; ArgumentOutOfRangeException outside the system
    public static double FromDateOnly(DateOnly value, DateSystem system);
    public static double FromTimeOnly(TimeOnly value);                       // fraction of a day
    public static bool TryToDateTime(double serial, DateSystem system, out DateTime value);   // Kind Unspecified
    public static bool TryToDateOnly(double serial, DateSystem system, out DateOnly value);
    public static bool TryGetParts(double serial, DateSystem system, out SerialDateParts parts);  // includes 1900-01-00 and 1900-02-29
    public static double GetSerialLimit(DateSystem system);                  // exclusive: 2,958,466 or 2,957,004
}
```

#### 6.14.1 The two date systems

| Property | `Excel1900` | `Excel1904` |
|---|---|---|
| Selected by | `x:workbookPr@date1904` absent or false; `c:date1904` false | `date1904` true |
| Serial 0 | 1900-01-00, the day before 1900-01-01. It has no calendar date and shows as `1/0/1900` with `m/d/yyyy` | 1904-01-01 |
| Serial 1 | 1900-01-01 | 1904-01-02 |
| Serial 60 | 1900-02-29. This day did not exist; it is kept for compatibility with earlier spreadsheet programs | 1904-03-01 |
| Serial 61 | 1900-03-01 | 1904-03-02 |
| Serial limit (exclusive) | 2,958,466; serial 2,958,465 is 9999-12-31 | 2,957,004; serial 2,957,003 is 9999-12-31 |
| Negative serials | Not valid for dates or times | Not valid for dates or times |
| Relation | For dates from 1904-01-01, the 1900 serial is the 1904 serial plus 1,462 | |

The fractional part of a serial is the time of day: 0.5 is 12:00 and 0.75 is 18:00. A time-only value is a serial in [0, 1).

#### 6.14.2 Serial to calendar date

1900 system, with n = ⌊serial⌋:

1. n = 0 gives 1900-01-00.
2. 1 ≤ n ≤ 59 gives 1899-12-31 plus n days.
3. n = 60 gives 1900-02-29.
4. n ≥ 61 gives 1899-12-30 plus n days.

1904 system: 1904-01-01 plus n days.

Serials outside the valid range have no date.

#### 6.14.3 Calendar date to serial

1. 1900 system: a date from 1900-03-01 gives the number of days since 1899-12-30. A date from 1900-01-01 to 1900-02-28 gives the number of days since 1899-12-31. Earlier dates have no serial.
2. 1904 system: the number of days since 1904-01-01. Earlier dates have no serial.
3. A time of day adds its ticks since midnight divided by 864,000,000,000, rounded to the nearest binary64 value.
4. A `DateTime` uses its clock components whatever its `Kind`, without time-zone conversion (constraint C7). An ISO 8601 `t="d"` value uses its clock time and ignores any offset.

#### 6.14.4 Serial to time of day

1. Take f = serial − ⌊serial⌋.
2. Compute the milliseconds of the day as f × 86,400,000, rounded half away from zero. A result of 86,400,000 advances the date by one day and becomes 0.
3. Formatting rounds to the displayed unit instead (section 6.13.9).
4. HOUR, MINUTE and SECOND round to the nearest second (section 6.11.8).

#### 6.14.5 Weekday

For a 1900 serial n ≥ 0, the weekday number with Sunday as 1 is ((n + 6) mod 7) + 1. A 1904 serial is first converted by adding 1,462. The other WEEKDAY return types renumber this result.

This reproduces Excel exactly, including dates before 1900-03-01. Excel shows those dates one weekday off from the real calendar: for example, it shows 1900-01-01 as a Sunday.

#### 6.14.6 Conversions to .NET types

- `FromDateTime` and `FromDateOnly` throw `ArgumentOutOfRangeException` for a date that has no serial. `Cell.SetValue` reports such a date as `UnsupportedCellValueException` (FR-CHM-276).
- `TryToDateTime` returns values of kind `DateTimeKind.Unspecified`. It returns false for 1900-01-00, for 1900-02-29 and for serials outside the range.
- `TryGetParts` also reports those two days, which formatting and YEAR, MONTH and DAY need.
- `TryToDateOnly` ignores the time of day.
- No conversion reads the host time zone or culture.

#### 6.14.7 DATE, EDATE and EOMONTH

1. DATE(year, month, day) truncates its arguments. A year from 0 to 1899 has 1900 added, so `DATE(124,1,1)` is 2024-01-01. A year below 0 or above 9999 gives `#NUM!`.
2. A month outside 1 to 12 rolls into the following or preceding years. A day outside the month rolls into the following or preceding months. So `DATE(2024,13,1)` is 2025-01-01 and `DATE(2024,3,0)` is 2024-02-29.
3. In the 1900 system, February 1900 has 29 days, so `DATE(1900,2,29)` is serial 60. EDATE and EOMONTH count February 1900 the same way (observed Excel behaviour, verified by a TR row in section 10).
4. A result outside the date system gives `#NUM!`.
5. EDATE(start_date, months) moves the month by months (truncated), keeps the day, and clips it to the last day of the target month. The time of day is dropped.
6. EOMONTH(start_date, months) returns the last day of the target month, with the time of day dropped.

#### 6.14.8 Changing the date system

Setting `ChartWorkbook.DateSystem` or `Chart.Date1904` changes how serials are read. It does not change stored values (FR-CHM-348). Every date cell therefore shows a date 1,462 days (four years and one day) later or earlier, as it does in Excel when the 1904 option is toggled. A caller who wants to keep the displayed dates must add or subtract 1,462 in the date cells.

### 6.15 Hidden cells, blanks and errors

| Cell state | Cache content written by refresh | Effective plotting input ([17]) |
|---|---|---|
| Blank | No `c:pt` for that index | Gap, span or zero per `DisplayBlanksAs` |
| Number | `c:pt` with the value and, when it differs from the cache format, a per-point `formatCode` | Plotted |
| Text in a number reference, also a text of digits or an empty text | `c:pt` with `0` | Plotted as 0 |
| `TRUE` or `FALSE` in a number reference | `c:pt` with `1` or `0` | Plotted |
| Error `#N/A` | `c:pt` with `#N/A` as the value text | Not plotted. With `c16r3:dispNaAsBlank` true, treated as blank |
| Other errors in a number reference | `c:pt` with `0` | Plotted as 0 |
| In a hidden row or column, `PlotVisibleOnly` true | No index: the later points move up and `ptCount` counts the shown cells. A multi-level label of a hidden row or column is lost | Not plotted |

A formula whose function is not supported keeps the point the cache had (FR-CHM-313). The rows were measured with the chart engine of Excel 16.0 build 20625 (`corpus/charts/refresh`); the caches of extended charts could not be observed and follow the same rules.

`ChartValueKind.Error` points read from files keep their token. DeckView shows them as `null` with an `errors` list.

### 6.16 Chart summary

`CreateSummary` (FR-CHM-390) builds the summary deterministically:

1. **Type phrase** from the chart type and grouping, for example "clustered column chart" or "pie chart"; "combination chart of column and line" for Combination.
2. **Title** from the effective title text, else the first axis title, else none.
3. **Axes.** For each non-deleted axis: title and effective declared bounds. The values the renderer computed are not available in the core.
4. **Series statistics.** For each plotted series, up to `MaxSeries` (default 10): count, minimum, maximum, sum, first and last values with their categories, and the trend.
   - Increasing: last greater than first, and at least 60% of consecutive steps increasing.
   - Decreasing: the mirror condition.
   - Flat: all values equal.
   - Mixed: otherwise.
   - None: fewer than two values.
5. **Data table.** A header of categories (or X values) and one row per series. Values are formatted with the series' effective number format, and the table is limited to `MaxCategories` (default 50) with `Truncated` set.
6. **Alt text** from a language template, for example "{type} of {series} by {category axis}: {extreme statement}; {trend statement}." Templates are team-authored and versioned. English is built in, and others can be added through `ChartSummaryOptions.Templates`. Long texts are cut at a word boundary to `MaxAltTextLength`.

### 6.17 Chart type recommendation

`ChartDataShape` holds:

- series count and point count;
- category kind: Text, Date, Number or None;
- whether values have negatives;
- whether each category's values sum to a meaningful whole;
- hierarchy depth;
- whether data comes in X–Y or X–Y–size tuples;
- whether a series looks like a distribution: many values and no categories;
- whether values are cumulative changes (flagged by the caller).

Rules are evaluated in order, adding scores. The table is team-authored and versioned, and every match adds a reason string.

| Condition | Candidates (score) |
|---|---|
| Hierarchy depth greater than or equal to 2 | Treemap (0.9), Sunburst (0.8) |
| Distribution: one series, more than 20 values, no categories | Histogram (0.9), BoxAndWhisker (0.7) |
| X–Y–size tuples | Bubble (0.95) |
| X–Y pairs with numeric X | ScatterWithMarkers (0.9), ScatterWithStraightLines when X is sorted (0.7) |
| Date categories, more than 6 points | Line (0.9), Area (0.6) |
| Part-to-whole, one series, at most 7 categories, no negatives | Pie (0.8), Doughnut (0.7) |
| Part-to-whole, several series | StackedColumn (0.8), PercentStackedColumn (0.7) |
| Text categories, long labels (more than 15 characters average) | ClusteredBar (0.85) |
| Text categories otherwise | ClusteredColumn (0.85), ClusteredBar (0.7) |
| Cumulative changes | Waterfall (0.9) |
| Stage counts decreasing | Funnel (0.8) |
| Two series with very different magnitudes (ratio over 100) | Combination of column and line on a secondary axis (0.6) |

**Final ranking.**

- Scores are capped at 1 and ties broken by `ChartType` order.
- An `IChartReadabilityScorer` ([17]), when given, multiplies each score by its readability score in [0, 1] for the target bounds.
- Recommendations never include 3D presets.

### 6.18 Data binding

**CSV**

1. Parse per RFC 4180 with configurable delimiter (default comma), quote and header row (default true).
2. The first column holds categories, unless `CategoryColumn` names another; the other columns are series.
3. Numbers parse invariant unless `Culture` is set. Empty fields are blanks; other text in a value column is rejected with its row and column.

**JSON**

1. Select a node with `Pointer` (RFC 6901, default the root).
2. An array of objects maps `CategoryField` and `SeriesFields` (default: the first string property is the category, the numeric properties are series in first-seen order).
3. An object of arrays maps keys to columns.
4. Numbers come from JSON numbers; strings that are numeric are accepted only with `CoerceStrings`.

**DataTable and rows.** Columns map like CSV columns, with typed values.

**Bind**

1. Validate everything first (atomic, FR-CHM-261).
2. Write cells in the default layout of section 6.8, reusing existing series by name when `MatchSeriesBy` is `Name`.
3. Remove series beyond the new data when `RemoveExtraSeries` is set.
4. Refresh caches, and return the `ChartBindingResult`.

Binding the same input twice produces identical workbook and chart parts.

## 7. Rendering rules

Not applicable. Chart layout and rendering, including the computed layout of the inventoried `Charts.IActualLayout`, are owned by [17](17-charts-rendering.md) and its RR-CHR rows. This chapter's obligations toward rendering are functional requirements:

- effective values (sections 6.1–6.3);
- the plotting data contract for blanks, errors and hidden cells (section 6.15);
- legend and title text (sections 6.6 and 6.7);
- the snapshot-service call sites for chartEx fallback pictures (section 5.2).

## 8. Errors, limits and security

### 8.1 Diagnostics

| Code | Name | Severity | Raised when | Result |
|---|---|---|---|---|
| PS1601 | ChartPartMissing | warning | A chart frame's relationship target is missing or is not a chart part | Frame kept with its graphic data preserved; [17] draws a placeholder; no chart model |
| PS1602 | InvalidChartValue | warning | An attribute value is unparseable or out of range | Value preserved verbatim; effective default used or value clamped |
| PS1603 | DuplicateSeriesIndex | warning | Two series share `c:idx` | Later duplicate renumbered (FR-CHM-041) |
| PS1604 | DanglingAxisReference | warning | A group or `c:crossAx` references a missing axis | Pairing repaired or a deleted axis created (FR-CHM-101) |
| PS1605 | CacheIndexOutOfRange | warning | A point index is at or above `ptCount`, or duplicated | Point ignored; the first occurrence wins |
| PS1606 | CacheValueNotNumeric | warning | A number cache holds non-numeric text | Point reads as Blank |
| PS1607 | WorkbookMissingOrCorrupt | warning | The embedded workbook is missing or unreadable | Caches used; recovery on edit (section 6.9) |
| PS1608 | WorkbookNotEditable | info | The workbook is Xlsb, legacy BIFF or encrypted | Preserved; recovery on edit |
| PS1609 | ExternalWorkbookUnresolved | warning | No resolver is configured or resolution failed | Caches kept |
| PS1610 | UnsupportedFunction | warning | Recalculation met a function outside the supported set | `#NAME?`; the cell keeps its cached value and chart caches are not overwritten |
| PS1611 | CircularReference | warning | A cycle was found while `ThrowOnCircularReference` is false | Cells of the cycle keep their cached values |
| PS1612 | StaleCacheOnSave | info | Stale caches were written because `RefreshStaleCaches` is false | Caches written stale |
| PS1613 | Date1904Mismatch | warning | Chart and workbook date systems differ at load | The chart flag is used until the first refresh |
| PS1614 | InvalidNumberFormat | warning | A format code cannot be parsed or exceeds limits | General used |
| PS1615 | ExtendedFallbackRetained | info | A chartEx was saved with its original fallback or a placeholder because no snapshot service was available | Fallback kept or placeholder written |
| PS1616 | UnknownExtendedLayout | warning | A `cx:series@layoutId` is not known | Series preserved verbatim, not modeled |
| PS1617 | InvalidLabelPositionForKind | warning | `c:dLblPos` is not allowed for the group kind | Preserved, ignored for effective values |
| PS1618 | StyleOutOfRange | warning | `c:style` or `c14:style` is outside its range | Preserved; style 2 used |
| PS1620 | FormulaParseFailedOnLoad | warning | A workbook formula does not parse | Formula kept as text with its cached value and not recalculated |
| PS1622 | TableRangeAdjusted | info | A data edit resized a table part | Old and new ranges reported |
| PS1623 | IterativeCalculationIgnored | warning | The workbook requests iterative calculation | Cycles treated as circular references |
| PS1624 | LegendEntryIndexOutOfRange | warning | A `c:legendEntry@idx` lies beyond the entry enumeration | Preserved, ignored |
| PS1625 | ChartLimitExceeded | warning | A chart has more series, points, points in one dimension or characters in one cached text than `MaxChartSeries`, `MaxChartDataPoints`, `MaxChartDimensionPoints` or `MaxChartCacheTextLength` allows; the message names the limit | The chart is not read (`Chart.IsReadable` is false) and its part is kept |

Codes PS1619, PS1621 and PS1626–PS1699 are reserved for this chapter.

### 8.2 Exceptions

| Exception | Thrown by | Inventoried counterpart |
|---|---|---|
| `ChartCombinationException` (`Rule`: Mixed2DAnd3D, AxesNotCombinable, TypeNotCombinable, TooManyAxisGroups, ExtendedNotCombinable) | Series and chart type changes, adding series of another type | `Charts.CannotCombine2DAnd3DChartsException`, `Charts.AxesCompositionNotCombinableException` |
| `FormulaCircularReferenceException` (cycle list) | `Recalculate`, `Refresh`, `Cell.Calculate` with `ThrowOnCircularReference` | `Spreadsheet.CellCircularReferenceException` |
| `FormulaSyntaxException` (position) | `SetFormula`, `SetFormulaR1C1`, `SetReference`, `SetDataRange` | `Spreadsheet.CellInvalidFormulaException` |
| `InvalidCellReferenceException` | `GetCell`, `GetCells`, reference setters | `Spreadsheet.CellInvalidReferenceException` |
| `UnsupportedCellValueException` (value type) | `Cell.SetValue(object)` with an unsupported type | `Spreadsheet.CellUnsupportedDataException` |
| `InvalidOperationException` | Kind-specific setters on unsupported kinds; switch row and column without a rectangular range | — |
| `ArgumentOutOfRangeException` | Setters given values outside the ranges of sections 3 and 5 | — |
| `FeatureNotSupportedException` | Data edits on pivot charts; classic and extended conversion before it is implemented | — |
| `ResourceLimitExceededException` | Limits of section 8.3 | — |

Every exception derives from `PowerSharpException` ([01](01-architecture.md) §10) and carries the chart or cell reference.

### 8.3 Limits and security

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CHM-900 | Chart limits MUST be enforced and configurable through the resource limits of [05]: series per chart (default 1,024), points per dimension (1,048,576), points per chart (1,000,000), cache text length (32,767 characters), category levels (256, as the catalog of [05] section 8.1 has it) and user shapes per chart (10,000); exceeding a limit through the API MUST throw `ResourceLimitExceededException` naming it, and a chart part of a file that exceeds one MUST be reported with PS1625, not read, and kept as it is, so that one chart does not stop the presentation from loading. A drawing with more shapes than `MaxChartUserShapes` leaves the chart unread like the other chart limits, and the part is kept. | P0 | M4 | U, F |
| FR-CHM-901 | Workbook limits MUST be enforced: package size and decompression ratio through [05] and [06], `MaxCells`, 1,048,576 rows and 16,384 columns, `MaxFormulaLength`, 64 levels of function nesting, 255 arguments per call and `MaxEvaluationDepth`. | P0 | M4 | U, F |
| FR-CHM-902 | External workbooks and linked data MUST be resolved only through the `IResourceResolver` of [05]; without a resolver, operations that need linked data MUST report PS1609 and keep the caches. | P0 | M4 | U |
| FR-CHM-903 | Formula evaluation MUST NOT perform I/O, network access, process creation or code execution; functions that would need them MUST evaluate to `#NAME?` (section 6.11). | P0 | M4 | U |
| FR-CHM-904 | Macro-enabled workbooks (Xlsm, Xltm) MUST be preserved without executing or interpreting VBA; their project parts follow the preservation rules of [33]. | P0 | M4 | U, R |
| FR-CHM-905 | Chart, chartEx, style, user-shape and workbook parts MUST be parsed with the safe XML reader settings of [06]: DTDs prohibited, no external entities, depth and size limits. | P0 | M4 | F |
| FR-CHM-906 | Missing or corrupt chart parts and workbooks MUST degrade to caches and diagnostics (PS1601, PS1607) instead of failing the load; `CorruptDocumentException` MUST be reserved for chart frames whose structure cannot be represented at all. | P0 | M4 | U, F |
| FR-CHM-907 | Every diagnostic of section 8.1 MUST be emitted with its stable code, the part name and the element path. | P0 | M4 | U |
| FR-CHM-908 | `Refresh`, `Recalculate`, `Bind` and workbook loading MUST honour cancellation at least every 4,096 cells or points. | P1 | M4 | U |
| FR-CHM-909 | Number format codes longer than 255 characters or with more than four sections MUST fall back to General with PS1614. | P1 | M4 | U |

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-CHM-001 | Loading a chart part with 10 series of 1,000 points each MUST take under 15 ms and allocate under 4 MB after warm-up. | P1 | M4 | B |
| NFR-CHM-002 | Loading a presentation MUST NOT read embedded workbook bytes (NFR-ARC-002); the blob-store counters MUST show zero workbook bytes read until the data API or a refresh needs cells. | P0 | M4 | B |
| NFR-CHM-003 | Loading a 10,000-cell embedded workbook MUST take under 30 ms after warm-up. | P1 | M4 | B |
| NFR-CHM-004 | A full recalculation of 10,000 formula cells using P0 functions MUST take under 50 ms, and an incremental recalculation after one cell edit with up to 100 dependents under 1 ms. | P1 | M4 | B |
| NFR-CHM-005 | Refreshing caches for 100,000 points MUST take under 40 ms. | P1 | M4 | B |
| NFR-CHM-006 | Number formatting MUST sustain at least 2,000,000 values per second for `0.00` and 500,000 per second for date formats on one core after warm-up, without allocation through the span-based `TryFormat` overloads. | P1 | M7 | B |
| NFR-CHM-007 | Writing a chart part with 10 series of 1,000 points MUST take under 10 ms. | P1 | M4 | B |
| NFR-CHM-008 | Numeric caches MUST be stored as contiguous `double` arrays with a sparse presence bitmap; 1,000,000 numeric points MUST use under 12 MB. | P1 | M7 | B |
| NFR-CHM-009 | Effective formatting of a 20-series chart MUST resolve in under 1 ms, cached per presentation version. | P1 | M4 | B |
| NFR-CHM-010 | DeckView chart fields at Content level for a deck with 50 charts MUST take under 10 ms. | P1 | M4 | B |
| NFR-CHM-011 | `ChartRecommender.Recommend` and `Chart.CreateSummary` MUST each take under 1 ms for 20 series of 100 categories. | P2 | M4 | B |
| NFR-CHM-012 | All chart and spreadsheet code MUST be NativeAOT and trim compatible with zero warnings (NFR-ARC-001) and safe for concurrent reads of an unmodified presentation (FR-ARC-070). | P0 | M4 | C, U |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-CHM-001 | A chart round-trip corpus (at least 400 charts covering every preset, every extended layout, the Office extensions, external links and user shapes, from PowerPoint 2016 and later and from other producers) MUST load and save with no semantic XML difference through the round-trip harness of [36]. | P0 | M4 | R |
| TR-CHM-002 | Every written chart, chartEx, style, color, user-shape and workbook part MUST validate against the ECMA-376-1:2016 schemas and the latest [MS-ODRAWXML] and [MS-XLSX] schemas through the schema validation harness of [36]. | P0 | M4 | C |
| TR-CHM-003 | Every preset created by `AddChart` and every chart operation fixture MUST open in PowerPoint without repair on the reference runner, with the result recorded per release. | P0 | M4 | M |
| TR-CHM-004 | An element-coverage audit MUST show at least one read test and one write test for every row of the section 5 mapping tables. | P0 | M4 | U |
| TR-CHM-005 | A preservation test MUST inject unknown elements, attributes and extensions at every chart anchor kind and verify byte-identical re-emission. | P0 | M4 | R |
| TR-CHM-006 | Create and edit scenarios saved twice MUST produce byte-identical chart parts and workbooks (constraint C8). | P0 | M4 | R |
| TR-CHM-007 | Observed-behaviour fixtures created by the team in current PowerPoint MUST pin the behaviours that no standard publishes, recorded in `docs/notes/chart-observations.md` and asserted by tests: absent-element behaviour (round corners, automatic titles, vary colors, blanks), default series names, allowed label positions, percentage rules, legend-entry indexing and title rules. | P0 | M4 | U, M |
| TR-CHM-008 | Fixtures with and without style parts and with absent formatting MUST be compared with PowerPoint renders to confirm that effective values ignore style parts (section 6.1). | P1 | M4 | V |
| TR-CHM-009 | Automatic-color fixtures (all 48 styles, vary colors, more than 6 and more than 54 series, every extended layout) MUST match PowerPoint renders within the color tolerance of [17]. | P1 | M4 | V |
| TR-CHM-010 | Chart text default fixtures MUST confirm the font, size, weight and color defaults of section 6.3 against PowerPoint renders. | P1 | M4 | V |
| TR-CHM-011 | A formula conformance suite of team-created workbooks with Excel-computed expected values MUST cover every supported function with at least three cases, including error cases, plus operator precedence and coercion. | P0 | M4 | U |
| TR-CHM-012 | Recalculation tests MUST cover dependency ordering, incremental updates, circular references with both settings, volatile functions with a fixed `TimeProvider`, and determinism. | P0 | M4 | U |
| TR-CHM-013 | A number-format conformance suite of at least 2,000 (code, value) pairs with Excel-produced expected text MUST cover sections, conditions, colors, dates in both date systems, elapsed times, fractions, scientific notation, and General in chart and cell modes. | P0 | M4 | U |
| TR-CHM-014 | Workbooks written by PowerSharp MUST open in Excel and in PowerPoint's chart data editor without repair, and their XML MUST match golden files. | P0 | M4 | C, M |
| TR-CHM-015 | Cache-refresh fixtures (hidden cells, blanks, errors, multi-level categories, extended dimensions) MUST match the caches PowerPoint writes after editing the same data. | P1 | M4 | R |
| TR-CHM-016 | Data API scenarios (add, insert, remove and move series; categories; switch row and column; set data range; literal-only charts) MUST produce charts equivalent to those PowerPoint produces for the same edits. | P0 | M4 | R |
| TR-CHM-017 | Every combination rule MUST have positive and negative tests, and files that violate the rules MUST round-trip unchanged. | P0 | M4 | U, R |
| TR-CHM-018 | Chart XML, chartEx XML, style parts, workbook packages and formulas MUST be fuzzed through the fuzzing harness of [36] with no crash, hang or unbounded allocation. | P0 | M4 | F |
| TR-CHM-019 | Every chart operation MUST have tests for valid apply, each validation error, dry run and rollback (TR-AIX-002). | P0 | M4 | U |
| TR-CHM-020 | Snapshot tests MUST cover the chart fields of every DeckView detail level on the chart corpus (TR-AIX-001). | P0 | M4 | U |
| TR-CHM-021 | Every PSL16xx rule MUST have positive and negative fixtures, and its suggested operations MUST be shown to clear or reduce the finding (TR-AIX-004). | P1 | M4 | U |
| TR-CHM-022 | Enhancement tests MUST cover summaries (golden summaries per family), recommendations (golden rankings for the rule table), binding (CSV, JSON and DataTable fixtures, rejected cells, idempotence) and the `ChartSpec` round trip. | P1 | M4 | U |
| TR-CHM-023 | The benchmarks of section 9 MUST run in the performance suite with trend storage. | P1 | M4 | B |
| TR-CHM-024 | When a new revision of [MS-ODRAWXML], [MS-OI29500] or [MS-XLSX] is published, the extension URIs, defaults and deviation tables of sections 5.9 and 5.14 MUST be rechecked and the recorded revision updated (ADR-0008). | P2 | M7 | M |

Exit criteria for E16:

1. TR-CHM-001 to TR-CHM-006 pass on the M4 corpus. Every preset, extended layout and operation fixture opens in PowerPoint without repair.
2. The workbook writer and formula engine pass TR-CHM-011 to TR-CHM-014, with the supported and unsupported function lists of section 6.11 published.
3. The observed-behaviour notes (TR-CHM-007) exist for every provisional statement in sections 5.14 and 6.
4. Every operation of §12.3 and every lint rule of §12.5 is implemented with its tests, and DeckView snapshots are green.
5. `spec coverage` lists no uncovered type of this chapter, and every P0 requirement is done.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `Charts.Chart`, `Charts.IChart` | `ChartFrame` (shape) and `Chart` | FR-CHM-001..010, FR-CHM-120..124 | P0 | Theme override, user shapes, rounded corners, blanks display and data labels over maximum are on `Chart`; layout validation is in [17] |
| `Charts.IChartComponent` | `ChartElement` base class (`Chart`, `Ref`) | FR-CHM-420, IR-CHM-001 | P0 | Back-reference to the chart on every element |
| `Charts.ChartPlotArea`, `Charts.IChartPlotArea` | `PlotArea` | FR-CHM-020..032, FR-CHM-125 | P0 | Actual position: `ChartLayout` of [17] |
| `Charts.AxesManager`, `Charts.IAxesManager` | `PlotArea.Axes`, `PlotArea.GetAxis(AxisRole)` | FR-CHM-020, FR-CHM-100 | P0 | Roles: section 6.5 |
| `Charts.Axis`, `Charts.IAxis` | `ChartAxis` | FR-CHM-100..112 | P0 | Actual min, max and units: `AxisScale` of [17] |
| `Charts.AxisFormat`, `Charts.IAxisFormat` | `ChartAxis.Format` (`ChartElementFormat`) | FR-CHM-190 | P0 | |
| `Charts.AxisPositionType` | `AxisPosition` | FR-CHM-100 | P0 | |
| `Charts.CategoryAxisType` | `AxisKind` Category or Date, `ChartAxis.SetCategoryKind` | FR-CHM-084, FR-CHM-107 | P1 | |
| `Charts.CrossesType` | `AxisCrosses` with `CrossesAt` | FR-CHM-103 | P0 | |
| `Charts.DisplayUnitType` | `BuiltInDisplayUnit`, `DisplayUnits.Custom` | FR-CHM-105 | P1 | |
| `Charts.TickLabelPositionType` | `TickLabelPosition` | FR-CHM-100 | P0 | |
| `Charts.TickMarkType` | `TickMark` | FR-CHM-100 | P0 | |
| `Charts.TimeUnitType` | `TimeUnit` | FR-CHM-107 | P1 | |
| `Charts.AxisAggregationType` | `HistogramBinMode` | FR-CHM-214 | P0 | Binning lives on the series layout properties, as in `cx:` |
| `Charts.ChartData`, `Charts.IChartData` | `ChartData` | FR-CHM-250..262, FR-CHM-340..348 | P0 | Workbook streams, data range, external links, refresh, switch row and column |
| `Charts.ChartDataSourceType` | `ChartDataSourceKind` | FR-CHM-344 | P0 | |
| `Charts.WorkbookType` | `WorkbookFormat` | FR-CHM-270 | P1 | Xlsb and legacy BIFF are read-only (recovery) |
| `Charts.ChartDataWorkbook`, `Charts.IChartDataWorkbook` | `PowerSharp.Spreadsheet.ChartWorkbook` | FR-CHM-258, FR-CHM-270..284 | P0 | |
| `Charts.ChartDataWorksheet`, `Charts.IChartDataWorksheet` | `Worksheet` | FR-CHM-271, FR-CHM-277 | P0 | |
| `Charts.ChartDataWorksheetCollection`, `Charts.IChartDataWorksheetCollection` | `ChartWorkbook.Worksheets` | FR-CHM-271 | P0 | |
| `Charts.ChartDataCell`, `Charts.IChartDataCell` | `Cell` | FR-CHM-272..276, FR-CHM-300..314 | P0 | Value, formula, R1C1 formula, number format, hidden state, calculate |
| `Charts.ChartCellCollection`, `Charts.IChartCellCollection` | `ChartWorkbook.GetCells(range)`, `CellRange` | FR-CHM-275 | P1 | Address and concatenated text helpers |
| `Charts.ChartCategory`, `Charts.IChartCategory` | `ChartCategory`, `ChartValues` (categories) | FR-CHM-080..085 | P0 | Cell or literal source, cached value |
| `Charts.ChartCategoryCollection`, `Charts.IChartCategoryCollection` | `ChartCategories` | FR-CHM-080..085 | P0 | |
| `Charts.ChartCategoryLevelsManager`, `Charts.IChartCategoryLevelsManager` | `ChartCategories.GetGroups`, `SetGroupLabel` | FR-CHM-080, FR-CHM-083 | P1 | Multi-level categories |
| `Charts.ChartSeries`, `Charts.IChartSeries` | `ChartSeries` | FR-CHM-040..049 | P0 | Group-level values exposed read-only through `Group` |
| `Charts.ChartSeriesCollection`, `Charts.IChartSeriesCollection` | `Chart.Series`, `ChartData.AddSeries`, `InsertSeries`, `RemoveSeries`, `MoveSeries` | FR-CHM-002, FR-CHM-046, FR-CHM-251 | P0 | |
| `Charts.ChartSeriesGroup`, `Charts.IChartSeriesGroup` | `ChartGroup` and its sealed subclasses | FR-CHM-020..032 | P0 | |
| `Charts.IChartSeriesGroupCollection` | `PlotArea.Groups` | FR-CHM-020 | P0 | |
| `Charts.IChartSeriesReadonlyCollection` | `ChartGroup.Series` | FR-CHM-020 | P0 | |
| `Charts.CombinableSeriesTypesGroup` | `ChartGroupDescriptor` | FR-CHM-031 | P1 | |
| `Charts.ChartDataPoint`, `Charts.IChartDataPoint` | `ChartDataPoint` view and `DataPointFormat` | FR-CHM-090..095 | P0 | Actual geometry: `DataPointLayout` of [17] |
| `Charts.ChartDataPointCollection`, `Charts.IChartDataPointCollection` | `ChartSeries.Points`, point append methods | FR-CHM-090, FR-CHM-254 | P0 | Per-kind add-point methods map to one set of append methods |
| `Charts.ChartDataPointLevel`, `Charts.IChartDataPointLevel` | `HierarchyLevelFormat` | FR-CHM-094 | P2 | |
| `Charts.ChartDataPointLevelsManager`, `Charts.IChartDataPointLevelsManager` | `ChartDataPoint.Levels` | FR-CHM-094 | P2 | |
| `Charts.BaseChartValue`, `Charts.IBaseChartValue` | `ChartValues` (`Source`, `Formula`) | FR-CHM-060..067 | P0 | |
| `Charts.CachedChartValue`, `Charts.ICachedChartValue` | `ChartValue` read from caches | FR-CHM-061..064 | P0 | |
| `Charts.DoubleChartValue`, `Charts.IDoubleChartValue` | `ChartValue` (Number) | FR-CHM-060 | P0 | |
| `Charts.StringChartValue`, `Charts.IStringChartValue` | `ChartText` (series names) | FR-CHM-043 | P0 | |
| `Charts.StringOrDoubleChartValue`, `Charts.IStringOrDoubleChartValue` | `ChartValue` (Number or Text), scatter X values | FR-CHM-060 | P0 | |
| `Charts.ISingleCellChartValue` | `ChartValues.SetReference` with a one-cell range | FR-CHM-066 | P0 | |
| `Charts.IMultipleCellChartValue` | `ChartText` and `ChartValues` references over several cells | FR-CHM-060 | P1 | |
| `Charts.DataSourceType` | `ChartValueSource` | FR-CHM-060 | P0 | |
| `Charts.DataSourceTypeForErrorBarsCustomValues`, `Charts.IDataSourceTypeForErrorBarsCustomValues` | `ErrorBars.Plus` and `ErrorBars.Minus` sources | FR-CHM-163 | P1 | |
| `Charts.ErrorBarsCustomValues`, `Charts.IErrorBarsCustomValues` | `ChartDataPoint.ErrorPlus`, `ErrorMinus` | FR-CHM-163 | P1 | |
| `Charts.ErrorBarsFormat`, `Charts.IErrorBarsFormat` | `ErrorBars` | FR-CHM-162, FR-CHM-166 | P0 | |
| `Charts.ErrorBarType` | `ErrorBarType` | FR-CHM-162 | P0 | |
| `Charts.ErrorBarValueType` | `ErrorBarValueType` | FR-CHM-162 | P0 | |
| `Charts.ChartTitle`, `Charts.IChartTitle` | `ChartTitle` | FR-CHM-120..122 | P0 | |
| `Charts.IOverridableText` | `ChartTitle.SetText`, `DataLabel.SetText`, `TrendlineLabel.Text` | FR-CHM-120, FR-CHM-146 | P1 | Rich text overrides |
| `Charts.IFormattedTextContainer` | `TextFormat` on titles, legend, axes, data labels, data table and legend entries | FR-CHM-191 | P0 | |
| `Charts.ChartTextFormat`, `Charts.IChartTextFormat` | `ChartTextFormat` | FR-CHM-191, FR-CHM-193 | P0 | Copy to and from text bodies |
| `Charts.IChartTextBlockFormat` | `ChartTextFormat.Body` ([11] body properties) | FR-CHM-191 | P0 | |
| `Charts.IChartParagraphFormat` | `ChartTextFormat.Paragraph` | FR-CHM-191 | P0 | |
| `Charts.ChartPortionFormat`, `Charts.IChartPortionFormat` | `ChartTextFormat.DefaultRun` | FR-CHM-191 | P0 | |
| `Charts.ILayoutable` | `ManualLayout` on title, legend, plot area, labels | FR-CHM-125..128 | P0 | |
| `Charts.LayoutTargetType` | `LayoutTarget` | FR-CHM-125 | P0 | |
| `Charts.Legend`, `Charts.ILegend` | `Legend` | FR-CHM-123, FR-CHM-124 | P0 | |
| `Charts.LegendEntryCollection`, `Charts.ILegendEntryCollection` | `Legend.Overrides`, `Legend.GetEntries` | FR-CHM-124 | P0 | Indexing: section 6.6 |
| `Charts.LegendEntryProperties`, `Charts.ILegendEntryProperties` | `LegendEntry` | FR-CHM-123 | P0 | |
| `Charts.LegendPositionType` | `LegendPosition` | FR-CHM-123 | P0 | |
| `Charts.DataLabel`, `Charts.IDataLabel` | `DataLabel` | FR-CHM-140..150 | P0 | Text without rendering: `GetText`; actual box: [17] |
| `Charts.DataLabelCollection`, `Charts.IDataLabelCollection` | `DataLabelSettings` (series level) and `Labels` | FR-CHM-140..142, FR-CHM-150 | P0 | |
| `Charts.DataLabelFormat`, `Charts.IDataLabelFormat` | `DataLabelSettings` flags, separator, position, number format | FR-CHM-141, FR-CHM-144, FR-CHM-145 | P0 | |
| `Charts.LegendDataLabelPosition` | `DataLabelPosition` | FR-CHM-143 | P0 | |
| `Charts.DataTable`, `Charts.IDataTable` | `ChartDataTable` | FR-CHM-184 | P1 | |
| `Charts.DisplayBlanksAsType` | `BlanksDisplay` | FR-CHM-003 | P0 | |
| `Charts.Format`, `Charts.IFormat` | `ChartElementFormat` | FR-CHM-190, FR-CHM-194 | P0 | |
| `Charts.ChartLinesFormat`, `Charts.IChartLinesFormat` | `ChartLines` | FR-CHM-109, FR-CHM-165 | P0 | |
| `Charts.Marker`, `Charts.IMarker` | `Marker` | FR-CHM-180, FR-CHM-181 | P0 | |
| `Charts.MarkerStyleType` | `MarkerSymbol` | FR-CHM-180 | P0 | |
| `Charts.ChartWall`, `Charts.IChartWall` | `ChartSurface` (floor, side wall, back wall) | FR-CHM-183 | P1 | |
| `Charts.PictureType` | `PictureFormat` | FR-CHM-185 | P1 | |
| `Charts.Rotation3D`, `Charts.IRotation3D` | `View3D` | FR-CHM-182 | P0 | |
| `Charts.ChartShapeType` | `BarShape` | FR-CHM-022 | P0 | |
| `Charts.BubbleSizeRepresentationType` | `BubbleSizeRepresents` | FR-CHM-025 | P0 | |
| `Charts.PieSplitType` | `OfPieSplitType` | FR-CHM-024 | P0 | |
| `Charts.IPieSplitCustomPointCollection`, `Charts.PieSplitCustomPointCollection` | `OfPieChartGroup.CustomSplitPoints` | FR-CHM-024 | P1 | |
| `Charts.Trendline`, `Charts.ITrendline` | `Trendline` | FR-CHM-160, FR-CHM-161 | P0 | Fitted equation: `ChartMath` of [17] |
| `Charts.TrendlineCollection`, `Charts.ITrendlineCollection` | `ChartSeries.Trendlines`, `AddTrendline`, `RemoveTrendline` | FR-CHM-161 | P0 | |
| `Charts.TrendlineType` | `TrendlineType` | FR-CHM-160 | P0 | |
| `Charts.UpDownBarsManager`, `Charts.IUpDownBarsManager` | `UpDownBars` | FR-CHM-164 | P0 | |
| `Charts.ParentLabelLayoutType` | `ParentLabelLayout` | FR-CHM-216 | P0 | |
| `Charts.QuartileMethodType` | `QuartileMethod` | FR-CHM-215 | P0 | |
| `Charts.StyleType` | `ChartStyle` (1–48) | FR-CHM-004, FR-CHM-202 | P1 | |
| `Charts.ChartType` | `ChartType` (81 presets, Combination, Unknown) | FR-CHM-230..237, FR-CHM-380 | P0 | PowerSharp spells `PercentStacked`; the inventory's `Map` is `RegionMap` |
| `Charts.ChartTypeCharacterizer` | `ChartTypes.GetTraits`, `ChartTypeTraits` | FR-CHM-380..382 | P0 | |
| `Charts.AxesCompositionNotCombinableException` | `ChartCombinationException` (`AxesNotCombinable`) | FR-CHM-242 | P0 | |
| `Charts.CannotCombine2DAnd3DChartsException` | `ChartCombinationException` (`Mixed2DAnd3D`) | FR-CHM-241 | P0 | |
| `Spreadsheet.CellCircularReferenceException` | `FormulaCircularReferenceException` | FR-CHM-320..327 | P0 | |
| `Spreadsheet.CellInvalidFormulaException` | `FormulaSyntaxException` | FR-CHM-300..314 | P0 | |
| `Spreadsheet.CellInvalidReferenceException` | `InvalidCellReferenceException` | FR-CHM-275 | P0 | |
| `Spreadsheet.CellUnsupportedDataException` | `UnsupportedCellValueException` | FR-CHM-276 | P0 | |
| `ISpreadsheetOptions`, `SpreadsheetOptions` | `ChartWorkbookOptions` (`LoadOptions.Charts`) | FR-CHM-343, FR-CHM-360..372 | P0 | Workbook recovery from caches; culture for formatting without ICU (`FormatCulture`) |

## 12. AI surface

The chart AI surface plugs into the agent interface of [38](38-ai-agent-interface.md). Its typed counterparts are the APIs of sections 3 and 4, and the FR rows for it are FR-CHM-420..437 (section 4.26).

### 12.1 DeckView fields

| Detail level | Field (on graphic-frame nodes hosting charts) | Content |
|---|---|---|
| Content | `chart.ref`, `chart.type`, `chart.kind` | Ref of the chart; `ChartType` in camelCase (`clusteredColumn`, `combination`); `classic` or `extended` |
| Content | `chart.title` | Effective title text (section 6.7) or null |
| Content | `chart.categories`, `chart.categoryLevels` | Level-0 labels as formatted text; for multi-level categories, all levels as arrays of arrays |
| Content | `chart.series[]` | `ref`, `name`, `type` (only when the chart is a combination), `axisGroup`, `values` (numbers or null), plus `xValues`, `bubbleSizes` or `sizes` where the kind uses them |
| Content | `chart.axes[]` | `ref`, `role`, `title` |
| Content | `chart.dataSource`, `chart.counts` | `embedded`, `external`, `literal` or `none`; series and point counts, with `truncated` flags (FR-CHM-425) |
| Content | `chart.shapes[]` | The user shapes, each with `ref`, `name`, `text`, `from` {`x`, `y`} and `to` {`x`, `y`}, or `width` and `height` (EMU) for an anchor of a fixed size |
| Layout | `chart.legend` | `visible`, `position`, `overlay` |
| Layout | `chart.plotArea`, `chart.titleLayout` | Declared manual layouts (fractions, mode, target). The layout of the title is its own member, because `chart.title` is a string at every level |
| Layout | `chart.axes[]` | Declared `min`, `max`, `majorUnit`, `minorUnit`, `logBase`, `reversed`, `numberFormat`, `crosses`, `displayUnits`, `tickLabelRotation`, `tickLabelSkip`, `deleted`. Computed values are added by [17] as `chart.layout` |
| Style | `chart.style`, `chart.palette` | Style number, palette name |
| Style | `chart.series[].fill`, `.line`, `.marker` | Effective colors as hex and theme slot, line width in points, marker symbol and size |
| Style | `chart.points[]` | Only points with overrides: `ref` and effective fill |
| Style | `chart.font` | Effective chart text font family, size and color |
| Full | `chart.dataLabels`, `chart.trendlines[]`, `chart.errorBars[]` | Effective label settings per series; trendline type, order, period and display flags; error-bar settings |
| Full | `chart.workbook` | `format`, `sheets`, `dataRange`, `formulaCount`, `unsupportedFunctions`, `externalLink`, `recovered` |
| Full | `chart.staleCaches`, `chart.notes` | Stale-cache flag; informational notes (rule-violating combinations, recovered data) |
| Full | `chart.extended` | Extended settings (binning, quartile method, parent labels, subtotals, region map settings) |
| Full | `chart.summary` | `ChartSummary`: type phrase, alt-text candidate and series statistics (the data table only when `DescribeOptions` asks for it) |
| Full | `chart.explain` | Optional per-element effective-format sources (FR-CHM-401) |

### 12.2 Element refs

The chart steps of the [38](38-ai-agent-interface.md) §4.1 grammar apply.

| Step | Under | Meaning |
|---|---|---|
| `chart` | graphic frame | The chart |
| `series:N` | chart | Series at position N of `Chart.Series` (plot order; positional, guards apply) |
| `point:N` | series | Point with point index N |
| `axis:category`, `axis:value`, `axis:secondaryValue`, `axis:series` | chart | Axis by role (section 6.5) |
| `title` | chart, axis | Chart title or axis title |
| `legend` | chart | The legend |
| `dataLabels` | chart, series, point | Labels of the first group, the series' labels or a point's label |

The following steps are added by this chapter and require the [38] grammar extension listed in the report:

| Step | Under | Meaning |
|---|---|---|
| `axis:secondaryCategory` | chart | Secondary category axis |
| `legendEntry:N` | legend | Entry N of section 6.6 |
| `trendline:N` | series | Trendline N of the series |
| `errorBars:x`, `errorBars:y` | series | Error bars by direction |
| `plotArea`, `dataTable`, `floor`, `backWall`, `sideWall` | chart | Chart parts |
| `upBars`, `downBars` | chart | Up/down bars of the first group that has them |
| `shape:N` | chart | User shape by its ID in the drawing of the chart |
| `workbook` | chart | The chart's workbook |
| `sheet:N` | workbook | Worksheet N (zero-based) |
| `cell:rRcC` | sheet | Worksheet cell (zero-based row and column, same syntax as table cells) |

Examples: `slide:258/shape:3/chart/series:1/point:4`, `slide:258/shape:3/chart/axis:secondaryValue/title`, `slide:258/shape:3/chart/workbook/sheet:0/cell:r1c2`.

### 12.3 Operations

Common rules:

- Every operation takes `target` as an element ref.
- Colors are `#RRGGBB` or `{ "theme": "accent1", "lumMod": 75000, "lumOff": 0 }`.
- Sizes are points.
- Bounds follow [38] conventions: EMU integers or percent-of-slide strings.
- Series and point targets accept `expectText` or `expectValue` guards.
- Every operation runs inside the [38] transaction and refreshes caches before returning.

| Operation | Parameters (type, range) | Validation and errors |
|---|---|---|
| `addChart` | `slide` (ref); `bounds`; `type` (ChartType name or `auto`); exactly one of `data` {`categories` (array, or array of arrays for levels), `series` [{`name`, `values` (number or null)[], `xValues`, `bubbleSizes`, `sizes`, `type`, `axisGroup` primary or secondary}]}, `csv` (string), `json` {`value`, `pointer`, `categoryField`, `seriesFields`}, `tableRef` (ref of a table shape); optional `title` (string, null for none, or `auto`), `legend` (right, left, top, bottom, topRight, none), `style` (1–48), `palette`, `dataLabels` (as `setDataLabels`), `numberFormat`, `altText` (string or `summary`) | 1–255 series; shapes per type (stock 3 or 4 series, bubble needs sizes, scatter needs X values, treemap and sunburst need levels and sizes); combination rules. PSA1601, PSA1602, PSA1603, PSA1605, PSA1618, PSA1619, PSA1620, PSA3804 |
| `setChartData` | `target` (chart); `categories`; `series` (replace all) or `seriesUpdates` [{`series` (index or name), `name`, `values`, `xValues`, `bubbleSizes`, `sizes`}]; or `csv` or `json`; `matchSeriesBy` (position default, or name); `removeExtraSeries` (bool) | PSA1602, PSA1604, PSA1605, PSA1615, PSA1616 |
| `setPointValue` | `target` (point); `value` (number or null); optional `xValue`, `bubbleSize` | Guard `expectValue`. PSA1604, PSA1615, PSA1616, PSA3802 |
| `setChartType` | `target` (chart); `type`; `keepFormatting` (default true) | PSA1601, PSA1603, PSA1617; dropped properties are listed in the result |
| `setSeriesType` | `target` (series); `type`; `axisGroup` | PSA1601, PSA1603 |
| `addSeries` | `target` (chart); `name`; `values`; optional `xValues`, `bubbleSizes`, `type`, `axisGroup`, `position` | PSA1602, PSA1603, PSA1619 |
| `deleteSeries` | `target` (series); `clearCells` (default false) | PSA1604 |
| `moveSeries` | `target` (series); `position` (0 to count − 1) | PSA1604 |
| `setChartTitle` | `target` (chart or axis); `text` (string, runs [{`text`, `bold`, `italic`, `size`, `color`}], null to remove, or `auto`); `overlay`; `fontSize` (1–400); `bold`; `color` | PSA3804, PSA3806 |
| `setLegend` | `target` (chart); `visible`; `position`; `overlay`; `fontSize`; `hiddenEntries` and `shownEntries` (entry indices) | PSA1604 |
| `setAxis` | `target` (axis); `visible`; `title`; `min`, `max` (number or `auto`); `majorUnit`, `minorUnit` (greater than 0 or `auto`); `logBase` (2–1000 or null); `reversed`; `numberFormat` {`code`, `sourceLinked`}; `tickLabelPosition`; `majorTickMark`, `minorTickMark`; `majorGridlines`, `minorGridlines` (bool); `crosses` (autoZero, max, min or a number); `displayUnits` (none, a built-in name or a number greater than 0); `labelRotation` (−90–90); `tickLabelSkip`, `tickMarkSkip` (at least 1 or `auto`); `categoryType` (text, date, auto); `baseTimeUnit`; `position`; `fontSize` | PSA1606, PSA1607, PSA1608, PSA3806 |
| `setDataLabels` | `target` (chart, series or point); `show` {`value`, `categoryName`, `seriesName`, `percentage`, `bubbleSize`, `legendKey`, `valueFromCells`}; `position`; `numberFormat`; `separator`; `leaderLines`; `fontSize`; `color`; `valueFromCellsRange` (formula); `text` (point only: string or runs with fields); `delete` | PSA1606, PSA1608, PSA1609, PSA1613 |
| `setSeriesFormat` | `target` (series); `fill` (color, `none`, or gradient {`stops`, `angle`}); `line` {`color`, `width` (0–1584), `dash`, `none`}; `marker` {`symbol`, `size` (2–72), `fill`, `line`}; `smooth`; `invertIfNegative`; `invertedFill`; `explosion` (0–400); `shape` | PSA1606, PSA3806 |
| `setPointFormat` | `target` (point); the fields of `setSeriesFormat` that apply to points; `isSubtotal` (waterfall); `clear` (bool) | PSA1604, PSA1606 |
| `setChartStyle` | `target` (chart); `style` (1–48); `palette` (catalog name, including the accessible palettes); `keepOverrides` (default false) | PSA1620 |
| `setChartLayout` | `target` (plot area, chart or axis title, legend, data label, trendline label); `layout` {`x`, `y`, `width`, `height` (finite fractions), `mode` (factor or edge), `target` (inner or outer)} or `auto` | PSA1614 |
| `setChartText` | `target` (chart or a text-bearing element); `fontFamily`; `fontSize` (1–400); `color`; `bold`; `italic`; `clearOverrides` | PSA3806 |
| `setChartOptions` | `target` (chart); `group` (index, default 0); `displayBlanksAs`; `plotVisibleOnly`; `roundedCorners`; `showDataLabelsOverMax`; `varyColors`; `gapWidth` (0–500); `overlap` (−100–100); `gapDepth` (0–500); `holeSize` (1–90); `firstSliceAngle` (0–360); `bubbleScale` (0–300); `showNegativeBubbles`; `sizeRepresents`; `ofPie` {`type`, `splitType`, `splitPosition`, `customPoints`, `secondPieSize` (5–200)}; `radarStyle`; `scatterStyle`; `wireframe` | PSA1604, PSA1606, PSA3806 |
| `addTrendline`, `setTrendline`, `removeTrendline` | `target` (series, or trendline for set and remove); `type`; `order` (2–6); `period` (2–255); `forward`, `backward` (0 or more); `intercept`; `displayEquation`; `displayRSquared`; `name`; `line` | PSA1604, PSA1606, PSA3806 |
| `setErrorBars` | `target` (series); `direction` (x or y); `type` (both, minus, plus); `valueType` (fixed, percentage, standardDeviation, standardError, custom); `value` (0 or more); `plus`, `minus` (number arrays or a formula); `noEndCap`; `line`; `remove` | PSA1606, PSA1609, PSA3806 |
| `setChartLines` | `target` (chart); `group`; `dropLines`, `highLowLines`, `seriesLines` (bool or line); `upDownBars` {`visible`, `gapWidth`, `upFill`, `downFill`} | PSA1606 |
| `addChartShape` | `target` (chart); `kind` (`autoShape`, `textBox`, `line`); `from` {`x`, `y`}, `to` {`x`, `y`} (fractions 0 to 1 of the chart); `preset` (auto shapes only, default `rect`); `name`; `altText`; `text` (not for lines) | Adds a user shape above the elements of a classic chart and returns its ref. PSA1617 for an extended chart, PSA1602 for a member that the kind does not have, PSA3806 for a fraction outside 0 to 1, PSA1619 at the limit |
| `setDataTable` | `target` (chart); `visible`; `horizontalBorder`; `verticalBorder`; `outline`; `legendKeys`; `fontSize` | PSA1606 |
| `setView3D` | `target` (chart); `rotX` (−90–90); `rotY` (0–360); `perspective` (0–240); `depthPercent` (20–2000); `heightPercent` (5–500 or `auto`); `rightAngleAxes` | PSA1606, PSA3806 |
| `setWorkbookCells` | `target` (chart, workbook or sheet); `anchor` (`Sheet1!B2`); `values` (2D array of number, string, boolean, null, {`formula`} or {`date`}); `numberFormat`; `recalculate` (default true); `createWorkbook` (bool, for literal-only charts) | PSA1609, PSA1610, PSA1611, PSA1616, PSA1619, PSA1621 |
| `linkExternalWorkbook`, `embedWorkbook` | `target` (chart); `uri` (for link); `autoUpdate`; `refresh` (bool) | PSA1612; embedding an unresolvable link recovers from caches with warning PS1609 |
| `refreshChartData` | `target` (chart, or `deck` for every chart); `mode` (incremental or full) | PSA1610 |
| `switchRowColumn` | `target` (chart) | PSA1602 when references do not form one rectangle |
| `setChartExOptions` | `target` (chart or series); `binning` {`mode`, `binWidth` (greater than 0), `binCount` (1–1000), `intervalClosed` (left, right), `underflow`, `overflow` (none, auto or a number)}; `quartileMethod`; `showMeanLine`; `showMeanMarkers`; `showInnerPoints`; `showOutliers`; `parentLabelLayout`; `subtotals` (indices); `showConnectorLines`; `regionLabels`; `projection`; `area` | PSA1604, PSA1617, PSA3806 |
| `applyChartSummary` | `target` (chart); `overwrite` (default false); `includeTitle` (bool) | Writes the summary's alt text into the frame's description ([09]) when empty, or always with `overwrite` |

### 12.4 Operation error codes

| Code | Name | Meaning and hint |
|---|---|---|
| PSA1601 | UnknownChartType | The type name is not a `ChartType` value; `found` lists close names |
| PSA1602 | DataShapeInvalid | The data does not fit the type (for example stock without three or four series, bubble without sizes, references not rectangular); the hint names the expected shape |
| PSA1603 | CombinationNotAllowed | A combination rule was violated; `found` names the rule and the conflicting group |
| PSA1604 | IndexOutOfRange | Series, point, group, trendline or legend-entry index out of range; `expected` gives the valid range |
| PSA1605 | DataParseError | CSV or JSON input could not be read; row, column and reason are given |
| PSA1606 | PropertyNotSupportedByKind | The property does not apply to this chart or series kind; the hint lists kinds that support it |
| PSA1607 | AxisNotFound | No axis with that role exists; the hint suggests `setSeriesType` with a secondary axis group |
| PSA1608 | InvalidNumberFormat | The number format code is invalid; the parser error is given |
| PSA1609 | FormulaSyntaxError | The formula or reference text is invalid; the position is given |
| PSA1610 | CircularReference | The edit creates a circular reference; the cycle is given |
| PSA1611 | InvalidCellReference | Unknown sheet or out-of-range cell |
| PSA1612 | ResolverRequired | Linked data needs an `IResourceResolver` that is not configured |
| PSA1613 | LabelPositionNotAllowed | The data-label position is not allowed for the kind; allowed positions are listed |
| PSA1614 | InvalidManualLayout | Non-finite values, or `inner` on an element other than the plot area |
| PSA1615 | PivotChartNotEditable | The chart is bound to a pivot table |
| PSA1616 | WorkbookNotEditable | The workbook is not editable and recovery from caches is disabled |
| PSA1617 | ExtendedFeatureNotSupported | The feature does not apply to extended charts (for example trendlines on treemaps) |
| PSA1618 | TableNotUsableAsData | The table shape is empty or has merged cells in the data area |
| PSA1619 | LimitExceeded | A limit of section 8.3 would be exceeded |
| PSA1620 | UnknownStyleOrPalette | The style number or palette name is unknown |
| PSA1621 | NoWorkbook | The chart has only literals; pass `createWorkbook: true` |

### 12.5 Lint rules

Structural rules run in the core package (FR-CHM-432). Rendering-dependent chart rules (label overlap, readability, contrast) are PSL17xx in [17].

| Rule | Severity | Checks (default threshold) | Suggested operations |
|---|---|---|---|
| PSL1601 | warning | Pie-family chart with negative values or a zero total | `setChartType` `clusteredColumn` |
| PSL1602 | info | Pie or doughnut with more than 7 slices | `setChartType` `clusteredBar` or `barOfPie` |
| PSL1603 | info | 3D preset used where a 2D equivalent exists | `setChartType` with the 2D equivalent |
| PSL1604 | warning | Chart caches stale relative to the workbook | `refreshChartData` |
| PSL1605 | warning | Chart linked to an external workbook | `embedWorkbook` |
| PSL1606 | info | Column or bar chart whose value axis minimum is set above zero (truncated baseline) | `setAxis` `min: "auto"` |
| PSL1607 | warning | Secondary value axis without axis titles on both value axes | `setAxis` `title` on both |
| PSL1608 | info | Legend shown on a single-series chart that is not pie-family | `setLegend` `visible: false` |
| PSL1609 | warning | Chart without a title and without axis titles (the automatic title "Chart Title" of more than one series counts as none) | `setChartTitle` with the summary's subject |
| PSL1610 | warning | Series with no plottable value | `deleteSeries` |
| PSL1611 | info | More than 8 series in one chart (colors hard to tell apart); not reported when every series has the color that an accessible palette gives it | `setChartStyle` with an accessible palette |
| PSL1612 | error | Plotted cells contain error values other than `#N/A` | none (hint names the cells) |
| PSL1613 | info | Stacked chart with negative values | `setChartType` with the clustered equivalent |
| PSL1614 | warning | Workbook formulas use unsupported functions, so displayed values may be stale | none (hint lists the functions) |

Every threshold is configurable through `LintOptions` ([38] §7). Findings carry the chart or series ref, and the measured value in `found`.

## 13. Open questions

1. **Hidden cells.** Resolved by T16.23.01: the indices are compacted (section 6.15).
2. **Error cells in caches.** Resolved by T16.23.01: `#N/A` is kept as text, other errors are written as 0 (section 6.15).
3. **Automatic formatting constants.** The tables of section 6.2 (variations, marker cycle, row treatments) were provisional. Resolved by T16.16.01 for classic charts: section 6.2 has the measured rules. Those of extended charts are open.
4. **Title size scaling.** Does a chart-space text size scale titles proportionally? Resolved by measurement in PowerPoint 16.0 build 20625: yes, chart titles by 1.2 and axis titles by 1, except rich titles whose first paragraph has no `a:defRPr`, which are 18 pt ([17] §6.2.1).
5. **Style parts for new charts.** Write `cs:` parts for new charts by default? Proposed: yes (`WriteStyleParts` true). Decided by API review. For extended charts there is no choice (SR-CHM-092): PowerPoint needs both parts.
6. **DataTable binding.** If trim analysis reports warnings for `System.Data.DataTable`, does the adapter ship in an optional package? Proposed: yes. Decided by API review and E02.
7. **Volatile functions.** Proposed default: not recalculated (`RecalculateVolatileFunctions` false), so output stays deterministic. Decided by API review.
8. **Pie-family combinations.** Allow pie-family groups to combine with other groups through the editing API? Proposed: no (rule R4); files keep them. T16.18.05 implements the default. Decided by API review.
9. **chartEx `mc:Choice@Requires`.** Which prefixes and namespaces go with each layout? Resolved (T16.14.01): those of table 5.2.2. PowerPoint 16.0 build 20625 wrote exactly these for all eight layouts when it saved frames that had no `mc:AlternateContent`. It opens files with other known prefixes too. The decks that it refused before lacked the style parts (SR-CHM-092).
10. **`c:legendEntry@idx` semantics** when `c:idx` and `c:order` differ. Resolved by T16.16.01: it is the position in the order of `c:order`.
11. **Editing Xlsb or legacy BIFF workbooks.** Proposed: recover a new Xlsx from caches and replace the original, with PS1608. Owner decides whether replacing an unreadable workbook is acceptable. Tracked as D-101.
12. **Hierarchical point indices.** How do treemap and sunburst parent-level formats and labels index in `cx:`? Resolved by measurement in PowerPoint 16.0 build 20625: by the number of the node, parents before children (SR-CHM-106).
13. **General format thresholds.** The exact significant digits and exponent switch of the chart "General" rule. Calibrated by E16 and E17.
14. **Grammar extension.** The ref steps of §12.2 (`axis:secondaryCategory`, `legendEntry:`, `trendline:`, `errorBars:`, `plotArea`, `dataTable`, `floor`, `backWall`, `sideWall`, `upBars`, `downBars`, `workbook`, `sheet:`, worksheet `cell:`) need to be added to the [38] grammar. Resolved (lead, 2026-11-07): all of them are in [38](38-ai-agent-interface.md) §4.1 (FR-AIX-210).
15. **Summary languages.** Which alt-text template languages beyond English ship in 1.0? Owner decides. Tracked as D-102.
16. **`NumberFormatter.Format(ChartValue …)` and the layering of `PowerSharp.Spreadsheet`.** `ChartValue` is a chart type (`PowerSharp.Charts`), but IR-CHM-003 says the workbook and formula engine in `PowerSharp.Spreadsheet` must not depend on `PowerSharp.Charts`. Proposed: move the `ChartValue` overload to an extension member in `PowerSharp.Charts` that calls the `double` overload. Decides: E16.
17. Formula nesting and sheet prefixes, found by T16.20.02. §6.11.2 does not define what counts toward the formula nesting limit; the parser counts open parentheses, open calls and pending prefix operators, not binary-operator chains (Excel accepts `A1+...+A300`), so the evaluator must walk long chains without recursion. The tokenizer of T16.20.01 reads `A1:Sheet2!B1` as a three-dimensional prefix `A1:Sheet2!` followed by `B1`, although §6.11.1 says a sheet name that looks like a reference must be quoted; the default stays until E16 settles whether such text is refused.
18. Operators and coercion, found by T16.20.08. FR-CHM-313 gives `#NAME?` for an unresolved reference into another workbook while the §6.12.7 table lists `#REF!` for a missing external-link value; the evaluator uses `#NAME?`. §6.11.3.1 does not say whether number-to-text conversion follows the culture; it always writes `.`. §6.11.7 leaves open whether `.5` and `5.` are numbers (they are), two-digit years (00 to 29 map to 2000s), and limits on hours, minutes and fractions of seconds. An empty top-level result shows as 0, and errors sort after booleans by code; the spec states neither.
19. Defined names and R1C1, found by T16.20.04 and T16.20.06. Relative coordinates in names wrap at the grid edge, as Excel stores up and left offsets; the spec does not say. Only `function` and `xlm` mark macro names, not `vbProcedure`. Reference resolution of a constant or formula name gives `#VALUE!` because a reference value cannot carry a constant, and chart references to a constant name give an error, where §6.11.10 keeps non-reference text verbatim with no cells. SetFormulaR1C1 rejects A1 cell words and `$` but lets whole-row and whole-column A1 text such as `1:3` through.
20. Structural edits, found by T16.20.07. The chapter does not say what happens when an edit would push cells off the grid or split an array formula or data table (refused with InvalidOperationException, as spreadsheet applications do), or whether inserted rows and columns take a neighbour's format (they do not, except inside a column style span). 3D references are not adjusted for an edit on one of their sheets, unqualified references in defined names are not adjusted, structured table references are not rewritten when a table column is deleted, and x14 extension copies of conditional formatting and data validation, hyperlink locations and data-table input cells are not moved on a restructured sheet.
21. Function table, found by T16.21.01. The chapter cites no function numbers, so ids are sequential. It does not say whether a number criterion matches numeric text (it matches numbers only), how ordering operators treat other types, or whether SUMPRODUCT follows §6.11.5's first table or §6.11.8's row (left to T16.21.03). T16.21.06 and T16.22.05 refer to an evaluation context with time and random sources that does not exist yet. A supported function with no implementation yet is reported with PS1610 until the function families land, and wildcard matching is unbounded in pattern and text length.
22. P0 functions, found by T16.21.02. The P0 table allows IF with one argument but does not say what it returns; it returns the coerced test. ROUND always converts through the 15-digit value, even when no digit is dropped, so ROUND(0.1+0.2,20) is 0.3. When CONCAT or CONCATENATE meets both an error and the length limit, whichever comes first in argument order wins. Element-wise lifting of CONCATENATE is left to T16.21.08.
23. Math and statistical functions, found by T16.21.03. LARGE and SMALL follow observed behaviour for non-integer k, but no TR row states it; k is rounded up, while k below 1 stays #NUM!. RAND and RANDBETWEEN draw from FunctionContext.RandomSource, and T16.22.05 must supply a fresh SplitMix64 source per cell evaluation keyed by seed, sheet, row and column. SUMPRODUCT rejects several areas and counts non-numbers as 0, settling the §6.11.5 conflict. QUARTILE truncates quart before its range check, and RANK compares by exact binary64 equality.
24. Date and time functions, found by T16.21.06. FunctionContext now carries a TimeProvider defaulting to the system clock, and T16.22.05 must feed RecalculationOptions.Time into it. Defaults chosen where §6.11.8 and §6.14 are silent: a month rolling into a year before 1900 is allowed when the result is back inside the date system, DATE(1900,0,31) is 0, month and day arguments beyond 10^9 and 10^12 are #NUM!, EDATE and EOMONTH treat serial 0 as day 0 of January 1900 so EOMONTH(1,-1) is 0, an empty WEEKDAY type is 0 and gives #NUM!, and YEAR, MONTH and DAY do not carry a time rounded up to 24:00.
25. Lookup functions, found by T16.21.07. §6.11.8 does not define approximate matching on unsorted data (a binary search over cells of the lookup value's type, nearest same-type cell first left then right, last candidate wins), the empty and error rules (an error lookup value is returned, an empty one looks up 0, a lookup landing on an empty cell returns empty), lookup arrays that are not one row or column (#N/A), unions as tables (#VALUE!), or area_num out of range (#REF!). VLOOKUP and HLOOKUP check the index before searching. Element-wise ROW and COLUMN results belong to T16.21.08.
26. Conditional, text and information functions, found by T16.21.04 and T16.21.05. §6.11.8 does not say what TEXT does with an invalid or empty format, numeric-looking text or Booleans (#VALUE!, empty text, formatted as the number, TRUE or FALSE), how FIND and SEARCH treat an empty within_text, what VALUE gives for an empty cell or a Boolean (0, #VALUE!), or whether a count such as -0.5 is negative for LEFT, RIGHT, MID and REPT (it is). SEARCH wildcards stop after 20,000,000 steps with #VALUE!, a limit the chapter does not list. IFERROR and IFNA return an uncaught reference unchanged.
27. Modern functions and arrays, found by T16.21.08. MaxCells (1,000,000) is below a full column, so whole-column array maths such as SORT(A:A) gives #VALUE!; a separate array limit may be wanted. Nothing sets dynamic-array mode yet: the recalculator must read CellFormulaDetails.IsDynamicArray, and defined names evaluate with legacy rules. Element-wise results take the shape of the array arguments only. Structured-reference errors are chosen: #NAME? for an unknown table, #REF! for unknown columns or missing header or totals rows, #VALUE! for #This Row outside the data. XLOOKUP, XMATCH, SWITCH and UNIQUE comparison rules, TEXTJOIN delimiter cycling, LET name errors and SORT's type order are chosen defaults written in the remarks.
28. Dependency graph, found by T16.22.01. A cell lookup costs O(log n + k') where k' counts rectangles whose interval in one dimension holds the cell, not strictly O(log n + k). Table resizes and spill-range changes have no workbook event; T16.17.01 and T16.22.06 must call UpdateTable and UpdateSpillRange. §6.12.2's range operator with a function operand also adds the bounding rectangle of its references, since A1:INDEX(C:C,5) can cover cells no argument holds. Cell-dependent parts of names (relative or unqualified references) become precedents of each using cell, so an unqualified workbook name can show a cycle as a self-cycle. INDIRECT and OFFSET are flagged but not volatile, per §6.12.1 and §6.11.9.
29. Calculation modes, found by T16.22.02. No evaluator service exists, so first-read evaluation and the edit and refresh hooks do nothing until T16.22.03 registers the workbook calculator. Table resizes have no change event, so T16.17.01 and T16.22.06 must call MarkTableChanged and MarkRangeChanged. §6.12.3 does not cover clearing or adding a sheet or inserting and deleting rows and columns; clearing dirties formulas reading the sheet, adding is treated as a rename, and inserts dirty the sheet's formulas and those reading past the edit point. §6.12.1's Also is read as cumulative. An empty value on a formula cell counts as uncached. Volatility spreads in the recalculator, not the tracker.
30. Recalculation, found by T16.22.03. The cycle policy lives in Recalculator until T16.22.04's CycleReporter takes it. Spilling (T16.22.06) is not done: an anchor whose result size changes gets #SPILL!. RAND and RANDBETWEEN await a random source (T16.22.05), and the load or create TimeProvider cannot be reached from ChartWorkbook. There is no Calculating progress phase, so Resolving is used. The spec does not define how EvaluatedCells and ErrorCells count fixed cycle cells, array ranges and kept volatile cells. Registering the calculator by default means first reads in OnRefresh and OnEdit evaluate uncached formulas.
31. Cycles and volatile functions, found by T16.22.04 and T16.22.05. §6.12.6 does not say whether the worksheet, row and column keys are zero- or one-based; they are zero-based, which fixes every RAND value. The clock is read at most once per recalculation, so every TODAY and NOW of a run agrees; the spec does not state this. The workbook's recalculator has no diagnostics reporter, so PS1610, PS1611 and the report before a cycle throws reach no sink. No presentation code reads or creates chart workbooks yet, so the load and create clocks reach a workbook only when its caller passes them. An incremental run cannot find a cycle whose cells are all clean and cached, as §6.12.4 step 1 implies but FR-CHM-321 does not say.
32. Spills, found by T16.22.06. Every formula entered through SetFormula is now evaluated as a dynamic array, so a range expression spills rather than intersecting; a one-cell result is saved as a plain formula and reloads with legacy semantics. New anchors are written without cm metadata, so other readers see legacy array formulas. Step 6's still changing is read as in the follow-up set or with a range changed in the last pass. Merged ranges are read and moved with structure edits but neither written nor public. Edited spilled cells and blocked anchors are matched by position and forgotten on a structural edit.
33. Evaluation traces, found by T16.22.07. The spec does not settle what a multi-cell range or array step shows, whether a reference reading an error is an error origin, what a cell without a formula gives, or how volatile functions with cached values, data tables and unparsed text appear; the trace shows an empty value with listed cells for ranges, the top-left element for arrays, a Spill or Constant step for plain cells and a CachedValueKept step for the rest. Unsupported functions report no diagnostic during Explain.
34. Chart diagnostics, found by T16.04.01. ChartType and ChartGroupKind are defined here because the combination exception needs them; T16.18.01 and T16.01.03 must reuse these files. ExtendedChartFallback exists only as a comment in §3.19 and is defined with Keep, SnapshotWhenChanged, Snapshot and Placeholder. §8.2 names no code for chart exceptions, so ChartCombinationException carries PSA1603, as other exceptions carry PSA codes.
35. Chart parts, found by T16.04.02. §5.1 does not say whether workbook numbering is per extension; it is, so .xlsx and .xlsm each get an unnumbered name. Legacy workbooks share the oleObject stem with chapter 15's OLE parts, which must reserve their names in the same allocator. The header and footer drawing keeps its name and is never numbered. T16.16.01 confirmed the Strict graphic-data URI; the rId1 to rId3 order could not be observed.
36. Calculation errors, found by T16.22.08. The repository has no fixture workbooks, so the exception audit runs over 15 packages built in code. FR-CHM-273 does not say whether Cell.Explain should report PS1620 for unparsable text; only the recalculator reports it, once per cell.
37. Data edits, found by T16.17.01 to T16.17.07. Undo restores the cells with the chart. Edits that the caller makes in the cells of `GetWorkbook()` are saved, but have no undo entry of their own, and caches follow them only at the next edit of the reference. A new series refers to the categories of its neighbour. `SetValues` moves cells below the data range away instead of overwriting them. Removing the last category clears its cells, because a range cannot be empty. `SetDataRange` takes leading header cells that are empty or have the automatic table name `ColumnN` for category levels. A new bubble series gets sizes of 1. A failed edit of a chart outside of a presentation restores cells, references and caches, but not series that the edit added.
38. PowerPoint comparison of data edits (T16.17.08). The recordings need a computer on which PowerPoint opens the embedded workbook; the one used so far has no program for that, so `Chart.ChartData.Activate` fails. The task stays open until such a computer is available.
39. New charts, found by T16.18.03 to T16.18.07. The gap width 150 of 3D bars and the explosion of 25 percent are team choices, because the values that PowerPoint gives new charts could not be observed (`AddChart2` fails for the same reason). `ChartTypeTraits.MaxSeries` is 1 for pie, 3D pie and of-pie charts, which show only the first series, and `int.MaxValue` where the type sets no limit. A series on the secondary axes needs another group on the primary ones; a request that would leave none is refused with AxesNotCombinable. When the last primary series goes, the secondary groups take over the primary axes.
37. **Value color positions of region maps.** PowerPoint 16.0 build 20625 opens `cx:valueColorPositions` only when each stop is `cx:extremeValue`. It refuses the whole presentation for every tried form of `cx:number` and `cx:percent`: `val` as [MS-ODRAWXML] prints it, the value as text, whole and fractional numbers, 0, 0.5, 50, 90 and 100 percent, a negative number, the stop as minimum, middle or maximum or alone, `count` 2, 3 and absent, with and without projection and region type, and a frame that requires the 2016 namespace. Setting the positions through its object model fails, so no file shows the right form. Default: read and write the printed form. A presentation in which such a position is set does not open in this PowerPoint. To be decided with a file that a newer PowerPoint wrote.
