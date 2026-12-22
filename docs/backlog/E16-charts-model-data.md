# E16 — Charts: model, data, workbook

- Status: todo
- Milestones: M4
- Priority: P0
- Spec: [16-charts-model-data.md](../spec/16-charts-model-data.md)
- Depends on: E06, E07, E08, E09, E10, E11, E21, E36, E38
- Goal: Classic and extended charts load, edit and save losslessly together with their embedded workbooks; a SpreadsheetML subset, a formula engine and an Excel-compatible number-format engine keep chart data, caches and labels consistent; effective chart formatting is resolved for rendering; and agents work with charts through refs, DeckView fields, operations and structural lint.

## Scope

The epic covers the chart model of spec 16 §3 (chart frame and chart space, plot area, the 16 classic chart-group kinds and the extended group, series, dimensions, caches and literals, categories, data points, axes, titles, legend, manual layouts, data labels, decorations, formatting and text wrappers, style and color style parts, extended-chart settings and user shapes); the PPTX mapping of every `c:`, `cx:`, `cs:` and `cdr:` element and attribute in scope with the c14, c15, c16, c16r2 and c16r3 extensions, the chartEx alternate content and its fallback, preservation, cloning, verbatim copy and deterministic output; the effective formatting chain, automatic colors and chart text defaults, together with the PowerPoint observation corpus that pins behaviour no standard publishes; the chart data API, chart creation for the 81 presets, chart-type traits and combination rules; the `PowerSharp.Spreadsheet` subsystem (workbook package reader and writer, formula parser, function library, recalculation, cache refresh, workbook recovery, external links, number-format engine and date systems), which chapter 31 reuses; the chart AI surface (refs, DeckView fields, operations, lint); the enhancements (accessible summaries, chart type recommendation, data binding and chart specifications); and limits, security, fuzzing, benchmarks and documentation.

Chart layout, rendering, the computed layout and snapshot pictures are E17, which implements `IChartSnapshotService`; chart animation is E20; PPT and ODP charts are E22 and E23; Excel import is E31, which reuses `PowerSharp.Spreadsheet`. Pivot-table semantics, editing of Xlsb and legacy BIFF workbooks (they are recovered from caches instead), geocoding and any network access are out of scope. Cross-cutting features such as template data binding, deck diff and merge and SARIF lint output belong to chapter 40.

Verification tasks that the chapter cites for provisional facts: T16.16.01 (PowerPoint observation corpus for spec 16 §5 and §6), T16.11.01 ([MS-ODRAWXML] extension URIs and `cs:` and `cx:` names), T16.14.01 (chartEx `mc:Choice@Requires` prefixes, open question 9), T16.20.05 ([MS-XLSX] future-function prefixes), T16.23.01 (caches for hidden cells, blanks and errors, open questions 1 and 2), T16.24.02 (General thresholds, open question 13) and T16.16.06 (automatic formatting constants, open question 3).

## Exit criteria

1. TR-CHM-001 to TR-CHM-006 pass on the M4 corpus, and every preset, extended layout and operation fixture opens in PowerPoint without repair.
2. The workbook writer and formula engine pass TR-CHM-011 to TR-CHM-014, and the supported and unsupported function lists of spec 16 §6.11 are published.
3. `docs/notes/chart-observations.md` records an observation with a fixture for every provisional statement in spec 16 §5 and §6 (TR-CHM-007).
4. Every operation of spec 16 §12.3 and every lint rule of §12.5 is implemented with its tests, and the DeckView chart snapshots are green (TR-CHM-019 to TR-CHM-021).
5. `spec coverage` lists no uncovered type of chapter 16, and every P0 requirement of the chapter is done.
6. The benchmarks of spec 16 §9 run in the performance suite within their M4 budgets, and the chart and workbook fuzz targets run clean for the nightly time box (TR-CHM-018, TR-CHM-023).

## Stories

### S16.01 — Chart model core

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S07.01, S01.04, S01.06, S09.01, S10.01, S10.02, S10.03, S10.04, S11.01, S04.01
- Spec: FR-CHM-001..010, FR-CHM-020..032, FR-CHM-040..049, FR-CHM-060..068, FR-CHM-080..085, FR-CHM-090..095, FR-CHM-100..112, FR-CHM-120..128, FR-CHM-140..150, FR-CHM-160..166, FR-CHM-180..185, FR-CHM-190..196, IR-CHM-001, IR-CHM-002, IR-CHM-008
- Story: As a document-generation developer, I want a typed model of the chart space, plot area, chart groups, series, values, categories, points, axes, titles, legend, labels and decorations, so that I can read and change any chart element without touching XML.
- Acceptance criteria:
  1. Every model type of spec 16 §3.3 to §3.12 exists as a sealed class or record, chart elements derive from `ChartElement`, and collections are `IReadOnlyList<T>` with explicit mutation methods (IR-CHM-001).
  2. Setters reject out-of-range values with `ArgumentOutOfRangeException` and properties the group kind does not support with `InvalidOperationException` naming the kind.
  3. Absent and declared values stay distinguishable everywhere and the model never invents formatting (spec 16 §3.21, invariant 5).
  4. The public API is recorded in `PublicAPI.Unshipped.txt` and passes the API analyzers: no `System.Drawing`, `Length` and `Angle` for geometry, `int` percent for schema percentages.

#### T16.01.01 — Chart element base, chart frame and chart space

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: FR-CHM-001, FR-CHM-003, FR-CHM-004, FR-CHM-005, FR-CHM-006, FR-CHM-007, FR-CHM-009, IR-CHM-001
- Files: src/PowerSharp/Charts/Model/ChartElement.cs, src/PowerSharp/Charts/Model/ChartFrame.cs, src/PowerSharp/Charts/Model/Chart.cs, src/PowerSharp/Charts/Model/ChartStyle.cs, src/PowerSharp/Charts/Model/ChartProtection.cs, src/PowerSharp/Charts/Model/ChartEnums.cs
- Done when: `ChartElement` derives from the S01.04 `ModelNode` and exposes `Chart` and `Ref`; `ChartFrame` is a graphic-frame shape kind of S09.01 hosting exactly one `Chart` whose `Kind` is Classic or Extended; `Chart` exposes the chart-space options of spec 16 §3.3 with the reader defaults of table 5.14.1 (`RoundedCorners` true, `PlotVisibleOnly` true, `DisplayBlanksAs` Gap, `Style` 2); `EditingLanguage` keeps any token verbatim and validates BCP 47 syntax only in its setter; `ChartStyle` accepts 1 to 48 and maps `c14:style` 101 to 148, keeping an out-of-range number verbatim with effective style 2; `ColorMapOverride` and `ThemeOverride` use the S08 types; protection flags are held and never enforced; pivot content and print settings are held as S01.05 payloads with `IsPivotChart` set; every mutation increments `Presentation.Version` once.
- Tests: tests/PowerSharp.Tests/Charts/Model/ChartSpaceModelTests.cs covers the defaults, the style ranges and out-of-range fallback, BCP 47 validation on set only, protection flags, the pivot flag and one version increment per mutation.

#### T16.01.02 — Element and text format wrappers

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.01.01
- Spec: FR-CHM-190, FR-CHM-191, FR-CHM-192, FR-CHM-193, IR-CHM-002, IR-CHM-008
- Files: src/PowerSharp/Charts/Model/ChartElementFormat.cs, src/PowerSharp/Charts/Model/ChartTextFormat.cs
- Done when: `ChartElementFormat` wraps the S10 `Fill`, `LineFormat`, `EffectList`, `Scene3D` and `Shape3D` types with `IsDeclared` and distinguishes an absent part (automatic) from a declared `a:noFill`; `ChartTextFormat` exposes the S11.01 `TextBodyProperties`, `ParagraphProperties` and `RunProperties` of `a:bodyPr`, the first paragraph's `a:pPr` and its `a:defRPr`, keeps `a:lstStyle` as a payload, and `CopyFrom` and `CopyTo` move the first paragraph's properties and the default run properties between a chart text format and a `TextBody`; no chart or spreadsheet public member exposes `System.Drawing` types.
- Tests: tests/PowerSharp.Tests/Charts/Model/ChartFormatTests.cs asserts absent versus declared no fill, `IsDeclared` after the last part is cleared, and `CopyFrom` and `CopyTo` on a two-paragraph body moving only the first paragraph's properties.

#### T16.01.03 — Plot area, chart groups and kind capability table

- Status: in-progress (claude, 2026-12-22)
- Estimate: L
- Depends on: T16.01.02
- Spec: FR-CHM-020, FR-CHM-021, FR-CHM-022, FR-CHM-023, FR-CHM-024, FR-CHM-025, FR-CHM-026, FR-CHM-027, FR-CHM-028, FR-CHM-029, FR-CHM-030, FR-CHM-031
- Files: src/PowerSharp/Charts/Model/PlotArea.cs, src/PowerSharp/Charts/Model/ChartGroup.cs, src/PowerSharp/Charts/Model/ChartGroups.cs, src/PowerSharp/Charts/Model/ChartGroupDescriptor.cs, src/PowerSharp/Charts/Model/ChartKindCapabilities.cs
- Done when: `PlotArea` exposes `Layout`, `Format`, `Groups`, `Axes`, `GetAxis(AxisRole)`, `DataTable` and `SurfaceFormat`; the abstract `ChartGroup` and its sealed subclasses cover the 16 classic group elements and `ExtendedChartGroup` (with `Layout`) with the members, defaults and ranges of spec 16 §3.4, setters throwing `ArgumentOutOfRangeException` outside 0–500, −100–100, 1–90, 0–360, 5–200 and 0–300; `VaryColors` is tri-state; groups reference 0, 2 or 3 axes by kind and `AxisGroup` is derived by FR-CHM-029; stock groups accept any series count; `Descriptor` names kind, grouping, direction and shape; the internal `ChartKindCapabilities` table records per group kind and grouping the supported series features (markers, smoothing, invert if negative, explosion, shape, bubble 3D, picture options, trendlines, X and Y error bars, data table, secondary axis) and the allowed label positions of spec 16 §6.4 rule 4, and is the single source that `ChartTypeTraits` exposes in T16.18.01.
- Tests: tests/PowerSharp.Tests/Charts/Model/ChartGroupModelTests.cs covers each subclass's defaults and range checks, tri-state `VaryColors`, axis counts per kind, primary and secondary derivation for two axis pairs, and a table-driven check of `ChartKindCapabilities` against spec 16 §6.4.

#### T16.01.04 — Series, dimensions and values

- Status: in-progress (claude, 2026-12-22)
- Estimate: L
- Depends on: T16.01.03
- Spec: FR-CHM-002, FR-CHM-040, FR-CHM-042, FR-CHM-043, FR-CHM-044, FR-CHM-045, FR-CHM-049, FR-CHM-060, FR-CHM-061, FR-CHM-064, FR-CHM-067, FR-CHM-068
- Files: src/PowerSharp/Charts/Model/ChartSeries.cs, src/PowerSharp/Charts/Model/ChartValues.cs, src/PowerSharp/Charts/Model/ChartValue.cs, src/PowerSharp/Charts/Model/ChartText.cs, src/PowerSharp/Charts/Model/NumericValueStore.cs
- Done when: `ChartSeries` exposes `Index`, `Order`, `Name`, `Group`, the dimensions of spec 16 §3.5 and `PointCount`; kind-specific setters (`Smooth`, `InvertIfNegative`, `InvertedFillColor`, `Explosion`, `Shape`, `Bubble3D`, `PictureOptions`, `GetOrCreateMarker`) consult `ChartKindCapabilities` and throw `InvalidOperationException` naming the group kind; `Chart.Series` orders by `Order`, then group file order, then series file order, and excludes filtered series; an unnamed series' effective name is "Series N" with N = `Index` + 1; `UniqueId` keeps the file value (generation for new series is decided in T16.11.07); `ChartValues` holds exactly one source (reference, number literals, string literals or none) with the formula verbatim, `FormatCode`, sparse points read as Blank when missing, `LevelCount` and `IsCacheStale`; numeric points live in a contiguous `double` array with a presence bitmap and enumerate through a struct enumerator that allocates nothing per value; removing a series removes its point formats, labels, trendlines and error bars.
- Tests: tests/PowerSharp.Tests/Charts/Model/ChartSeriesModelTests.cs covers plot order with ties, filtered exclusion, kind-specific setter exceptions and default names; tests/PowerSharp.Tests/Charts/Model/ChartValuesTests.cs covers the single-source invariant, sparse reads, error values kept with their token and a zero-allocation enumeration measured with `GC.GetAllocatedBytesForCurrentThread`.

#### T16.01.05 — Categories, chart data shell and data points

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.01.04
- Spec: FR-CHM-080, FR-CHM-081, FR-CHM-090, FR-CHM-091, FR-CHM-092, FR-CHM-093, FR-CHM-094
- Files: src/PowerSharp/Charts/Model/ChartCategories.cs, src/PowerSharp/Charts/Data/ChartData.cs, src/PowerSharp/Charts/Model/ChartDataPoint.cs, src/PowerSharp/Charts/Model/DataPointFormat.cs, src/PowerSharp/Charts/Model/HierarchyLevelFormat.cs
- Done when: `ChartCategories` exposes `Count`, `LevelCount`, indexed `ChartCategory` values with group labels and `GetGroups(level)` spans computed from sparse group labels, level 0 being the leaf level; `ChartData` holds `SourceKind`, `WorkbookFormat`, `ExternalWorkbook`, `AutoUpdate`, `HasWorkbook` and `PlotBy`, and `Categories` and `SecondaryCategories` select the first plotted series with categories on each axis group; `ChartSeries.Points` yields one view per index from 0 to `PointCount` − 1, created on demand and not stored; `DataPointFormat` holds sparse nullable overrides and is removed when its last declared property is cleared (invariant 4); `IsSubtotal` is settable only on waterfall series, otherwise `InvalidOperationException`; `HierarchyLevelFormat` exposes ancestor formats and labels of treemap and sunburst points.
- Tests: tests/PowerSharp.Tests/Charts/Model/ChartCategoryModelTests.cs covers three-level group spans with sparse labels and primary and secondary category selection; tests/PowerSharp.Tests/Charts/Model/ChartDataPointModelTests.cs covers point views, override removal after the last property is cleared and the waterfall-only subtotal rule.

#### T16.01.06 — Axes

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.01.03
- Spec: FR-CHM-100, FR-CHM-102, FR-CHM-103, FR-CHM-104, FR-CHM-105, FR-CHM-106, FR-CHM-107, FR-CHM-108, FR-CHM-109, FR-CHM-110, FR-CHM-112
- Files: src/PowerSharp/Charts/Model/ChartAxis.cs, src/PowerSharp/Charts/Model/AxisScaling.cs, src/PowerSharp/Charts/Model/DisplayUnits.cs, src/PowerSharp/Charts/Model/AxisEnums.cs
- Done when: `ChartAxis` exposes `Id`, `Kind`, `Role`, `CrossAxis` and every member of spec 16 §3.8, null meaning automatic for bounds, units and skips; `AxisScaling` rejects `LogBase` outside 2–1000 and a `Minimum` not below `Maximum`; setting `CrossesAt` sets `Crosses` to Value and setting any other `Crosses` clears `CrossesAt`; units must be greater than zero, `LabelOffset` is 0–1000 and skips are at least 1; `TickLabelRotation` is an `Angle` from −90° to 90°; `SetCategoryKind` switches Category and Date while keeping the members only one kind uses for a later switch back; `SetGridlines` creates or removes `ChartLines` whose format is absent, so they take the automatic style format; `DisplayUnits` covers built-in units, custom divisors greater than zero and an optional label; the extended-axis members `IsHidden` and `CategoryGapWidth` are valid only on extended charts.
- Tests: tests/PowerSharp.Tests/Charts/Model/ChartAxisModelTests.cs covers each validation, crossing exclusivity, the kind switch keeping and restoring members, gridline creation, display-unit validation and the extended-only members.

#### T16.01.07 — Titles, legend, manual layout and data labels

- Status: in-progress (claude, 2026-12-22)
- Estimate: L
- Depends on: T16.01.04
- Spec: FR-CHM-120, FR-CHM-121, FR-CHM-122, FR-CHM-123, FR-CHM-124, FR-CHM-125, FR-CHM-126, FR-CHM-127, FR-CHM-128, FR-CHM-140, FR-CHM-141, FR-CHM-142, FR-CHM-143, FR-CHM-144, FR-CHM-145, FR-CHM-146, FR-CHM-147
- Files: src/PowerSharp/Charts/Model/ChartTitle.cs, src/PowerSharp/Charts/Model/Legend.cs, src/PowerSharp/Charts/Model/LegendEntryEnumerator.cs, src/PowerSharp/Charts/Model/ManualLayout.cs, src/PowerSharp/Charts/Model/DataLabelSettings.cs, src/PowerSharp/Charts/Model/DataLabel.cs
- Done when: `ChartTitle` holds rich text, a reference or automatic text, and `GetEffectiveText` applies spec 16 §6.7 (with no `c:title`, one plotted series and `AutoTitleDeleted` false the series name shows; a title without text shows the series name for one series and "Chart Title" otherwise); `RemoveTitle` sets `AutoTitleDeleted`; `Legend` exposes position (default Right), overlay, layout, formats and entry overrides with `GetOrCreateEntry`, `HideEntry` and `ShowEntry`, and the internal `LegendEntryEnumerator` lists the entry sources of §6.6 (points, series, trendlines, surface bands, waterfall categories, top-level branches) with their indices so overrides can be re-indexed; `ManualLayout` supports Edge and Factor modes, rejects `Inner` outside the plot area with `ArgumentException` and is removed by a reset; `DataLabelSettings` and `DataLabel` expose the nullable flags, separator, position, number format, formats, leader lines, value-from-cells range, callout shape and per-point labels with the `IsDeleted` semantics of FR-CHM-142, and position setters reject positions outside `ChartKindCapabilities` with `ArgumentException`.
- Tests: tests/PowerSharp.Tests/Charts/Model/ChartTitleLegendTests.cs covers the automatic-title cases, entry enumeration for pie, varied single-series, multi-series-with-trendlines and waterfall charts, and the `Inner` rejection; tests/PowerSharp.Tests/Charts/Model/DataLabelModelTests.cs covers null versus declared flags, a deleted series level with an undeleted point label and rejected positions per kind.

#### T16.01.08 — Decorations: trendlines, error bars, bars, lines, markers, 3D view, surfaces and data table

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.01.04
- Spec: FR-CHM-160, FR-CHM-161, FR-CHM-162, FR-CHM-163, FR-CHM-164, FR-CHM-165, FR-CHM-166, FR-CHM-180, FR-CHM-181, FR-CHM-182, FR-CHM-183, FR-CHM-184, FR-CHM-185
- Files: src/PowerSharp/Charts/Model/Trendline.cs, src/PowerSharp/Charts/Model/ErrorBars.cs, src/PowerSharp/Charts/Model/UpDownBars.cs, src/PowerSharp/Charts/Model/ChartLines.cs, src/PowerSharp/Charts/Model/Marker.cs, src/PowerSharp/Charts/Model/View3D.cs, src/PowerSharp/Charts/Model/ChartSurface.cs, src/PowerSharp/Charts/Model/ChartDataTable.cs
- Done when: `Trendline` validates order 2–6, period 2–255 and non-negative forward and backward, and several trendlines are accepted only on series whose kind allows them; `ErrorBars` allow one X and one Y element on scatter and bubble series and one value-direction element elsewhere, reject negative amounts for Fixed, Percentage, StandardDeviation and StandardError, keep a moving-average period larger than the point count, and hold custom plus and minus dimensions read per point through `ChartDataPoint.ErrorPlus` and `ErrorMinus`; `UpDownBars` (gap 0–500, default 150) and drop, high-low and series lines exist only where the schema allows them and can be removed; `Marker` covers the 12 symbols and sizes 2–72, and a 2D line series without its own marker takes the group `ShowMarkers` default; `View3D` validates rotation X −90–90, rotation Y 0–360, height 5–500 or null, depth 20–2000 and perspective 0–240; walls and floor carry thickness, format and picture options and are kept on 2D charts; `ShowDataTable` throws `InvalidOperationException` for kinds without data-table support; `PictureOptions.StackUnit` must be greater than zero.
- Tests: tests/PowerSharp.Tests/Charts/Model/ChartDecorationModelTests.cs covers each range check, error-bar direction rules per kind, the kept moving-average period, marker default inheritance and the data-table rejection on a pie chart.

### S16.02 — Chart PPTX mapping

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.04, S16.05, S16.06, S16.07, S16.08, S16.09, S16.10, S16.11, S16.12, S16.13, S16.14, S16.15, S36.03, S36.05
- Spec: TR-CHM-001..006, FR-CHM-410..415, SR-CHM-130..137
- Story: As the project owner, I want every `c:` element and attribute, the c14, c15 and c16 extensions, the chartEx `cx:` parts, user shapes and external data mapped, validated and preserved, so that charts survive PowerSharp byte for byte where untouched and validly where edited.
- Acceptance criteria:
  1. Every chart in the corpus round-trips through the S36.03 harness with no semantic XML difference (TR-CHM-001).
  2. Every chart-family part PowerSharp writes validates against the ECMA-376 and [MS-ODRAWXML] schemas, and changed charts open in PowerPoint without repair (TR-CHM-002, TR-CHM-003).
  3. Every row of the spec 16 §5 mapping tables has at least one read test and one write test (TR-CHM-004).
  4. Injected unknown content is re-emitted byte-identically, and create and edit scenarios saved twice are byte-identical (TR-CHM-005, TR-CHM-006).

#### T16.02.01 — Chart round-trip corpus and suite

- Status: todo
- Estimate: M
- Depends on: S36.02
- Spec: TR-CHM-001, FR-CHM-410, FR-CHM-412, FR-CHM-413
- Files: corpus/charts/manifest.json, tests/PowerSharp.Conformance/Charts/ChartRoundTripTests.cs
- Done when: The manifest lists at least 400 charts covering every preset of spec 16 §6.4, every extended layout, every extension row of table 5.9, external links, user shapes, Strict files and files from producers other than PowerPoint, each tagged by feature; the suite loads and saves each file through the S36.03 harness and reports no semantic XML difference in the slide, chart, chartEx, style, drawing and workbook parts, and unchanged bytes for untouched workbooks.
- Tests: The suite itself, plus a negative fixture with an injected `c:gapWidth` change that the harness must flag.

#### T16.02.02 — Schema validation of written chart parts

- Status: todo
- Estimate: M
- Depends on: T16.02.01, T16.18.04
- Spec: TR-CHM-002, SR-CHM-131, SR-CHM-132
- Files: tests/PowerSharp.Conformance/Charts/ChartSchemaTests.cs, tests/PowerSharp.Conformance/Schemas/chart-extensions/README.md
- Done when: Every chart, chartEx, chart style, color style, chart drawing and theme-override part written by the round-trip, creation and editing suites validates through the S36.05 harness against the ECMA-376-1:2016 chart and chart-drawing schemas and against schemas transcribed from the latest [MS-ODRAWXML] for `c14`, `c15`, `c16`, `c16r2`, `c16r3`, `cs` and `cx`, with the revision recorded; failures name the part and the XPath.
- Tests: The suite over corpus outputs and the presets created by T16.18.04, with one deliberately invalid part (`c:overlap` inside `c:bar3DChart`) proving detection.

#### T16.02.03 — PowerPoint-open check for chart output

- Status: todo
- Estimate: M
- Depends on: T16.02.02, T16.18.04
- Spec: TR-CHM-003, FR-CHM-236
- Files: tests/PowerSharp.Conformance/Charts/ChartPowerPointOpenTests.cs, tests/PowerSharp.Conformance/Charts/Generated/README.md
- Done when: A nightly job sends every round-trip output with a changed chart, one generated file per `AddChart` preset and extended layout, and the edited fixtures of the mapping suites to the PowerPoint open check on the chapter 36 reference runner; it fails on a repair prompt or load error, attaches the file, and records the results per release.
- Tests: The nightly job; a deliberately broken file (a `c:dLblPos` of `outEnd` in a line chart) proves that repairs are detected.

#### T16.02.04 — Element-coverage audit

- Status: todo
- Estimate: S
- Depends on: T16.02.01
- Spec: TR-CHM-004
- Files: tests/PowerSharp.Conformance/Charts/ChartMappingCoverageTests.cs
- Done when: A test parses the element-or-attribute column of every mapping table in spec 16 §5.1 to §5.12 and §5.14, collects the `[MappingRow]` attributes (T16.05.01) on read and write tests, and fails listing each row that lacks at least one read test and one write test.
- Tests: The audit itself, plus a unit test with a synthetic two-row table and one missing write test.

#### T16.02.05 — Unknown-content injection test

- Status: todo
- Estimate: S
- Depends on: T16.02.01
- Spec: TR-CHM-005, FR-CHM-410, FR-CHM-411, SR-CHM-135
- Files: tests/PowerSharp.Conformance/Charts/ChartPreservationTests.cs, tests/PowerSharp.Conformance/Charts/Injection/ChartInjector.cs
- Done when: An injector adds an unknown element, an unknown attribute and an unknown extension (`c:ext`, `cx:ext`, a `cs:extLst` entry and an unknown `cdr:` anchor child) at every anchor kind of every chart-family part of a 20-chart subset; saving without edits re-emits each byte-identically, and saving after an edit of the owning element keeps each at its anchor with the relationship IDs inside remapped.
- Tests: The suite itself; unit tests assert that the injector reaches every anchor kind of S01.05.

#### T16.02.06 — Chart output determinism

- Status: todo
- Estimate: S
- Depends on: T16.02.01, T16.17.04, T16.18.04
- Spec: TR-CHM-006, SR-CHM-137
- Files: tests/PowerSharp.Conformance/Charts/ChartDeterminismTests.cs
- Done when: Create and edit scenarios (every preset, series added and removed, category edits, type changes, extended charts, user shapes) saved twice in one process, in two processes and on two Tier 1 RIDs produce byte-identical chart parts and workbooks, and no output depends on the clock, the host culture or hash randomization.
- Tests: The suite in the nightly determinism job, run with invariant globalization on and off and under two host cultures.

#### T16.02.07 — Strict, shared-part and clone conformance

- Status: todo
- Estimate: S
- Depends on: T16.02.01
- Spec: SR-CHM-007, SR-CHM-008, FR-CHM-414, FR-CHM-415
- Files: tests/PowerSharp.Conformance/Charts/ChartStrictAndSharedPartTests.cs
- Done when: Strict decks with charts round-trip in Strict form; decks where two frames share a chart part, or two charts share a workbook or style part, keep the sharing while unchanged and split into separately named parts once one chart changes; cloning every corpus chart into a new presentation produces valid, independent parts.
- Tests: The suite over the Strict and shared-part subsets of the manifest.

### S16.03 — Chart workbook

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.19, S16.20, S16.21, S16.22, S16.23, S16.24
- Spec: TR-CHM-011..015, FR-CHM-340..348, IR-CHM-004, IR-CHM-005
- Story: As a data-report developer, I want the embedded chart workbook read, recalculated, refreshed and written as Excel would, so that chart data edited in PowerSharp opens cleanly in Excel and PowerPoint and shows the same values.
- Acceptance criteria:
  1. End-to-end scenarios that edit cells, recalculate, refresh caches and save produce workbooks and caches equal to golden files and to PowerPoint's caches for the same edits.
  2. Written workbooks open without repair in Excel and in PowerPoint's chart data editor (TR-CHM-014).
  3. The formula, recalculation and number-format suites pass with at least three cases per supported function and at least 2,000 number-format pairs (TR-CHM-011 to TR-CHM-013).
  4. The supported and unsupported function lists are published and generated from the function table, and `PowerSharp.Spreadsheet` has no dependency on `PowerSharp.Charts` (IR-CHM-003).

#### T16.03.01 — End-to-end edit, recalculate, refresh and save scenarios

- Status: todo
- Estimate: M
- Depends on: T16.06.04, T16.07.05, T16.23.02, T16.23.03
- Spec: FR-CHM-340, FR-CHM-341, FR-CHM-342, TR-CHM-015
- Files: tests/PowerSharp.Conformance/Charts/Workbook/WorkbookScenarioTests.cs, corpus/charts/workbooks/scenarios/manifest.json
- Done when: Scenarios cover direct cell edits with dependent formulas, series and category edits through the data API, hidden rows, blanks, errors, multi-level categories, chartEx dimensions, date categories in both date systems and unsupported functions; each scenario recalculates, refreshes and saves, and its caches equal those PowerPoint wrote after the same edits in the scenario's reference file.
- Tests: The suite, with golden chart and workbook XML per scenario.

#### T16.03.02 — Excel and PowerPoint open checks for written workbooks

- Status: todo
- Estimate: M
- Depends on: T16.03.01, T16.18.04, S36.05
- Spec: TR-CHM-014, FR-CHM-284
- Files: tests/PowerSharp.Conformance/Charts/Workbook/WorkbookOpenTests.cs, tests/PowerSharp.Conformance/Charts/Workbook/Golden/README.md
- Done when: Every workbook written by the creation, scenario and recovery suites validates through the S36.05 harness against the Transitional SpreadsheetML schemas and the [MS-XLSX] extension schemas, matches its golden XML, and on the chapter 36 reference runner opens without repair in Excel and in PowerPoint's chart data editor; failures attach the package.
- Tests: The nightly job; a workbook with a duplicate `x:sheet@sheetId` proves that repairs are detected.

#### T16.03.03 — Formula conformance suite

- Status: todo
- Estimate: L
- Depends on: none
- Spec: TR-CHM-011, FR-CHM-304, FR-CHM-311
- Files: corpus/charts/formulas/manifest.json, corpus/charts/formulas/README.md, tests/PowerSharp.Conformance/Charts/Formulas/FormulaConformanceTests.cs
- Done when: Team-created Excel workbooks hold at least three cases per supported function of spec 16 §6.11.8, error cases included, plus operator precedence, coercion, comparison and criteria cases, with Excel-computed cached values; the suite clears the cached values, recalculates fully and compares every cell (numbers to 15 significant digits, text and errors exactly), listing only the deviations the spec documents.
- Tests: The suite itself in the conformance job.

#### T16.03.04 — Recalculation and number-format suites in the conformance job

- Status: todo
- Estimate: S
- Depends on: T16.03.03
- Spec: TR-CHM-012, TR-CHM-013
- Files: tests/PowerSharp.Conformance/Charts/Formulas/RecalculationConformanceTests.cs, tests/PowerSharp.Conformance/Charts/NumberFormats/NumberFormatConformanceTests.cs
- Done when: The conformance job runs the recalculation scenarios (dependency ordering, incremental updates, both circular-reference settings, volatile functions with a fixed `TimeProvider`, determinism) and the number-format pair files of S16.24, asserting at least 2,000 pairs across sections, conditions, colors, both date systems, elapsed times, fractions, scientific notation and both General modes, and fails when a category falls below its quota.
- Tests: The two suites, plus a quota test over the pair manifest.

#### T16.03.05 — Published supported and unsupported function lists

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-CHM-304..313
- Files: docs/guide/chart-workbook-functions.md, tests/PowerSharp.Tests/Spreadsheet/Functions/FunctionListDocumentTests.cs
- Done when: `docs/guide/chart-workbook-functions.md` lists every supported function with its priority, stored-as name and volatility, and the unsupported functions of spec 16 §6.11.9 with reason and plan; a test regenerates the supported list from the static function table and fails when the document differs or when a function appears both in the table and in the unsupported list.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Functions/FunctionListDocumentTests.cs.

#### T16.03.06 — Spreadsheet API boundary, exceptions and options audit

- Status: todo
- Estimate: S
- Depends on: none
- Spec: IR-CHM-003, IR-CHM-004, IR-CHM-005, FR-CHM-323
- Files: tests/PowerSharp.Architecture.Tests/SpreadsheetBoundaryTests.cs, tests/PowerSharp.Tests/Spreadsheet/StandaloneWorkbookTests.cs
- Done when: An architecture test proves that no type in the `PowerSharp.Spreadsheet` namespace references a `PowerSharp.Charts` type in signatures or IL; a standalone package stream opens as a `ChartWorkbook` without a chart (the chapter 31 workbook-view entry); every `ChartWorkbookException` subclass carries `CellReference` and documents its inventoried counterpart of spec 16 §8.2; `ChartWorkbookOptions` and `ChartSaveOptions` validate on construction.
- Tests: The two test files.

### S16.04 — Chart part plumbing: parts, relationships, graphic frame, chartEx alternate content, cloning

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S21.01, S21.02, S21.03, S06.02, S06.03, S09.02, S01.05
- Spec: SR-CHM-001..008, SR-CHM-010..014, FR-CHM-001, FR-CHM-415
- Story: As a format implementer, I want chart frames, chart-family parts and their relationships resolved, written and cloned in one place, so that chart readers and writers deal only with chart XML.
- Acceptance criteria:
  1. A deck with classic and chartEx frames loads without parsing any chart part until a chart is accessed, and reads no workbook bytes.
  2. A missing, mistyped or malformed chart part degrades to `UnknownGraphicFrame` with PS1601 and the part kept.
  3. ChartEx frames are written in `mc:AlternateContent` with the fallback chosen by `ChartSaveOptions.ExtendedFallback`, using the snapshot service when present and PS1615 when not.
  4. A cloned chart frame owns independent copies of every related part with relationships remapped.

#### T16.04.01 — Chart diagnostic codes, chart exceptions and save options

- Status: done
- Estimate: S
- Depends on: T05.01.01
- Spec: FR-CHM-907, IR-CHM-004, IR-CHM-005
- Files: src/PowerSharp/Charts/ChartDiagnostics.cs, src/PowerSharp/Charts/ChartException.cs, src/PowerSharp/Charts/ChartSaveOptions.cs
- Done when: Codes PS1601 to PS1609, PS1612, PS1613, PS1615 to PS1618 and PS1624 are registered in the T05.01.01 code registry with the names, severities and message templates of spec 16 §8.1 (the spreadsheet codes follow in T16.19.01); `ChartException` and `ChartCombinationException` (with `Rule`, `Requested` and `Conflicting`) derive from `PowerSharpException`; `ChartSaveOptions` on `SaveOptions.Charts` is an immutable sealed record with `ExtendedFallback` (default SnapshotWhenChanged), `RefreshStaleCaches` (default true) and `WriteStyleParts` (default true), validated on construction.
- Tests: tests/PowerSharp.Tests/Charts/ChartDiagnosticsTests.cs asserts each chart code is registered once with its severity; tests/PowerSharp.Tests/Charts/ChartSaveOptionsTests.cs covers defaults, `with` copies and validation.

#### T16.04.02 — Chart part families, content types and part naming

- Status: done
- Estimate: S
- Depends on: T16.04.01
- Spec: SR-CHM-004, SR-CHM-005, SR-CHM-006, SR-CHM-008
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartPartFamilies.cs, src/PowerSharp/Formats/Pptx/Charts/ChartPartNaming.cs, src/PowerSharp/Formats/Pptx/Charts/ChartRelationshipTypes.cs
- Done when: Table 5.1 is one internal table (content type, Transitional and Strict relationship types, name pattern) used by reader and writer; with `PartNaming.Preserve` a new part takes the smallest free number of its family (the unnumbered name first for embedded workbooks), and with `Normalize` families are numbered by first reference; new chart relationships are allocated in the order chart style, color style, theme override, then markup order, so a new chart with style parts and a workbook gets `rId1` to `rId3`; the workbook content type follows `WorkbookFormat`; Strict relationship forms and the Strict `a:graphicData@uri` are read, and written for Strict output.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartPartNamingTests.cs covers numbering with gaps, both naming modes, relationship ID order for a new chart and Strict forms, over packages built in the tests.

#### T16.04.03 — Lazy chart part resolution and related parts

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.04.02, T16.01.01
- Spec: SR-CHM-001, SR-CHM-002, SR-CHM-003, FR-CHM-001
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartPartResolver.cs, src/PowerSharp/Formats/Pptx/Charts/ChartPartSet.cs
- Done when: Chart frames on slides, layouts, masters, notes slides, notes masters and handout masters resolve their chart or chartEx part through the frame relationship and parse it, with its related XML parts, only when `ChartFrame.Chart` is first accessed or a service needs the chart; related parts map by relationship type (chart style, color style, theme override, user shapes, workbook, image, hyperlink, VML drawing), and parts of other types are preserved and remapped on save; a missing target, a wrong content type or malformed XML yields `UnknownGraphicFrame` with `a:graphicData` preserved and PS1601, an existing target being kept as a preserved part; no workbook bytes are read.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartPartResolverTests.cs uses the blob-store counters to assert zero chart and workbook bytes read until access and covers each PS1601 case; fixtures corpus/charts/mapping/parts/{numbering-gaps.pptx, strict-chart.pptx, missing-chart-part.pptx, wrong-content-type.pptx, malformed-chart.pptx, chart-on-master.pptx, chart-in-notes.pptx}.

#### T16.04.04 — Graphic frame and chartEx alternate content read

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.04.03
- Spec: SR-CHM-010, SR-CHM-011, SR-CHM-085
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartFrameReader.cs, src/PowerSharp/Formats/Pptx/Charts/ChartExNamespaces.cs
- Done when: The chart and chartEx `a:graphicData` URIs are registered with the S09.02 graphic-frame dispatch; a classic frame maps to `ChartFrame` with `Kind` Classic and its frame properties through S09.02; a chartEx frame inside `mc:AlternateContent` selects the first `mc:Choice` whose `Requires` prefixes resolve, through the declarations on the `mc:Choice`, to the namespaces of table 5.2.2 or other understood namespaces, keeping the fallback (with its kind recorded) and the other choices as payloads; a chartEx frame without a block is accepted; the chartex namespaces `cx` and `cx1` to `cx8` join the S06.03 understood set; other `a:graphicData` content is preserved.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartFrameReadTests.cs reads each fixture and checks it survives a save; fixtures corpus/charts/mapping/frames/{classic-frame.pptx, chartex-cx1.pptx, chartex-cx2-funnel.pptx, chartex-cx4-regionmap.pptx, chartex-no-block.pptx, chartex-unknown-namespace.pptx}.

#### T16.04.05 — ChartEx alternate content writer and fallback policies

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.04.04, T01.09.03
- Spec: SR-CHM-012, SR-CHM-013
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartFrameWriter.cs, src/PowerSharp/Formats/Pptx/Charts/ChartExFallbackWriter.cs
- Done when: The chart writer is registered as the S21.02 alternate-content writer for chartEx frames and wraps every chartEx frame in `mc:AlternateContent` with one `mc:Choice` (the `Requires` read, or table 5.2.2 for new charts, with the namespaces declared on the choice) and one `mc:Fallback` chosen by `ExtendedFallback`: Keep, SnapshotWhenChanged (re-emit while chart and frame are unchanged, otherwise a new picture), Snapshot or Placeholder; a new picture comes from the `IChartSnapshotService` of `SaveOptions.Layout` (T01.09.03) and is written as a `p:pic` with the frame's `cNvPr`, `a:picLocks noChangeAspect="1"`, offset, extents, `rect` geometry and a new image part; without the service the fallback read is kept, or the placeholder written, with PS1615 once per chart and save.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartExFallbackTests.cs uses a fake snapshot service to cover all four policies with and without the service, changed and unchanged charts, the PS1615 count and identical snapshot requests for identical charts; fixtures corpus/charts/mapping/frames/{chartex-picture-fallback.pptx, chartex-shape-fallback.pptx}.

#### T16.04.06 — Placeholder fallback shape

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Priority: P1
- Depends on: T16.04.05, T16.01.03, T16.01.07
- Spec: SR-CHM-014
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartExPlaceholder.cs, src/PowerSharp/Charts/Resources/ChartExPlaceholderText.cs
- Done when: The placeholder fallback is a `p:sp` with the frame's `cNvPr` ID, name and description, `a:spLocks noTextEdit="1"`, the frame's offset and extents, a `rect` geometry and one paragraph of team-authored, culture-invariant text (the layout's display name followed by " chart" and, when a title shows, ": " and its effective text); the fallback shape and the frame in `mc:Choice` share one `cNvPr@id`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartExPlaceholderTests.cs asserts the XML for each of the eight layouts with and without a title, and the shared ID.

#### T16.04.07 — Shared chart parts and cloning

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.04.03
- Spec: SR-CHM-007, FR-CHM-415
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartPartSharing.cs, src/PowerSharp/Charts/Model/ChartCloner.cs
- Done when: Two frames sharing a chart part, or two charts sharing a workbook, style, color style, drawing or theme-override part, get separate models; the writer keeps a shared part shared while no chart using it changed, writes separately named parts once one changes, and drops parts reached only by removed charts; cloning a frame (slide clone or import into another presentation) deep-copies the chart part or model, the workbook blob (deduplicated by hash), the style parts, theme override, user shapes and images, remaps relationships through the S01.05 payload rewriter and keeps series unique IDs.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartSharingCloneTests.cs covers shared-part preservation, splitting after an edit, orphan removal, a cross-presentation clone with remapped relationships and a single stored workbook blob; fixtures corpus/charts/mapping/parts/{shared-chart-part.pptx, shared-workbook.pptx}.

### S16.05 — Chart XML read: chart space, chart, plot area, chart groups and series

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.01, S16.04
- Spec: SR-CHM-020..023, SR-CHM-025, SR-CHM-030..035, SR-CHM-112, SR-CHM-130, FR-CHM-041, FR-CHM-101, FR-CHM-410, FR-CHM-413
- Story: As a format implementer, I want the structural chart elements read into the model with Office's defaults and deterministic repairs, so that every chart loads and content without a mapper yet is preserved.
- Acceptance criteria:
  1. Every corpus chart loads; children without a mapper are captured at their anchors as preserved payloads.
  2. Absent elements read as the reader-default column of table 5.14.1.
  3. Duplicate series indices, dangling axis references and structural defects are repaired deterministically with PS1603, PS1604 and PS1602.

#### T16.05.01 — Chart part reader skeleton and preservation

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: FR-CHM-410, FR-CHM-413, FR-CHM-905
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartPartReader.cs, src/PowerSharp/Formats/Pptx/Charts/ChartReadContext.cs, src/PowerSharp/Formats/Pptx/Charts/ChartSimpleTypes.cs, src/PowerSharp/Formats/Pptx/Charts/ChartShapePropertiesReader.cs, tests/PowerSharp.Tests/Formats/Pptx/Charts/MappingRowAttribute.cs, tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartModelDump.cs
- Done when: The reader opens chart-family parts with the safe XML settings of [06] (DTDs prohibited, no external entities, depth and size limits), models the selected branch of `mc:AlternateContent` inside chart parts while keeping every branch, dispatches children to registered element mappers by schema position, and captures children without a mapper, unknown elements and unknown attributes as S01.05 payloads at their anchors, so partially mapped charts round-trip; shared helpers read `CT_Boolean` (absent `val` true), integer and percentage unions, `c:spPr` through the S10 mappers and `CT_ChartLines`; diagnostics carry the part name and element path; the `[MappingRow]` test attribute (for the T16.02.04 audit) and a golden model-dump helper exist.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartReaderSkeletonTests.cs covers payload capture for a chart with only unmapped children, DTD rejection, `mc:AlternateContent` selection and diagnostic paths; fixtures corpus/charts/mapping/skeleton/{unmapped-children.pptx, dtd-chart.pptx, mce-in-chart.pptx}.

#### T16.05.02 — Chart space and chart elements read

- Status: todo
- Estimate: M
- Depends on: T16.05.01, T16.16.01
- Spec: SR-CHM-020, SR-CHM-022, SR-CHM-023, SR-CHM-112, SR-CHM-130
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartSpaceReader.cs, src/PowerSharp/Formats/Pptx/Charts/ChartDefaults.cs
- Done when: `c:chartSpace` and `c:chart` children map as tables 5.3.1 and 5.3.2 state: `c:date1904`, `c:lang` verbatim, `c:roundedCorners` absent read as true, `c:clrMapOvr` through S08.02, `c:protection` children absent read as false, `c:spPr` of the chart area, `c:autoTitleDeleted`, `c:plotVisOnly`, `c:dispBlanksAs`, `c:showDLblsOverMax`, and `c:externalData` (`r:id`, `c:autoUpdate` absent false) to `ChartData`; `c:pivotSource`, `c:pivotFmts` and `c:printSettings` are preserved verbatim at their positions with `c:legacyDrawingHF@r:id` recorded for remapping; `ChartDefaults` holds the reader-default column of table 5.14.1 as confirmed by T16.16.01, including the rule that a `CT_Boolean` without `val` reads as false in documents whose `AppVersion` is 12.x.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartSpaceReadTests.cs compares golden model dumps; fixtures corpus/charts/mapping/chartspace/{all-absent.pptx, explicit-all.pptx, rounded-absent.pptx, protection-all.pptx, pivot-chart.pptx, print-settings.pptx, office2007-boolean.pptx, external-data-embedded.pptx}.

#### T16.05.03 — Chart style block read

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.05.02
- Spec: SR-CHM-021, SR-CHM-085
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartStyleBlockReader.cs
- Done when: `Chart.Style` comes from `c14:style@val` − 100 when an understood `mc:Choice` requiring `c14` holds it, otherwise from `c:style@val` alone or in `mc:Fallback`, otherwise 2; a value outside 1–48 (101–148 for `c14:style`) is kept verbatim for re-emission, resolves to 2 and is reported with PS1618; `c14` is in the understood set for chart parts.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartStyleBlockReadTests.cs; fixtures corpus/charts/mapping/chartspace/{style-c14-and-fallback.pptx, style-c-only.pptx, style-absent.pptx, style-out-of-range.pptx, style-c14-mismatch.pptx}.

#### T16.05.04 — Structural repairs of chart parts

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.05.02
- Spec: SR-CHM-025
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartStructureRepair.cs
- Done when: A part without `c:chartSpace/c:chart` is handled as SR-CHM-002 states (PS1601); a `c:chart` without `c:plotArea`, or a plot area without a chart group, loads with an empty `PlotArea`, `Chart.Type` Unknown and PS1602, and is written verbatim while unchanged.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartStructureRepairTests.cs; fixtures corpus/charts/mapping/repairs/{no-chart-element.pptx, no-plot-area.pptx, empty-plot-area.pptx}.

#### T16.05.05 — Plot area, chart groups and axis references read

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.05.02
- Spec: SR-CHM-030, SR-CHM-031, SR-CHM-032, SR-CHM-033, FR-CHM-101
- Files: src/PowerSharp/Formats/Pptx/Charts/PlotAreaReader.cs, src/PowerSharp/Formats/Pptx/Charts/ChartGroupReader.cs, src/PowerSharp/Formats/Pptx/Charts/AxisReferenceResolver.cs
- Done when: `c:plotArea` maps its layout (through S16.09 or preservation), groups and axes in file order; each of the 16 chart-group elements maps to its subclass with the children, defaults and ranges of table 5.4.3, children its schema does not allow being preserved; percentage unions are read in both forms and clamped with PS1602; axis elements become `ChartAxis` nodes with `Id`, `Kind` and the raw `c:crossAx` (other children mapped by S16.08 or preserved); group `c:axId` lists and `c:crossAx` values resolve by ID, and a missing target, a wrong count or wrong kinds are reported with PS1604 and repaired by pairing with the first compatible axis or creating a deleted axis (spec 16 §6.5).
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/PlotAreaReadTests.cs compares golden dumps for one fixture per group element and for each repair; fixtures corpus/charts/mapping/groups/{bar.pptx, bar3d.pptx, line.pptx, line3d.pptx, stock-ohlc.pptx, area.pptx, area3d.pptx, pie.pptx, pie3d.pptx, doughnut.pptx, ofpie.pptx, radar.pptx, scatter.pptx, surface.pptx, surface3d.pptx, bubble.pptx, percent-forms.pptx, dangling-axid.pptx, dangling-crossax.pptx, wrong-axis-kinds.pptx}.

#### T16.05.06 — Series elements read

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.05.05
- Spec: SR-CHM-034, SR-CHM-035, FR-CHM-041
- Files: src/PowerSharp/Formats/Pptx/Charts/SeriesReader.cs, src/PowerSharp/Formats/Pptx/Charts/SeriesIndexRepair.cs
- Done when: Each `c:ser` maps to `ChartSeries` with the children of its series type in the order of table 5.4.4 and the members of table 5.4.5 (`c:idx`, `c:order`, `c:spPr`, `c:invertIfNegative`, `c:explosion`, `c:smooth`, `c:shape`, `c:bubble3D`), names, dimensions, points, labels, trendlines and error bars going to their mappers or to preservation; children the series type does not allow are preserved; series keep their file order within the group; a stock group with fewer than 3 or more than 4 series loads with PS1602; a duplicate index (filtered series included) is replaced by the smallest unused index and a duplicate order by the largest order plus one, in document order, with PS1603.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/SeriesReadTests.cs; fixtures corpus/charts/mapping/series/{bar-series.pptx, line-series.pptx, pie-series.pptx, scatter-series.pptx, bubble-series.pptx, surface-series.pptx, radar-series.pptx, area-series.pptx, duplicate-idx.pptx, duplicate-order.pptx, stock-two-series.pptx}.

### S16.06 — Chart XML write: chart space, chart, plot area, chart groups and series

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.05
- Spec: SR-CHM-020..023, SR-CHM-030..035, SR-CHM-130..137, FR-CHM-411, FR-CHM-414
- Story: As a format implementer, I want the structural chart elements written in schema order with Office's explicit values and deterministic output, so that PowerSharp-written charts open in PowerPoint and reproduce byte for byte.
- Acceptance criteria:
  1. Corpus charts re-saved after a structural edit show no semantic XML difference outside the edited element.
  2. Elements whose absence Office interprets differently from the schema are always written explicitly (SR-CHM-131).
  3. Unchanged chart-family parts are copied byte for byte, and identical models write identical bytes.

#### T16.06.01 — Chart part writer skeleton

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: SR-CHM-132, SR-CHM-133, SR-CHM-135, SR-CHM-137, FR-CHM-411
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartPartWriter.cs, src/PowerSharp/Formats/Pptx/Charts/ChartXmlWriter.cs, src/PowerSharp/Formats/Pptx/Charts/ChartValueFormatter.cs
- Done when: The writer emits children in schema order through registered element writers, re-emits preserved payloads at their anchors with relationship references remapped, keeps unknown extensions after the known ones in their original order, writes `CT_Boolean@val` as 1 or 0, integers without sign or leading zeros and doubles in the shortest round-trip invariant form, never NaN or infinity; root elements declare only the root namespace, then `a`, `r` and `mc` when used; optional elements are written when declared or present on read (as the reader recorded) and attributes follow schema declaration order.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartWriterSkeletonTests.cs covers value formatting (`1.1000000000000001` written as `1.1`), root namespace declarations, payload re-emission at each anchor kind and declared-or-read emission; round-trip fixtures corpus/charts/mapping/skeleton/{unmapped-children.pptx, mce-in-chart.pptx}.

#### T16.06.02 — Chart space and chart writer

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.06.01
- Spec: SR-CHM-020, SR-CHM-021, SR-CHM-022, SR-CHM-023, SR-CHM-112, SR-CHM-131
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartSpaceWriter.cs, src/PowerSharp/Formats/Pptx/Charts/ChartStyleBlockWriter.cs
- Done when: `c:chartSpace` and `c:chart` children are written in the orders of SR-CHM-020 and SR-CHM-023; `c:date1904`, `c:roundedCorners`, `c:autoTitleDeleted`, `c:plotVisOnly` and `c:dispBlanksAs` are always written with their effective values; the style block is always `mc:AlternateContent` with `mc:Choice Requires="c14"` (the namespace declared on the choice) holding `c14:style` = Number + 100 and `mc:Fallback` holding `c:style`, and an out-of-range style read is re-emitted verbatim; all protection children are written; `c:externalData` with `c:autoUpdate` is written whenever the chart has a workbook relationship and never otherwise; pivot and print settings are re-emitted at their positions.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartSpaceRoundTripTests.cs over the T16.05.02 and T16.05.03 fixtures, plus edits (rounded corners toggled, style changed, workbook relationship removed) asserting golden XML of the changed elements.

#### T16.06.03 — Plot area and chart-group writer

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.06.01
- Spec: SR-CHM-030, SR-CHM-031, SR-CHM-032, SR-CHM-033, SR-CHM-131
- Files: src/PowerSharp/Formats/Pptx/Charts/PlotAreaWriter.cs, src/PowerSharp/Formats/Pptx/Charts/ChartGroupWriter.cs
- Done when: Groups are written before axes, each in model order; each group element writes its children in the order of table 5.4.2, `c:varyColors` always where allowed and the 2D line group's `c:marker` always; percentage unions are written in integer form for Transitional and percentage form for Strict output; `c:axId` values follow `ChartGroup.Axes`; children the schema does not allow are re-emitted from preservation, and values clamped on read are written clamped.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/PlotAreaRoundTripTests.cs over the T16.05.05 fixtures, plus a Strict output case and edits of gap width, overlap, hole size and first slice angle asserting golden XML.

#### T16.06.04 — Series writer and index allocation

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.06.03
- Spec: SR-CHM-034, SR-CHM-035, SR-CHM-131, SR-CHM-134
- Files: src/PowerSharp/Formats/Pptx/Charts/SeriesWriter.cs, src/PowerSharp/Formats/Pptx/Charts/ChartIdAllocator.cs
- Done when: Each series writes the children of its type in the order of table 5.4.4 through the registered sub-writers or preservation; `c:idx`, `c:order`, point, label and legend-entry indices and axis IDs are written as the model holds them; `c:smooth` (line and scatter), `c:invertIfNegative` (bar) and `c:bubble3D` (bubble) are always written; `ChartIdAllocator` gives a new series the smallest unused `c:idx` and the largest `c:order` plus one, and a new axis the largest axis ID plus one (1 for the first axis).
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/SeriesRoundTripTests.cs over the T16.05.06 fixtures and the repaired-index fixtures, plus unit tests for the allocator.

#### T16.06.05 — Save integration, dirty tracking and verbatim copy

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.06.04
- Spec: SR-CHM-136, FR-CHM-414, FR-ARC-050
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartPartSaver.cs, src/PowerSharp/Formats/Pptx/Charts/ChartDirtyTracker.cs
- Done when: Chart, chartEx, style, color style, drawing, theme-override and workbook parts are copied byte for byte while they and their relationship targets are unchanged since load; a chart part becomes dirty when any of its nodes, caches (a save-time refresh included) or relationships change, and the hosting part when the frame, its alternate content or its fallback changes; the saver runs inside the S21.02 writer framework and never parses a chart that was not accessed.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartSaveIntegrationTests.cs asserts byte identity for an untouched deck, a dirty chart part after a cache refresh, an untouched workbook after a formatting edit and zero parse calls for charts never accessed.

#### T16.06.06 — Deterministic chart output

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.06.05
- Spec: SR-CHM-137, SR-CHM-133
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartGuidFactory.cs, tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartWriterDeterminismTests.cs
- Done when: Every GUID the writer creates (new field runs, new series unique IDs when T16.11.07 decides they are written) is derived from the part name and the element position, and identical models, options and services produce identical chart-family bytes across repeated saves, host cultures and time zones.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartWriterDeterminismTests.cs saves twenty corpus charts three times under three host cultures and asserts identical bytes, and unit-tests the GUID derivation.

### S16.07 — Data references and caches mapping

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.05
- Spec: SR-CHM-040..047, FR-CHM-060..068
- Story: As a data-report developer, I want series names, categories, values and their caches read and written exactly, so that charts show the same numbers and labels in PowerSharp, PowerPoint and Excel.
- Acceptance criteria:
  1. References keep their formula text and element kind, and caches and literals round-trip with point counts, sparse indices and format codes.
  2. Error tokens, non-numeric cache text and out-of-range or repeated indices are handled with PS1605 and PS1606 as spec 16 §5.5 states.
  3. Every reference is written with its cache, and non-finite numbers never reach the file.

#### T16.07.01 — Series name and text references read

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: none
- Spec: SR-CHM-040, FR-CHM-060
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartTextSourceReader.cs
- Done when: `c:ser/c:tx` maps `c:strRef` to a Reference `ChartText` with formula and cached text, `c:v` to Literal and an absent `c:tx` to None; `c:tx` of titles, display-unit labels, trendline labels and data labels maps `c:strRef` to Reference and hands `c:rich` to the S16.09 text mapper (preserved until it exists), an absent `c:tx` meaning automatic text for those owners.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartTextSourceReadTests.cs; fixtures corpus/charts/mapping/data/{series-name-ref.pptx, series-name-literal.pptx, series-name-none.pptx, title-strref.pptx}.

#### T16.07.02 — Data source choice and formulas read

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.07.01
- Spec: SR-CHM-041, SR-CHM-042, FR-CHM-060
- Files: src/PowerSharp/Formats/Pptx/Charts/DataSourceReader.cs
- Done when: `c:cat`, `c:xVal`, `c:val`, `c:yVal`, `c:bubbleSize` and the error-bar `c:plus` and `c:minus` map to `ChartValues` with `Source` Reference, NumberLiterals, StringLiterals or None; a string choice inside a numeric-only source is preserved, read as blank values and reported with PS1602; `c:f` is kept verbatim (sheet quoting, absolute markers, unions, defined names, external references) and the reference element kind read is recorded for re-emission.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/DataSourceReadTests.cs; fixtures corpus/charts/mapping/data/{numref-values.pptx, numlit-values.pptx, strlit-categories.pptx, multilevel-categories.pptx, union-reference.pptx, defined-name-reference.pptx, external-reference.pptx, strref-in-val.pptx}.

#### T16.07.03 — Number caches and literals read

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.07.02
- Spec: SR-CHM-043, SR-CHM-046, FR-CHM-061, FR-CHM-062, FR-CHM-063, FR-CHM-064
- Files: src/PowerSharp/Formats/Pptx/Charts/NumberCacheReader.cs
- Done when: `c:formatCode`, `c:ptCount` and each `c:pt` (`idx`, optional `formatCode`, `c:v`) map to number values parsed as invariant `xsd:double`; `INF`, `-INF` and `NaN` read as blank; the seven error tokens map to `ChartValueKind.Error` with the token; other non-numeric text is kept for round trip, read as blank and reported with PS1606; a missing `c:ptCount` takes the largest `idx` plus one; an `idx` at or above the count is ignored with PS1605 and dropped on rewrite; a repeated `idx` keeps the first point with PS1605 (spec 16 §8.1; SR-CHM-046 says PS1602 and is reconciled in the chapter in the same change).
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/NumberCacheReadTests.cs; fixtures corpus/charts/mapping/data/{numcache-sparse.pptx, numcache-errors.pptx, numcache-text.pptx, numcache-no-ptcount.pptx, numcache-idx-overflow.pptx, numcache-duplicate-idx.pptx, numcache-point-formats.pptx, numcache-17-digits.pptx}.

#### T16.07.04 — String and multi-level caches read

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.07.02
- Spec: SR-CHM-044, SR-CHM-045, SR-CHM-046, FR-CHM-080
- Files: src/PowerSharp/Formats/Pptx/Charts/StringCacheReader.cs
- Done when: `c:strCache` and `c:strLit` map points to text values with `_xHHHH_` escapes decoded through the [04] codec and every whitespace character kept; `c:multiLvlStrCache` maps the first `c:lvl` to level 0 and later levels outward, with `ptCount` as the leaf count and sparse group labels kept at their read indices; point-count and index rules match T16.07.03.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/StringCacheReadTests.cs; fixtures corpus/charts/mapping/data/{strcache-escapes.pptx, strcache-whitespace.pptx, multilevel-three-levels.pptx, multilevel-sparse-groups.pptx}.

#### T16.07.05 — Data references and caches writer

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.07.03, T16.07.04, T16.06.01
- Spec: SR-CHM-042, SR-CHM-044, SR-CHM-045, SR-CHM-047, FR-CHM-067
- Files: src/PowerSharp/Formats/Pptx/Charts/DataSourceWriter.cs, src/PowerSharp/Formats/Pptx/Charts/CacheWriter.cs
- Done when: Every reference is written with its cache (through a pre-write hook that T16.23.03 wires to the save-time refresh), every cache and literal with `c:ptCount`, points in ascending `idx`, blank points omitted, `c:formatCode` in every numeric cache and literal (`General` when null), a point `formatCode` only where it differs, error values as their token and numbers in the shortest round-trip form; non-finite numbers become blank points; the reference element read is re-emitted, and new or edited references use `c:multiLvlStrRef` for several levels, `c:numRef` for numeric dimensions and `c:strRef` otherwise; text is encoded with the [04] codec.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/DataSourceRoundTripTests.cs over all T16.07.01 to T16.07.04 fixtures, plus edits that turn a literal into a reference and a one-level into a two-level category reference, asserting golden XML.

### S16.08 — Axes mapping

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.05
- Spec: SR-CHM-060..064, FR-CHM-100..112
- Story: As a data-report developer, I want category, value, date and series axes read and written with every scaling, crossing, tick and unit setting, so that axis appearance survives editing.
- Acceptance criteria:
  1. All four axis elements round-trip with the shared and kind-specific children of tables 5.7.1 and 5.7.2.
  2. Invalid scaling and units are kept, ignored for effective values and reported with PS1602; duplicate axis IDs are reported with PS1604.
  3. Switching between category and date axes keeps the kind-specific settings for switching back.

#### T16.08.01 — Shared axis children read

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: SR-CHM-060, FR-CHM-100
- Files: src/PowerSharp/Formats/Pptx/Charts/AxisReader.cs
- Done when: The `EG_AxShared` children of table 5.7.1 map for all four axis elements (`c:delete`, `c:axPos`, gridlines, the title through S16.09, `c:numFmt`, tick marks, `c:tickLblPos`, `c:spPr`, `c:txPr` through S16.09, and the `c:crosses` or `c:crossesAt` choice); `Role` is derived from the referencing groups by spec 16 §6.5, including the X and Y roles of scatter and bubble axes; an ID used by two axes is reported with PS1604 and references resolve to the first.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/AxisReadTests.cs compares golden dumps; fixtures corpus/charts/mapping/axes/{category-axis.pptx, value-axis.pptx, date-axis.pptx, series-axis-3d.pptx, scatter-axes.pptx, secondary-axes.pptx, duplicate-axis-id.pptx, deleted-axis.pptx}.

#### T16.08.02 — Scaling, crossing and display units read

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.08.01
- Spec: SR-CHM-061, SR-CHM-062, SR-CHM-063, FR-CHM-102, FR-CHM-103, FR-CHM-104, FR-CHM-105
- Files: src/PowerSharp/Formats/Pptx/Charts/AxisScalingReader.cs
- Done when: `c:scaling` maps to `AxisScaling` with `c:logBase` outside 2–1000 clamped with PS1602 and a minimum not below the maximum kept, treated as automatic and reported with PS1602; `c:crosses` and `c:crossesAt` map exclusively; `c:crossBetween`, `c:majorUnit` and `c:minorUnit` map, a unit not greater than zero being ignored with PS1602; `c:dispUnits` maps `c:custUnit` or `c:builtInUnit` and `c:dispUnitsLbl` (layout, text and formats through S16.09), `ShowLabel` being true exactly when the label element is present.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/AxisScalingReadTests.cs; fixtures corpus/charts/mapping/axes/{log-scale.pptx, logbase-out-of-range.pptx, min-above-max.pptx, crosses-at.pptx, zero-major-unit.pptx, display-units-builtin.pptx, display-units-custom-label.pptx}.

#### T16.08.03 — Kind-specific axis children and tick-label rotation read

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.08.01, T16.16.01
- Spec: SR-CHM-063, SR-CHM-064, FR-CHM-106, FR-CHM-107, FR-CHM-108
- Files: src/PowerSharp/Formats/Pptx/Charts/AxisKindReader.cs
- Done when: Category, date, series and value axes map the children of table 5.7.2 (`c:auto`, `c:lblAlgn`, `c:lblOffset`, skips, `c:noMultiLvlLbl`, time units, units, `c:crossBetween`, `c:dispUnits`), `c:lblOffset` and skips outside their ranges being clamped with PS1602; `TickLabelRotation` maps from `c:txPr/a:bodyPr@rot` within −90° to 90° (clamped with PS1602), with `-60000000` mapping to null (automatic, as T16.16.01 confirms) and the form read remembered.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/AxisKindReadTests.cs; fixtures corpus/charts/mapping/axes/{label-offset-skips.pptx, date-axis-units.pptx, no-multilevel-labels.pptx, rotation-auto.pptx, rotation-minus45.pptx, rotation-out-of-range.pptx}.

#### T16.08.04 — Axis writer

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.08.02, T16.08.03, T16.06.01
- Spec: SR-CHM-060, SR-CHM-061, SR-CHM-062, SR-CHM-063, SR-CHM-131
- Files: src/PowerSharp/Formats/Pptx/Charts/AxisWriter.cs
- Done when: Axes are written with the shared children in the order of table 5.7.1 followed by the element's kind-specific children; `c:scaling` is always written with `c:orientation`, in the order `c:logBase`, `c:orientation`, `c:max`, `c:min`, `c:extLst`; `c:delete` and `c:auto` are always written; `c:crosses` is written unless `Crosses` is Value; a null rotation is written as read (no `rot`, or `-60000000`) and as `-60000000` for new axes.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/AxisRoundTripTests.cs over the T16.08.01 to T16.08.03 fixtures, plus edits of bounds, units, crossing and rotation asserting golden XML.

#### T16.08.05 — Category and date axis kind switch

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Priority: P1
- Depends on: T16.08.04
- Spec: SR-CHM-064, FR-CHM-107
- Files: src/PowerSharp/Formats/Pptx/Charts/AxisKindSwitch.cs
- Done when: After `SetCategoryKind` the writer emits `c:dateAx` or `c:catAx` with the shared children, `c:auto` and `c:lblOffset`, while children only the other kind allows stay in the model unwritten, so that switching back restores the original XML exactly.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/AxisKindSwitchTests.cs switches a category axis to a date axis and back and asserts XML equal to the original; fixture corpus/charts/mapping/axes/category-with-skips.pptx.

### S16.09 — Titles, legend, manual layout and chart text mapping

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.05, S11.02
- Spec: SR-CHM-070..073, FR-CHM-120..128, FR-CHM-190..196
- Story: As a document-generation developer, I want chart titles, legends, manual layouts and chart text formatting read and written faithfully, so that chart text looks the same after PowerSharp edits.
- Acceptance criteria:
  1. Chart and axis titles, legends with entry overrides and manual layouts on every owner element round-trip.
  2. Every `c:txPr` and `c:rich` written holds `a:bodyPr`, `a:lstStyle` and at least one paragraph.
  3. Legend-entry indices beyond the entry list are kept, ignored and reported with PS1624.

#### T16.09.01 — Chart text read and write

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.06.01
- Spec: SR-CHM-073, FR-CHM-191, FR-CHM-192
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartTextMapper.cs
- Done when: `c:txPr` maps to `ChartTextFormat` (`a:bodyPr` with `rot="-60000000"` meaning automatic, the first paragraph's `a:pPr` and `a:defRPr`; `a:lstStyle`, `a:endParaRPr`, later paragraphs and runs preserved) and `c:rich` to an S11.02 `TextBody` with field runs; the writer emits `a:bodyPr`, `a:lstStyle` and at least one `a:p` in every `c:txPr` and `c:rich` and re-emits preserved paragraph content after the first paragraph's properties; the mapper serves every owner (chart space, axes, titles, legend and legend entries, data labels, data table, trendline and display-unit labels).
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartTextRoundTripTests.cs; fixtures corpus/charts/mapping/text/{txpr-minimal.pptx, txpr-endpararpr.pptx, rich-title-multi-paragraph.pptx, rich-label-fields.pptx, txpr-empty-body.pptx}.

#### T16.09.02 — Titles read and write

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.09.01
- Spec: SR-CHM-070, FR-CHM-120, FR-CHM-122
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartTitleMapper.cs
- Done when: `c:title` maps for the chart title and axis titles (`c:tx` rich or reference, absent meaning automatic; `c:layout`; `c:overlay` absent false; `c:spPr`; `c:txPr`), and the same mapper serves display-unit labels (without overlay) and trendline labels; the writer emits `c:tx`, `c:layout`, `c:overlay` (always), `c:spPr`, `c:txPr` and `c:extLst` in that order.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartTitleRoundTripTests.cs; fixtures corpus/charts/mapping/titles/{title-rich.pptx, title-reference.pptx, title-automatic.pptx, title-deleted.pptx, axis-titles.pptx, title-overlay.pptx}.

#### T16.09.03 — Legend read and write

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.09.01
- Spec: SR-CHM-071, FR-CHM-123, FR-CHM-124
- Files: src/PowerSharp/Formats/Pptx/Charts/LegendMapper.cs
- Done when: `c:legend` maps position (absent Right), entry overrides by entry index with delete or text format, layout, overlay, formats and text; an entry index outside the entry enumeration of T16.01.07 is kept, ignored and reported with PS1624; the writer emits `c:legendPos` (always), the overrides in ascending index, `c:layout`, `c:overlay` (always), `c:spPr`, `c:txPr` and `c:extLst`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/LegendRoundTripTests.cs; fixtures corpus/charts/mapping/legend/{legend-positions.pptx, legend-entry-deleted.pptx, legend-entry-txpr.pptx, legend-entry-out-of-range.pptx, legend-idx-order-differ.pptx}.

#### T16.09.04 — Manual layout read and write

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.09.01
- Spec: SR-CHM-072, FR-CHM-125, FR-CHM-126, FR-CHM-127
- Files: src/PowerSharp/Formats/Pptx/Charts/ManualLayoutMapper.cs
- Done when: `c:layout/c:manualLayout` maps to `ManualLayout` on the plot area, titles, legend, data labels, trendline labels and display-unit labels, `c:layoutTarget` being ignored outside the plot area; an empty `c:layout` maps to null and is re-emitted where read; the writer emits `c:layoutTarget` and the four modes only when read or different from `outer` and `factor`, and coordinates only when not null; resetting a layout removes `c:layout`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ManualLayoutRoundTripTests.cs; fixtures corpus/charts/mapping/layout/{plot-inner-edge.pptx, legend-factor.pptx, empty-layout.pptx, label-layout.pptx, layout-target-on-title.pptx}.

### S16.10 — Data points, data labels and markers mapping

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.05
- Spec: SR-CHM-050..054, FR-CHM-090..095, FR-CHM-140..150, FR-CHM-180, FR-CHM-181
- Story: As a data-report developer, I want point overrides, markers and data labels read and written at every level, so that highlighted points and labelled values survive editing.
- Acceptance criteria:
  1. Point overrides, markers and data labels at group, series and point level round-trip in schema order.
  2. Label positions that the chart type does not allow are kept, ignored, reported with PS1617 and never written.
  3. Rich label text keeps its field runs and their GUIDs, and new fields get deterministic GUIDs.

#### T16.10.01 — Data point overrides read and write

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.06.01
- Spec: SR-CHM-050, FR-CHM-091, FR-CHM-092
- Files: src/PowerSharp/Formats/Pptx/Charts/DataPointMapper.cs
- Done when: `c:dPt` maps to `DataPointFormat` by `c:idx` with the members of table 5.6.1; a `c:dPt` holding only `c:idx` is dropped on read; a repeated index keeps the first element with PS1602; the writer emits overrides in ascending index with children in the order `c:idx`, `c:invertIfNegative`, `c:marker`, `c:bubble3D`, `c:explosion`, `c:spPr`, `c:pictureOptions`, `c:extLst`, and never writes an override without a declared property.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/DataPointRoundTripTests.cs; fixtures corpus/charts/mapping/points/{dpt-fill.pptx, dpt-explosion-pie.pptx, dpt-invert.pptx, dpt-empty.pptx, dpt-duplicate.pptx, dpt-bubble3d.pptx}.

#### T16.10.02 — Markers read and write

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.06.01
- Spec: SR-CHM-051, FR-CHM-180, FR-CHM-181
- Files: src/PowerSharp/Formats/Pptx/Charts/MarkerMapper.cs
- Done when: `c:marker` (`CT_Marker`) maps symbol (absent Auto), size (absent null, clamped to 2–72 with PS1602) and format on series and points, and is never confused with the 2D line group's `c:marker` (`CT_Boolean`); the writer emits `c:symbol`, `c:size`, `c:spPr` and `c:extLst` when declared or read.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/MarkerRoundTripTests.cs; fixtures corpus/charts/mapping/points/{markers-all-symbols.pptx, marker-size-clamp.pptx, picture-marker.pptx, line-group-marker-false.pptx}.

#### T16.10.03 — Data label settings read

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: SR-CHM-052, FR-CHM-140, FR-CHM-141, FR-CHM-142, FR-CHM-144, FR-CHM-145
- Files: src/PowerSharp/Formats/Pptx/Charts/DataLabelReader.cs
- Done when: `c:dLbls` and `c:dLbl` map to `DataLabelSettings` and `DataLabel` as table 5.6.2 states, each shared element to its nullable member and the `c:delete` choice to `IsDeleted`; series-level `c:dLbl` children form `Labels` by index, and `c:dLbl` children of a group-level `c:dLbls` are preserved; `c:separator` keeps its whitespace; pie-family `c:showLeaderLines` and `c:leaderLines` map to the leader-line members.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/DataLabelReadTests.cs compares golden dumps; fixtures corpus/charts/mapping/labels/{group-labels.pptx, series-labels.pptx, point-label-override.pptx, deleted-series-undeleted-point.pptx, separator-newline.pptx, pie-leader-lines.pptx, group-dlbl-children.pptx}.

#### T16.10.04 — Data label writer

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.10.03, T16.06.01
- Spec: SR-CHM-052, SR-CHM-131
- Files: src/PowerSharp/Formats/Pptx/Charts/DataLabelWriter.cs
- Done when: The writer emits `c:dLbl` children first in ascending index, then `c:delete` or the shared elements in the order of SR-CHM-052, always writing the six `c:show…` flags with their effective values in non-deleted elements; a `c:dLbl` writes `c:idx`, `c:layout` and `c:tx` before the shared elements and no leader-line elements.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/DataLabelRoundTripTests.cs over the T16.10.03 fixtures, plus edits that set a separator, delete a point label and add a number format, asserting golden XML.

#### T16.10.05 — Label position validity

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.10.04, T16.16.01
- Spec: SR-CHM-053, FR-CHM-143
- Files: src/PowerSharp/Formats/Pptx/Charts/LabelPositionRules.cs
- Done when: `c:dLblPos` is read for every chart type; a position outside the set `ChartKindCapabilities` allows for the series' kind and grouping is kept as declared, ignored by effective values and reported with PS1617, and the writer omits it; the allowed sets match the observations recorded by T16.16.01.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/LabelPositionTests.cs is table-driven over every kind and position; fixtures corpus/charts/mapping/labels/{line-outend-invalid.pptx, stacked-bar-outsideend-invalid.pptx, pie-bestfit.pptx, area-position-any.pptx}.

#### T16.10.06 — Rich label text and field runs

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Priority: P1
- Depends on: T16.10.04, T16.09.01, T16.16.01
- Spec: SR-CHM-054, FR-CHM-146
- Files: src/PowerSharp/Formats/Pptx/Charts/DataLabelFieldMapper.cs
- Done when: `c:dLbl/c:tx/c:rich` maps to `DataLabel.Text`, its `a:fld` runs of types `VALUE`, `SERIESNAME`, `CATEGORYNAME`, `PERCENTAGE`, `BUBBLESIZE`, `CELLRANGE` and `CELLREF` mapping to `DataLabelField` members (tokens as confirmed by T16.16.01, other tokens kept raw); field `id` GUIDs are preserved and new field runs get GUIDs derived from the part name, series index, point index and field position.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/DataLabelFieldTests.cs; fixtures corpus/charts/mapping/labels/{rich-fields-all.pptx, rich-unknown-field.pptx}.

### S16.11 — Office chart extensions c14, c15, c16, c16r2, c16r3

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.06, S16.10
- Spec: SR-CHM-080..085, SR-CHM-037, FR-CHM-045, FR-CHM-411
- Story: As a format implementer, I want the Office 2010-and-later chart extensions read and written exactly as Office stores them, so that inverted fills, label ranges, leader lines, unique IDs and filtered series survive PowerSharp.
- Acceptance criteria:
  1. Every extension URI and host of table 5.9 is verified against the latest [MS-ODRAWXML] before it is implemented, and the revision is recorded.
  2. Mapped extensions round-trip, and unknown extensions are preserved verbatim in their order.
  3. Extension namespaces are declared on the `c:ext` that uses them, as Office does.

#### T16.11.01 — Verify chart extension URIs, hosts and names

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: SR-CHM-080, SR-CHM-085, FR-GEN-005
- Files: docs/spec/16-charts-model-data.md, docs/standards/README.md, src/PowerSharp/Formats/Pptx/Charts/ChartExtensionUris.cs
- Done when: Every row of spec 16 table 5.9 (URI, host and element names, the rows marked "verify" first), the `cs:` element names of table 5.10.1 (including whether a primary-axis entry exists) and the `cx:` element names, child orders and defaults marked "to be verified in T16.11.01" in §5.11 are checked against the latest [MS-ODRAWXML] and [MS-PPTX]; the chapter is corrected in the same change with the reason; the revisions are recorded in `docs/standards/README.md`; the verified constants live in `ChartExtensionUris`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartExtensionUriTests.cs asserts the constants equal the verified table and that URI comparison ignores case and braces.

#### T16.11.02 — Extension list dispatch and namespaces

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.11.01
- Spec: SR-CHM-080, SR-CHM-085, FR-CHM-411
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartExtensionRegistry.cs
- Done when: Every `c:extLst` is read as an ordered list; a `c:ext` whose host and URI match the registry (compared ignoring case and braces) goes to its mapper and every other is preserved verbatim with the namespace declarations it needs; the writer keeps the order read, writes registry URIs in the spelling of table 5.9, appends new extensions in table order and declares each extension namespace on its `c:ext`; `c15`, `c16` and `cs` join the understood set while `c16r2` and `c16r3` content is reached only through extension lists.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartExtensionRegistryTests.cs; round-trip fixtures corpus/charts/mapping/extensions/{unknown-ext-order.pptx, uri-case-braces.pptx, mixed-known-unknown.pptx}.

#### T16.11.03 — c14 extensions

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Priority: P1
- Depends on: T16.11.02
- Spec: SR-CHM-081, SR-CHM-084
- Files: src/PowerSharp/Formats/Pptx/Charts/Extensions/C14Extensions.cs
- Done when: `c14:invertSolidFillFmt/c14:spPr` on bar and bubble series maps its solid fill color to `InvertedFillColor` with other shape properties preserved, and is written when `InvertIfNegative` is true and the color is set, or when it was read; `c14:pivotOptions` is preserved.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/C14ExtensionTests.cs; fixtures corpus/charts/mapping/extensions/{invert-solid-fill.pptx, pivot-options.pptx}.

#### T16.11.04 — c15 series extensions

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Priority: P1
- Depends on: T16.11.02, T16.07.04
- Spec: SR-CHM-082, FR-CHM-145
- Files: src/PowerSharp/Formats/Pptx/Charts/Extensions/C15SeriesExtensions.cs
- Done when: `c15:datalabelsRange` (`c15:f`, `c15:dlblRangeCache`) maps to `ValueFromCellsRange` with the cache rules of T16.07.04; `c15:filteredSeriesTitle`, `c15:filteredCategoryTitle` and `c15:categoryFilterExceptions` are preserved; `c15:fullRef`, `c15:levelRef` and `c15:formulaRef` are preserved and dropped when the reference that holds them is edited.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/C15SeriesExtensionTests.cs; fixtures corpus/charts/mapping/extensions/{datalabels-range.pptx, filter-exceptions.pptx, full-ref.pptx}.

#### T16.11.05 — c15 data-label extensions

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Priority: P1
- Depends on: T16.11.02
- Spec: SR-CHM-083, FR-CHM-128, FR-CHM-144, FR-CHM-147
- Files: src/PowerSharp/Formats/Pptx/Charts/Extensions/C15LabelExtensions.cs
- Done when: `c15:showDataLabelsRange` maps to `ShowValueFromCells`; `c15:showLeaderLines` and `c15:leaderLines` map to the leader-line members outside the pie family; `c15:spPr/a:prstGeom@prst` maps to `CalloutShape`; `c15:layout` width and height map to the label layout; `c15:dlblFieldTable` entries map to the cell references of `CELLREF` fields; children are written in the verified order, and pie-family leader lines are written as `c:showLeaderLines` and `c:leaderLines` instead.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/C15LabelExtensionTests.cs; fixtures corpus/charts/mapping/extensions/{column-leader-lines.pptx, callout-labels.pptx, label-size.pptx, cellref-field-table.pptx}.

#### T16.11.06 — c15 filtered series

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Priority: P1
- Depends on: T16.11.02
- Spec: SR-CHM-037, FR-CHM-045
- Files: src/PowerSharp/Formats/Pptx/Charts/Extensions/C15FilteredSeries.cs, src/PowerSharp/Charts/Model/ChartSeries.Filtering.cs
- Done when: A `c15:ser` in the filtered-series extension of each group kind maps to a `ChartSeries` with `IsFiltered` true through the series mapping of its kind, is excluded from `Chart.Series`, legends and summaries, and is written back into the same kind of extension at the same position among the group's `c:ext` elements; `ChartSeries.SetFiltered(false)` moves it into the group's plotted series.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/C15FilteredSeriesTests.cs; fixtures corpus/charts/mapping/extensions/{filtered-bar.pptx, filtered-line-and-scatter.pptx}.

#### T16.11.07 — c16, c16r2, c16r3 and presentation-level chart extensions

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Priority: P1
- Depends on: T16.11.02, S21.04
- Spec: SR-CHM-084, FR-CHM-044, SR-DOM-105
- Files: src/PowerSharp/Formats/Pptx/Charts/Extensions/C16Extensions.cs, src/PowerSharp/Formats/Pptx/PresentationChartProperties.cs, docs/spec/16-charts-model-data.md
- Done when: The conflict between FR-CHM-044 (new series get a deterministic GUID) and SR-CHM-084 (unique IDs are never generated for new series) is resolved in the chapter with the reason before implementation; `c16:uniqueId@val` maps to `ChartSeries.UniqueId` and is preserved on points and labels, new series following the resolution; `c16r3:dataDisplayOptions16/c16r3:dispNaAsBlank` maps to `DisplayNotAvailableAsBlank`; `c16:pivotOptions16` and all `c16r2` content are preserved; `p15:chartTrackingRefBased@val` in the presentation properties part maps to `Presentation.ChartPropertiesFollowDataPoint` through the S21.04 reader and writer.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/C16ExtensionTests.cs; fixtures corpus/charts/mapping/extensions/{unique-ids.pptx, disp-na-as-blank.pptx, c16r2-content.pptx, chart-tracking-ref-based.pptx}.

### S16.12 — Trendlines, error bars, up/down bars, lines, 3D view, walls, floor, data table and picture options mapping

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.05
- Spec: SR-CHM-024, SR-CHM-036, SR-CHM-051, SR-CHM-055, SR-CHM-056, FR-CHM-160..166, FR-CHM-182..185
- Story: As a data-report developer, I want chart decorations and 3D settings read and written exactly, so that analytical overlays and 3D presentation survive editing.
- Acceptance criteria:
  1. Trendlines, error bars, up/down bars and chart lines round-trip with the defaults and writer rules of tables 5.6.3 to 5.6.5.
  2. 3D view, walls, floor, data table and picture options round-trip, are never invented for 2D charts, and out-of-range values are clamped with PS1602.
  3. Custom error values round-trip as references or literals.

#### T16.12.01 — Trendlines read and write

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.09.02
- Spec: SR-CHM-055, FR-CHM-160, FR-CHM-161
- Files: src/PowerSharp/Formats/Pptx/Charts/TrendlineMapper.cs
- Done when: `c:trendline` maps in file order as table 5.6.3 states (name, format, type, order and period clamped with PS1602, forward, backward, intercept, display flags, and the label through the title mapper with its number format); the writer emits `c:order` only for polynomial and `c:period` only for moving-average trendlines (or when read), `c:intercept` only when set, and `c:dispRSqr` and `c:dispEq` always.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/TrendlineRoundTripTests.cs; fixtures corpus/charts/mapping/decorations/{trendline-each-type.pptx, trendline-order-clamp.pptx, trendline-label-layout.pptx, two-trendlines.pptx}.

#### T16.12.02 — Error bars read and write

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.07.05
- Spec: SR-CHM-056, FR-CHM-162, FR-CHM-163
- Files: src/PowerSharp/Formats/Pptx/Charts/ErrorBarsMapper.cs
- Done when: `c:errBars` maps direction (absent Y), type, value type, end caps, value and the custom `c:plus` and `c:minus` dimensions through the data-source mapper; a second element in the same direction is preserved with PS1602; the writer emits `c:errDir` for area, scatter and bubble series and whenever it was read, and omits it for bar and line series otherwise.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ErrorBarsRoundTripTests.cs; fixtures corpus/charts/mapping/decorations/{errbars-fixed.pptx, errbars-custom-ref.pptx, errbars-custom-literal.pptx, scatter-xy-errbars.pptx, errbars-duplicate-direction.pptx}.

#### T16.12.03 — Up/down bars and chart lines read and write

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.06.01
- Spec: SR-CHM-056, FR-CHM-164, FR-CHM-165
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartLinesMapper.cs
- Done when: `c:upDownBars` (gap width, up-bar and down-bar formats), `c:dropLines`, `c:hiLowLines`, `c:serLines` (the first mapped, later ones preserved), gridlines and leader lines map as table 5.6.5 states, the element's presence creating the `ChartLines`; they are written only where the owning element's schema allows them.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartLinesRoundTripTests.cs; fixtures corpus/charts/mapping/decorations/{stock-updown-hilo.pptx, line-drop-lines.pptx, stacked-bar-series-lines.pptx, ofpie-series-lines.pptx, repeated-serlines.pptx}.

#### T16.12.04 — 3D view, walls and floor read and write

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.06.01
- Spec: SR-CHM-024, FR-CHM-182, FR-CHM-183
- Files: src/PowerSharp/Formats/Pptx/Charts/View3DMapper.cs
- Done when: `c:view3D` maps with the ranges of table 5.3.3 (percentage forms accepted, values outside clamped with PS1602), and `c:floor`, `c:sideWall` and `c:backWall` map to `ChartSurface` with `c:thickness` read in integer and percentage forms; the writer emits them when read or declared and never invents them for 2D charts.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/View3DRoundTripTests.cs; fixtures corpus/charts/mapping/decorations/{view3d-full.pptx, view3d-out-of-range.pptx, walls-thickness-percent.pptx, walls-on-2d-chart.pptx}.

#### T16.12.05 — Data table read and write

- Status: in-progress (claude, 2026-12-22)
- Estimate: XS
- Depends on: T16.06.01
- Spec: SR-CHM-036, FR-CHM-184
- Files: src/PowerSharp/Formats/Pptx/Charts/DataTableMapper.cs
- Done when: `c:dTable` maps as table 5.4.6 states (absent flags false, a flag element without `val` true, format and text through S16.09) and the writer emits all four flags explicitly.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/DataTableRoundTripTests.cs; fixtures corpus/charts/mapping/decorations/{data-table-all.pptx, data-table-flags-absent.pptx}.

#### T16.12.06 — Picture options read and write

- Status: in-progress (claude, 2026-12-22)
- Estimate: XS
- Depends on: T16.06.01, T16.16.01
- Spec: SR-CHM-051, FR-CHM-185
- Files: src/PowerSharp/Formats/Pptx/Charts/PictureOptionsMapper.cs
- Done when: `c:pictureOptions` maps on series, points, walls and floor with the defaults confirmed by T16.16.01 (apply flags absent true, format absent Stretch, stack unit absent 1), a stack unit not greater than 0 being replaced by 1 with PS1602, and is written in the order `c:applyToFront`, `c:applyToSides`, `c:applyToEnd`, `c:pictureFormat`, `c:pictureStackUnit`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/PictureOptionsRoundTripTests.cs; fixtures corpus/charts/mapping/decorations/{picture-fill-stack.pptx, picture-stack-unit-zero.pptx}.

### S16.13 — Chart style and color style parts, numbered styles and palettes

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S16.04, S08.03
- Spec: SR-CHM-090..092, FR-CHM-200..205
- Story: As a designer, I want chart style and color style parts modeled and numbered styles and palettes applicable, so that charts can be restyled consistently while Office's style parts are kept.
- Acceptance criteria:
  1. `cs:chartStyle` and `cs:colorStyle` parts round-trip and are copied verbatim while unchanged.
  2. Applying style 1 to 48 rewrites explicit formatting deterministically from team-authored definitions, and palettes recolor series and points by spec 16 §6.2.
  3. Accessible palettes keep adjacent series colors at least CIEDE2000 10 apart under three color-vision-deficiency simulations.

#### T16.13.01 — Style and color style part model types

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-CHM-200
- Files: src/PowerSharp/Charts/Styles/ChartStylePart.cs, src/PowerSharp/Charts/Styles/ChartStyleEntry.cs, src/PowerSharp/Charts/Styles/ChartColorStylePart.cs, src/PowerSharp/Charts/Styles/ChartStyleEnums.cs, docs/spec/16-charts-model-data.md
- Done when: `ChartStylePart`, `ChartStyleEntry`, `ChartStyleColor`, `MarkerLayout`, `ChartStyleEntryModifiers`, `ChartColorStylePart`, `ColorStyleMethod` (with an unknown member keeping the raw token) and `ColorVariation` exist as spec 16 §3.13 states with the S08.03 reference types; the `ChartStyleElement` enum is reconciled with table 5.10.1 in the same change (the table maps `cs:legend` to a `LegendEntry` member and names a `PrimaryAxis` member that the enum lacks); `Chart.StylePart` and `Chart.ColorStylePart` expose the parts.
- Tests: tests/PowerSharp.Tests/Charts/Styles/ChartStyleModelTests.cs covers construction, `Get(element)` and an unknown color-style method kept in memory.

#### T16.13.02 — cs:chartStyle read and write

- Status: todo
- Estimate: M
- Depends on: T16.13.01, T16.11.01, T16.05.01, T16.06.01
- Spec: SR-CHM-090
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartStylePartMapper.cs
- Done when: `cs:chartStyle@id` and each entry element of the verified table 5.10.1 map to a `ChartStyleEntry` with the content of table 5.10.2 read in schema order (references with `cs:styleClr` and their `mods`, `cs:lineWidthScale`, `cs:spPr`, `cs:defRPr`, `cs:bodyPr`, `cs:dataPointMarkerLayout@symbol` and `@size`); the writer emits entries in table order and preserved content at its anchors.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartStylePartRoundTripTests.cs; fixtures corpus/charts/mapping/styles/{style-part-201.pptx, style-part-mods.pptx, style-part-marker-layout.pptx}.

#### T16.13.03 — cs:colorStyle read and write

- Status: todo
- Estimate: S
- Depends on: T16.13.01, T16.11.01, T16.05.01, T16.06.01
- Spec: SR-CHM-091
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartColorStylePartMapper.cs
- Done when: `cs:colorStyle@meth` (unknown tokens kept raw), `@id`, the leading DrawingML color elements and each possibly empty `cs:variation` map to the model, and the part is written colors first, then variations, then `cs:extLst`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartColorStylePartRoundTripTests.cs; fixtures corpus/charts/mapping/styles/{colors-cycle.pptx, colors-within-linear.pptx, colors-empty-variation.pptx, colors-unknown-meth.pptx}.

#### T16.13.04 — Style part relationships and verbatim copy

- Status: todo
- Estimate: S
- Depends on: T16.13.02, T16.13.03
- Spec: SR-CHM-092
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartStylePartSaver.cs
- Done when: Style and color style parts are copied verbatim while unchanged; with `WriteStyleParts` false only loaded parts are written; a part that does not parse is kept unparsed with PS1602 and ignored by effective values; the proposed default of open question 5 applies until the API review decides.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartStylePartSaveTests.cs; fixtures corpus/charts/mapping/styles/{style-part-malformed.pptx, chart-without-style-parts.pptx}.

#### T16.13.05 — Numbered style application

- Status: todo
- Estimate: L
- Depends on: T16.13.01, T16.16.03
- Spec: FR-CHM-201, FR-CHM-202
- Files: src/PowerSharp/Charts/Styles/ChartStyleApplier.cs, src/PowerSharp/Charts/Resources/ChartStyles/ChartStyleDefinitions.json, docs/spec/16-charts-model-data.md
- Done when: `Chart.ApplyStyle(number, keepOverrides)` (added to spec 16 §3.3 in the same change) rewrites the explicit formatting of every element from team-authored definitions of styles 1 to 48, derived from the tables of spec 16 §6.2 and not copied from Office, replacing automatic and style-derived formatting deterministically and keeping user overrides when `keepOverrides` is set; style parts are never consulted for the effective values of absent formatting.
- Tests: tests/PowerSharp.Tests/Charts/Styles/ChartStyleApplierTests.cs asserts golden XML for styles 1, 2, 10, 26 and 48 on column, line and pie charts, the keep-overrides behaviour and determinism.

#### T16.13.06 — Palettes and accessible palettes

- Status: todo
- Estimate: M
- Depends on: T16.13.05, S04.03
- Spec: FR-CHM-204, FR-CHM-205
- Files: src/PowerSharp/Charts/Styles/ChartPalettes.cs, src/PowerSharp/Charts/Resources/ChartPalettes.json
- Done when: Colorful and monochromatic palettes are selectable by catalog name and recolor series and points by spec 16 §6.2; team-authored accessible palettes keep adjacent series colors at least CIEDE2000 10 apart under protanopia, deuteranopia and tritanopia simulation computed with the S04.03 color model, and are selectable like any other palette.
- Tests: tests/PowerSharp.Tests/Charts/Styles/ChartPaletteTests.cs recolors a 10-series chart with each palette and asserts pairwise distances under each simulation.

#### T16.13.07 — Style parts for new charts

- Status: todo
- Estimate: S
- Depends on: T16.13.04, T16.18.04
- Spec: FR-CHM-203, SR-CHM-092
- Files: src/PowerSharp/Charts/Styles/DefaultChartStyleParts.cs, src/PowerSharp/Charts/Resources/ChartStyles/DefaultStylePart.xml, src/PowerSharp/Charts/Resources/ChartStyles/DefaultColorStylePart.xml
- Done when: Charts created by `AddChart` carry explicit formatting from the PowerSharp default style and, with `WriteStyleParts` true, team-authored `cs:chartStyle` and `cs:colorStyle` parts declared by the preset, related in the order of SR-CHM-006.
- Tests: tests/PowerSharp.Tests/Charts/Styles/DefaultStylePartTests.cs asserts the parts and relationship IDs of a new column chart with the option on and off.

### S16.14 — Extended charts (chartEx): model and cx: mapping

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.01, S16.04
- Spec: FR-CHM-210..221, SR-CHM-100..107
- Story: As a data-report developer, I want treemap, sunburst, histogram, Pareto, box-and-whisker, waterfall, funnel and region-map charts read, edited and written, so that modern Office charts are not second-class content.
- Acceptance criteria:
  1. Every extended layout in the corpus round-trips with its data blocks, series, layout properties, axes, title, legend, labels and points.
  2. The `mc:Choice@Requires` prefixes per layout are verified (open question 9) and used for new charts.
  3. Unknown layouts are preserved with PS1616, and cached geography is kept byte for byte without network access.
  4. Trendlines, error bars, combinations and secondary axes are rejected on extended charts.

#### T16.14.01 — Verify chartEx Requires prefixes per layout

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: none
- Spec: SR-CHM-011, SR-CHM-012
- Files: docs/spec/16-charts-model-data.md, src/PowerSharp/Formats/Pptx/Charts/ChartExNamespaces.cs, corpus/charts/observations/chartex-requires/README.md
- Done when: The prefix and namespace that `mc:Choice@Requires` needs for each series layout are verified against the latest [MS-ODRAWXML] and against PowerPoint-saved files of every layout; table 5.2.2 and open question 9 are updated with the result and the revision; `ChartExNamespaces`, used by T16.04.04 and T16.04.05, is corrected where needed.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartExRequiresTests.cs asserts that the prefixes PowerSharp writes for each layout equal those in the PowerPoint fixtures.

#### T16.14.02 — Extended series settings model

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: FR-CHM-213, FR-CHM-214, FR-CHM-215, FR-CHM-216, FR-CHM-217, FR-CHM-218
- Files: src/PowerSharp/Charts/Extended/ExtendedSeriesSettings.cs, src/PowerSharp/Charts/Extended/HistogramBinning.cs, src/PowerSharp/Charts/Extended/ParetoSettings.cs, src/PowerSharp/Charts/Extended/HierarchySettings.cs, src/PowerSharp/Charts/Extended/BoxWhiskerSettings.cs, src/PowerSharp/Charts/Extended/WaterfallSettings.cs, src/PowerSharp/Charts/Extended/FunnelSettings.cs, src/PowerSharp/Charts/Extended/RegionMapSettings.cs
- Done when: The settings classes and records of spec 16 §3.14 exist with validation (bin width greater than 0, bin count 1–1000, subtotal indices within the point count); a Pareto chart is one logical chart over a clustered-column series and its owned pareto-line series; `RegionMapSettings` exposes projection, region labels, mapping area, culture and read-only attribution; `GeoCacheBlob` holds the provider and a blob reference that is never decoded.
- Tests: tests/PowerSharp.Tests/Charts/Extended/ExtendedSettingsModelTests.cs covers each validation, Pareto pairing and subtotal changes.

#### T16.14.03 — cx: chart space and data blocks read and write

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.14.02, T16.11.01, T16.07.05
- Spec: SR-CHM-100, SR-CHM-101, SR-CHM-102, FR-CHM-210, FR-CHM-211, FR-CHM-212
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartEx/ChartExSpaceMapper.cs, src/PowerSharp/Formats/Pptx/Charts/ChartEx/ChartExDataMapper.cs
- Done when: `cx:chartSpace` maps `cx:chartData`, `cx:chart`, `cx:spPr`, `cx:txPr`, `cx:clrMapOvr`, `cx:fmtOvrs`, `cx:printSettings` and `cx:extLst` and writes them in that order; `cx:data@id` blocks map to the dimensions of the series that name them (`val`, `x`, `y`, `size`, `colorVal`, `cat`, `colorStr`, `entityId`) with `cx:f@dir` and `cx:nf` kept verbatim and `cx:lvl` and `cx:pt` mapped by the cache rules of S16.07, the first level of a hierarchical `cat` dimension being the leaf level; a `cx:dataId` naming no block is reported with PS1602 and the series read without data; blocks are written in ascending `id` with dimensions in the order read.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartExDataRoundTripTests.cs; fixtures corpus/charts/mapping/chartex/{treemap-three-levels.pptx, sunburst.pptx, histogram-binning.pptx, pareto.pptx, boxwhisker.pptx, waterfall-subtotals.pptx, funnel.pptx, regionmap.pptx, missing-data-block.pptx, row-direction-formula.pptx}.

#### T16.14.04 — cx:series and layout properties read and write

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.14.03, T16.16.01
- Spec: SR-CHM-103, SR-CHM-104, FR-CHM-093, FR-CHM-213, FR-CHM-214, FR-CHM-215, FR-CHM-216
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartEx/ChartExSeriesMapper.cs, src/PowerSharp/Formats/Pptx/Charts/ChartEx/ChartExLayoutPropertiesMapper.cs
- Done when: `cx:series` maps `layoutId`, `hidden`, `ownerIdx`, `uniqueId`, `formatIdx` (absent: the position), document order, name (`cx:txData` or `cx:rich`), format, value colors and positions, points, labels, data ID, layout properties and axis IDs, written in that order; all series form one `ExtendedChartGroup` whose layout follows table 5.11.3, series that do not fit being kept with PS1602; an unknown `layoutId` is preserved without a model series with PS1616 and the type is derived from the remaining series; `cx:layoutPr` children map as table 5.11.4 states with the defaults confirmed by T16.16.01, unused children preserved, and the writer emits only the children each layout uses, in the verified order.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartExSeriesRoundTripTests.cs over the T16.14.03 fixtures plus corpus/charts/mapping/chartex/{unknown-layout.pptx, boxwhisker-visibility.pptx, histogram-overflow-underflow.pptx, treemap-banner.pptx}.

#### T16.14.05 — cx:axis read and write

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.14.04
- Spec: SR-CHM-105, FR-CHM-112
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartEx/ChartExAxisMapper.cs
- Done when: `cx:axis` maps `id`, `hidden`, the scaling choice deciding `Kind` (`auto` as null), `cx:catScaling@gapWidth` between ratio and percent with the text read kept while unchanged, title, units with label, gridlines, tick marks, the presence of `cx:tickLabels`, number format and formats; a series `cx:axisId` naming no axis is reported with PS1604.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartExAxisRoundTripTests.cs; fixtures corpus/charts/mapping/chartex/{pareto-percentage-axis.pptx, funnel-gap-width.pptx, hidden-axis.pptx, dangling-axis-id.pptx}.

#### T16.14.06 — cx: title, legend, data labels and data points read and write

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.14.04
- Spec: SR-CHM-106, FR-CHM-094, FR-CHM-219
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartEx/ChartExTextElementsMapper.cs
- Done when: `cx:title` (position, alignment, overlay, text, formats), `cx:legend` (position without TopRight, alignment, overlay, formats), `cx:dataLabels` with `cx:dataLabel` and `cx:dataLabelHidden`, and `cx:dataPt` map as table 5.11.6 states; leaf indices map to point formats and labels, and indices at or beyond the leaf count in treemaps and sunbursts map to `HierarchyLevelFormat` by the numbering T16.16.01 records (open question 12), or stay preserved and unmapped while it is unknown.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartExTextElementsRoundTripTests.cs; fixtures corpus/charts/mapping/chartex/{title-left-aligned.pptx, legend-bottom.pptx, labels-hidden-points.pptx, treemap-parent-format.pptx}.

#### T16.14.07 — Region-map geography cache

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Priority: P1
- Depends on: T16.14.04
- Spec: SR-CHM-107, FR-CHM-218
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartEx/GeographyCacheMapper.cs
- Done when: `cx:geography` attributes map to `RegionMapSettings`, and `cx:geoCache` (the `provider` attribute and the `cx:binary` content or any other form) is kept byte for byte in the blob store, never regenerated, refreshed or decoded, and kept when region data is edited; no code path in the chart code opens a network connection (banned-API analyzer clean).
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/GeographyCacheTests.cs asserts byte identity and an unchanged blob ID after a value edit; fixtures corpus/charts/mapping/chartex/{regionmap-countries.pptx, regionmap-states.pptx}.

#### T16.14.08 — Extended-chart restrictions and Pareto behaviour

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T16.14.02
- Spec: FR-CHM-217, FR-CHM-220
- Files: src/PowerSharp/Charts/Extended/ExtendedChartRules.cs
- Done when: Adding a trendline, error bars, a series of another type or a secondary axis to an extended chart throws `ChartCombinationException` with `ExtendedNotCombinable` or `InvalidOperationException`; removing a Pareto chart's column series also removes its pareto-line series; the Pareto line's format is exposed through `ParetoSettings.LineFormat`.
- Tests: tests/PowerSharp.Tests/Charts/Extended/ExtendedChartRulesTests.cs covers each rejection per layout and Pareto removal.

### S16.15 — User shapes, theme override and external data references

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S16.04, S09.02
- Spec: SR-CHM-110..112, SR-CHM-003, FR-CHM-005
- Story: As a document-generation developer, I want the user shapes, theme overrides and external workbook links of charts kept and editable, so that annotated and linked charts survive PowerSharp.
- Acceptance criteria:
  1. User shapes round-trip with relative and absolute anchors placed in chart-space coordinates.
  2. A chart's theme override round-trips and is available to the effective-value chain.
  3. External workbook targets are kept verbatim and never opened at load or save.

#### T16.15.01 — Chart drawing part read

- Status: todo
- Estimate: M
- Depends on: T16.05.01
- Spec: SR-CHM-110
- Files: src/PowerSharp/Charts/Model/ChartUserShapes.cs, src/PowerSharp/Formats/Pptx/Charts/ChartDrawingReader.cs
- Done when: The chart drawing part (root `c:userShapes`) maps each `cdr:relSizeAnchor` and `cdr:absSizeAnchor` to a top-level shape of `ChartUserShapes.Shapes` with its `ChartShapeAnchor`, and `cdr:sp`, `cdr:grpSp`, `cdr:graphicFrame`, `cdr:cxnSp` and `cdr:pic` to the S09.02 shape kinds (text through S11.02, pictures through the drawing part's image relationships); anchor fractions outside 0–1 are clamped with PS1602, an anchor without a shape is dropped with PS1602, and other children are preserved.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartDrawingReadTests.cs; fixtures corpus/charts/mapping/usershapes/{relative-textbox.pptx, absolute-picture.pptx, group-in-chart.pptx, connector-in-chart.pptx, anchor-out-of-range.pptx, empty-anchor.pptx}.

#### T16.15.02 — User shape placement and writer

- Status: todo
- Estimate: M
- Depends on: T16.15.01, T16.06.01, T16.16.01
- Spec: SR-CHM-111
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartDrawingWriter.cs, src/PowerSharp/Charts/Model/ChartShapeAnchor.cs
- Done when: Top-level user shapes are placed by their anchors in chart-space coordinates (relative anchors scale with the frame, absolute anchors keep `cdr:ext`), their own `a:xfrm` being kept but not used for placement as T16.16.01 confirms; the writer emits each anchor with `cdr:from` and `cdr:to` or `cdr:ext`, sets the top-level `a:xfrm` consistent with the anchor for the frame size being saved, keeps loaded shape IDs, gives new shapes IDs unique in the part and writes new anchors as `cdr:relSizeAnchor`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartDrawingRoundTripTests.cs over the T16.15.01 fixtures, plus a resized frame and a new shape asserting golden XML.

#### T16.15.03 — Theme override parts

- Status: todo
- Estimate: S
- Depends on: S08.01
- Spec: SR-CHM-003, FR-CHM-005
- Files: src/PowerSharp/Formats/Pptx/Charts/ChartThemeOverrideMapper.cs, src/PowerSharp/Charts/Model/ChartThemeOverride.cs
- Done when: The theme-override part of a chart or chartEx maps through the S08.01 theme reader to `Chart.ThemeOverride`, is copied verbatim while unchanged and written through the S08.01 writer when edited; `ChartThemeOverride` exposes the color scheme and fonts the T16.16.02 resolver reads.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ChartThemeOverrideTests.cs; fixtures corpus/charts/mapping/theme/{theme-override-colors.pptx, color-map-override.pptx}.

#### T16.15.04 — External workbook targets

- Status: todo
- Estimate: S
- Depends on: T16.05.02, T16.16.01
- Spec: SR-CHM-112
- Files: src/PowerSharp/Formats/Pptx/Charts/ExternalDataMapper.cs
- Done when: A `c:externalData` or `cx:externalData` relationship with `TargetMode="External"` (`odr:oleObject`, or `odr:package` from other producers) gives `SourceKind` ExternalWorkbook with the target kept verbatim, `ExternalWorkbook` null with PS1602 when the text is not a valid URI, and `WorkbookFormat` from the target's extension, otherwise Unknown; an internal `odr:oleObject` target gives LegacyBiff; a missing target gives `HasWorkbook` false; external targets are never opened at load or save; `cx:externalData@autoUpdate` is read and written in the prefixed form T16.16.01 records.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Charts/ExternalDataTests.cs with a resolver that fails the test when called; fixtures corpus/charts/mapping/externaldata/{external-xlsx-link.pptx, external-relative-link.pptx, invalid-uri-link.pptx, legacy-ole-workbook.pptx, missing-workbook-target.pptx, chartex-external-autoupdate.pptx}.

### S16.16 — Effective chart formatting, automatic colors and chart text chain

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.01, S08.01, S08.02, S08.03, S11.03, S01.06
- Spec: FR-CHM-190..196, FR-CHM-026, FR-CHM-048, FR-CHM-095, TR-CHM-007..010
- Story: As the chart renderer and as an agent, I want every chart element's effective fill, line, effects, marker, label and text values resolved with their source, so that rendering, DeckView and editing see PowerPoint's appearance even for files without explicit formatting.
- Acceptance criteria:
  1. Effective values resolve through the declared, inherited, automatic, theme and default levels with source and contributing node (FR-CHM-194).
  2. Automatic series and point colors match PowerPoint renders for all 48 styles within the color tolerance of chapter 17 (TR-CHM-009).
  3. `docs/notes/chart-observations.md` records every provisional statement of spec 16 §5 and §6 with its fixture (TR-CHM-007).

#### T16.16.01 — PowerPoint observation corpus and notes

- Status: in-progress (claude, 2026-12-22)
- Estimate: L
- Depends on: none
- Spec: TR-CHM-007, FR-CHM-043, FR-CHM-149
- Files: docs/notes/chart-observations.md, corpus/charts/observations/manifest.json, corpus/charts/observations/README.md, tests/PowerSharp.Tests/Charts/Observations/ObservationNotesTests.cs
- Done when: The team creates fixtures in current PowerPoint for every statement marked observed, provisional, "verify" or "to be verified by T16.xx observation" in spec 16 §5 and §6: absent-element behaviour (rounded corners, automatic titles, vary colors, blanks and the other "verify" rows of table 5.14.1), default series names, allowed label positions per kind and the repair prompt for invalid ones, percentage rules, legend-entry indexing when `c:idx` and `c:order` differ (open question 10), title rules and title size scaling (open question 4), the relationship ID order of new charts, the Strict `a:graphicData@uri`, `c:grouping` standard in `c:barChart`, group-level `c:smooth`, picture-option defaults, data-label field tokens, automatic rotation `-60000000`, the use of user-shape `a:xfrm`, chartEx defaults (the prefixed `autoUpdate`, parent label layout, region labels, connector lines, whether `cx:series@uniqueId` is needed) and hierarchical point indices (open question 12); each entry records the PowerPoint build, the fixture, the observed result and the affected rows, and the chapter is corrected in the same change wherever an observation differs; the implementing tasks assert their behaviour against these fixtures.
- Tests: tests/PowerSharp.Tests/Charts/Observations/ObservationNotesTests.cs asserts that every provisional statement listed in the notes has a fixture and a recorded result and that every fixture in the manifest is referenced by the notes.

#### T16.16.02 — Effective formatting chain and explain

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: FR-CHM-194, FR-CHM-010, FR-CHM-401, FR-CHM-005
- Files: src/PowerSharp/Charts/Effective/ChartFormatResolver.cs, src/PowerSharp/Charts/Effective/ChartInheritanceChains.cs, src/PowerSharp/Charts/Effective/EffectiveChart.cs
- Done when: Property groups (fill, line, effects, 3D, marker, label settings and each run property) resolve by spec 16 §6.1 through the S01.06 effective-value framework with the levels Declared, Inherited (the parent chains of the §6.1 table), Automatic, Theme (through the chart's theme override and color map override) and Default, returning immutable `EffectiveShapeProperties` and `EffectiveRunProperties` with source level and contributing node; style parts are never consulted; `Chart.GetEffective()` returns a version-stamped immutable snapshot cached per presentation version; explanations list the value at every level.
- Tests: tests/PowerSharp.Tests/Charts/Effective/ChartFormatResolverTests.cs covers each chain of the §6.1 table, a declared `a:noFill` stopping inheritance, theme-override resolution, cache invalidation after a mutation and explanation order.

#### T16.16.03 — Automatic formatting tables and automatic colors

- Status: in-progress (claude, 2026-12-22)
- Estimate: L
- Depends on: T16.16.02
- Spec: FR-CHM-026, FR-CHM-048, FR-CHM-095, FR-CHM-109
- Files: src/PowerSharp/Charts/Effective/AutomaticChartFormatting.cs, src/PowerSharp/Charts/Effective/AutomaticColorResolver.cs
- Done when: The internal `AutomaticChartFormatting` table holds every constant of spec 16 §6.2 (style column and row, colorful variations, the monochrome and grayscale formula, row treatments, per-kind line widths, the marker cycle and size, structural element colors, extended-chart rules) and can be recalibrated without code changes; the color index is the series index, or the point index for varied single-series groups and pie-family groups, with an absent `VaryColors` meaning true; `ChartSeries.GetAutomaticColor` and `ChartDataPoint.GetAutomaticColor` return unresolved `ColorSpec` values that resolve to sRGB through the theme and the color map; gridlines created by `SetGridlines` resolve to the structural automatic format.
- Tests: tests/PowerSharp.Tests/Charts/Effective/AutomaticColorTests.cs covers the colorful cycle past 6 and 54 series, monochrome spreads for n = 1, 2 and 7, varied pie points, inverted negatives, surface bands and each extended layout.

#### T16.16.04 — Chart text defaults and effective text

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.16.02
- Spec: FR-CHM-195, FR-CHM-196
- Files: src/PowerSharp/Charts/Effective/ChartTextResolver.cs, src/PowerSharp/Charts/Effective/ChartTextDefaults.cs, docs/spec/16-charts-model-data.md
- Done when: Effective run properties resolve a rich body's run properties first, then its paragraph's `a:defRPr`, then the text chains of §6.1, then the defaults of spec 16 §6.3 (theme minor font by script, 18 pt bold chart titles, 10 pt bold axis titles, 10 pt other text, `tx1` or `bg1` by style row), with the theme fonts `+mn-*` and `+mj-*` resolved through the theme override; the effective language is the run's, else `c:lang`, else the presentation default; `Chart.SetTextProperties` (added to spec 16 §3.3 in the same change) sets the chart-space `txPr` defaults and clears element overrides of the changed properties when asked.
- Tests: tests/PowerSharp.Tests/Charts/Effective/ChartTextResolverTests.cs covers each row of the §6.3 table, theme-font resolution for an East Asian script, the language fallback and override clearing.

#### T16.16.05 — Effective data labels, legend entry text and label text

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.16.03, T16.24.02, T16.24.03
- Spec: FR-CHM-124, FR-CHM-140, FR-CHM-148, FR-CHM-149, FR-CHM-150
- Files: src/PowerSharp/Charts/Effective/DataLabelResolver.cs, src/PowerSharp/Charts/Effective/LegendEntryTexts.cs
- Done when: Label settings inherit point, then series, then group, then defaults; `DataLabel.GetText` joins cell range, series name, category name, value, percentage and bubble size in that order with the effective separator, formatted with the effective number format (source-linked formats from the cache format code) in General Chart mode; pie-family percentages are the absolute point value over the sum of absolute plotted values, formatted `0%` unless a format is set; `CountVisibleLabels` counts non-deleted labels with at least one field; `Legend.GetEntries` returns the §6.6 items with their texts (category labels, effective series names, automatic trendline names such as "Linear (North)", band ranges formatted with the value axis format, and Increase, Decrease and Total for waterfalls).
- Tests: tests/PowerSharp.Tests/Charts/Effective/DataLabelTextTests.cs covers every field combination, separators with line breaks, percentages with negative values, source-linked date formats and visible counts; tests/PowerSharp.Tests/Charts/Effective/LegendEntryTextTests.cs covers each legend kind of §6.6.

#### T16.16.06 — Calibration against PowerPoint renders

- Status: todo
- Estimate: M
- Priority: P1
- Depends on: T16.16.03, T16.16.04, S36.04
- Spec: TR-CHM-008, TR-CHM-009, TR-CHM-010
- Files: corpus/charts/calibration/manifest.json, tests/PowerSharp.Conformance/Charts/Effective/ChartCalibrationTests.cs, docs/spec/16-charts-model-data.md
- Done when: Fixtures with and without style parts and with absent formatting, all 48 styles, varied colors, more than 6 and more than 54 series, every extended layout and the text-default cases are rendered by PowerPoint on the chapter 36 reference runner; tests sample the PowerPoint images at element positions recorded in the manifest and compare them with effective colors, fonts and sizes within the chapter 17 color tolerance; mismatches update the `AutomaticChartFormatting` constants and spec 16 §6.2 and §6.3 in the same change (open question 3).
- Tests: The calibration suite in the visual job, using the S36.04 image comparison.

### S16.17 — Chart data API: categories, series, points, literals, data ranges, switch row and column

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.01, S16.19
- Spec: FR-CHM-250..262, FR-CHM-080..085, FR-CHM-046, TR-CHM-016
- Story: As a data-report developer, I want to edit categories, series, points and data ranges through typed methods that keep workbook cells, references and caches consistent, so that charts update correctly in PowerSharp, PowerPoint and Excel.
- Acceptance criteria:
  1. Adding, inserting, removing and moving series and editing categories write the workbook in the layout of spec 16 §6.8 and keep indices, orders, legend overrides, references and caches consistent.
  2. Every data edit is atomic: a failure leaves the workbook, references and caches unchanged.
  3. Literal-only charts are edited as literals, and switch row and column and data-range rebinding follow §6.10 and §6.8.
  4. Data API scenarios produce charts equivalent to those PowerPoint produces for the same edits (TR-CHM-016).

#### T16.17.01 — Data edit pipeline and cache synchronization

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: S38.03
- Spec: FR-CHM-250, FR-CHM-259, FR-CHM-260, FR-CHM-261, FR-CHM-008
- Files: src/PowerSharp/Charts/Data/ChartDataEditor.cs, src/PowerSharp/Charts/Data/ChartCacheWriter.cs
- Done when: Every data edit runs through the internal `ChartDataEditor` path that the S16.25 appliers also use: it validates first, opens a savepoint of the S38.03 transaction model, writes cells, asks the workbook calculation service to recalculate dependants per `ChartWorkbookOptions.Calculation` (registered by T16.22.03; until then formula cells keep their cached values), rewrites the touched caches through `ChartCacheWriter` (typed values to `ptCount`, points and format codes, `c:numRef` when every non-empty cell holds a number and `c:strRef` otherwise), increments `Presentation.Version` once, invalidates effective-value caches and marks the chart's DeckView nodes changed; any exception rolls back cells, references and caches; data edits on a pivot chart throw `FeatureNotSupportedException` naming the pivot source.
- Tests: tests/PowerSharp.Tests/Charts/Data/ChartDataEditorTests.cs covers commit, rollback after an injected `FormulaSyntaxException`, one version increment per edit, the pivot-chart exception and cache content for numeric, text and mixed ranges.

#### T16.17.02 — Workbook layout of chart data

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.19.02, T16.19.06
- Spec: FR-CHM-250, FR-CHM-256
- Files: src/PowerSharp/Charts/Data/ChartDataLayout.cs, src/PowerSharp/Charts/Data/ChartReferenceBuilder.cs
- Done when: The layouts of spec 16 §6.8 for every kind (category, multi-level, scatter, bubble, stock, hierarchical, histogram, box-and-whisker, waterfall, funnel, region map) map series and dimensions to cells for `PlotBy` Columns and Rows; references are absolute with sheet names quoted when needed (`Sheet1!$B$2:$B$5`, `'Q1 data'!$A$2:$A$9`); `GetDataRange` returns the minimal rectangle when every reference lies on one sheet and forms exactly the layout, and null otherwise.
- Tests: tests/PowerSharp.Tests/Charts/Data/ChartDataLayoutTests.cs is table-driven over every kind and orientation and asserts `GetDataRange` for rectangular, gapped and multi-sheet references.

#### T16.17.03 — Categories API

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.17.01, T16.17.02, T16.20.07
- Spec: FR-CHM-082, FR-CHM-083, FR-CHM-084, FR-CHM-085
- Files: src/PowerSharp/Charts/Data/ChartCategories.Editing.cs
- Done when: `Set` (labels and levels), `SetDates`, `SetNumbers`, `Insert`, `RemoveAt` and `SetGroupLabel` update every series of the axis group that shares the category reference, writing cells or literals and caches; multi-level categories write outer levels left of the leaf column (above it for Rows) with a `c:multiLvlStrRef` spanning them; dates are stored as serials with a date format; `SetCategoryKindAutomatically` selects a date axis when every non-blank category is a number with a date format; insertions and removals shift the category row in every dimension through `Worksheet.InsertRows` and `DeleteRows`.
- Tests: tests/PowerSharp.Tests/Charts/Data/ChartCategoriesEditingTests.cs covers each method on column, multi-level, scatter and literal-only charts, asserting cells, references and caches.

#### T16.17.04 — Series API

- Status: in-progress (claude, 2026-12-22)
- Estimate: L
- Depends on: T16.17.03, T16.19.08
- Spec: FR-CHM-046, FR-CHM-049, FR-CHM-251, FR-CHM-252
- Files: src/PowerSharp/Charts/Data/ChartData.Series.cs, src/PowerSharp/Charts/Model/ChartSeries.Values.cs
- Done when: `AddSeries` writes the name and values in the column (row for Rows) after the data range through `Worksheet.InsertColumns`, extends the data range and its table part (PS1622), assigns the smallest unused index and the next order and applies automatic formatting; `InsertSeries`, `RemoveSeries` (cells deleted only with `clearCells`) and `MoveSeries` keep indices unique, orders contiguous and legend overrides attached to their series (§6.6); `SetName` writes the header cell; `SetValues` accepts nulls for blanks, grows or shrinks the range and the caches, and allows lengths that differ from the category count.
- Tests: tests/PowerSharp.Tests/Charts/Data/ChartSeriesEditingTests.cs covers each method, formulas right of the data range staying valid, table resizing with PS1622, legend override re-indexing and removal of point formats, labels, trendlines and error bars.

#### T16.17.05 — Kind-specific dimensions, point append and extended-chart data

- Status: todo
- Estimate: M
- Depends on: T16.17.04, T16.14.03
- Spec: FR-CHM-253, FR-CHM-254, FR-CHM-221, FR-CHM-163
- Files: src/PowerSharp/Charts/Data/ChartSeries.Dimensions.cs, src/PowerSharp/Charts/Data/ExtendedChartDataEditor.cs
- Done when: Scatter and bubble series provide `SetXValues`, `SetYValues` and `SetBubbleSizes`, and extended series `SetSizes`, `SetColorValues` and `SetEntityIds`; error bars accept custom values as references or literals; appending one point works for every kind (category and value; x and y; x, y and size; hierarchical path and size); extended-chart edits update the `cx:` data blocks, workbook cells and caches through the same methods as classic charts.
- Tests: tests/PowerSharp.Tests/Charts/Data/ChartDimensionsEditingTests.cs covers each setter and the point append per kind, including a treemap path append and a waterfall append.

#### T16.17.06 — References, literals and template data

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.17.04, T16.20.03, T16.24.03
- Spec: FR-CHM-066, FR-CHM-255, FR-CHM-262
- Files: src/PowerSharp/Charts/Data/ChartValues.Editing.cs, src/PowerSharp/Charts/Data/ChartData.Clear.cs
- Done when: `SetReference` validates chart reference text by spec 16 §6.11.10 (`FormulaSyntaxException` with the position), resolves the cells and rewrites the cache, string caches being formatted in Cell mode with `FormatCulture`; `SetLiterals` removes the formula and stores literals; literal dimensions are edited as literals and no workbook is created for a literal-only chart; reference dimensions without a usable workbook reach their cells through `GetWorkbook`, which recovers by T16.23.04; `ClearData` removes all values and categories while keeping series formatting.
- Tests: tests/PowerSharp.Tests/Charts/Data/ChartReferenceEditingTests.cs covers valid, invalid and union references, mixed-type string caches, literal-only edits and `ClearData` keeping formats.

#### T16.17.07 — Data ranges and switch row and column

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Priority: P1
- Depends on: T16.17.04
- Spec: FR-CHM-256, FR-CHM-257
- Files: src/PowerSharp/Charts/Data/ChartData.Ranges.cs
- Done when: `SetDataRange(range, plotBy)` rebinds every series from a rectangle in the §6.8 layout, keeping the formatting of series that keep their position, creating series for new columns or rows and removing those beyond the range; `SwitchRowColumn` follows the five steps of spec 16 §6.10, throwing `InvalidOperationException` when the references do not form one rectangle, keeping series formats by position, dropping point overrides and refreshing caches without moving cells.
- Tests: tests/PowerSharp.Tests/Charts/Data/ChartDataRangeTests.cs covers growing and shrinking ranges, both orientations, the non-rectangular exception and a double switch restoring the original references.

#### T16.17.08 — PowerPoint-equivalence scenarios for data edits

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.17.05, T16.17.06, T16.17.07
- Spec: TR-CHM-016
- Files: corpus/charts/dataapi/manifest.json, tests/PowerSharp.Conformance/Charts/Data/DataApiEquivalenceTests.cs
- Done when: For each scenario (add, insert, remove and move series; category edits; switch row and column; set data range; literal-only charts) the team records the before and after files from PowerPoint; the suite applies the same edit through the data API and compares chart XML and workbook cells with the PowerPoint result, ignoring only the differences the manifest lists as accepted.
- Tests: The suite in the conformance job.

### S16.18 — Chart creation, chart type presets, traits and combination rules

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.01, S16.16, S16.17
- Spec: FR-CHM-230..237, FR-CHM-240..246, FR-CHM-380..382, TR-CHM-003, TR-CHM-017
- Story: As a document-generation developer, I want to create any of the 81 chart presets, change chart and series types and build combination charts under PowerPoint's rules, so that generated decks contain correct, editable native charts.
- Acceptance criteria:
  1. `AddChart` creates every preset with an embedded workbook, explicit default formatting and sample data when none is given.
  2. `Chart.Type` and `ChartSeries.Type` derive the presets of spec 16 §6.4, with Combination and Unknown where they apply.
  3. Combination rules R1 to R7 are enforced with `ChartCombinationException` and have positive and negative tests, and files that violate them round-trip unchanged (TR-CHM-017).
  4. The output of every preset validates against the schemas.

#### T16.18.01 — Chart types and traits

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: FR-CHM-380, FR-CHM-381, FR-CHM-382
- Files: src/PowerSharp/Charts/Model/ChartType.cs, src/PowerSharp/Charts/Model/ChartTypes.cs, src/PowerSharp/Charts/Model/ChartTypeTraits.cs
- Done when: `ChartType` lists the 81 presets of spec 16 §6.4 (spelled `PercentStacked`), Combination and Unknown; `ChartTypes.GetTraits` returns a precomputed `ChartTypeTraits` record per value built from `ChartKindCapabilities` (family, group kind, 3D, stacking, direction, axes, dimension use, trendline, error-bar, marker, data-table and secondary-axis support, allowed label positions, series limits) with no allocation and thread-safe reads; `ChartTypes.All` lists every value.
- Tests: tests/PowerSharp.Tests/Charts/ChartTypeTraitsTests.cs is table-driven against spec 16 §6.4 and asserts zero allocation per lookup and consistency with `ChartKindCapabilities`.

#### T16.18.02 — Chart type derivation

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.18.01
- Spec: FR-CHM-235
- Files: src/PowerSharp/Charts/Model/ChartTypeDeriver.cs
- Done when: `ChartSeries.Type` is found from the group's row and then the series features (effective markers, lines and smoothing; a 3D bar series' `c:shape` overriding the group shape), `Chart.Type` is the common type of the plotted series, Combination for mixed types and Unknown for configurations no row matches, and the derivation is cached per presentation version.
- Tests: tests/PowerSharp.Tests/Charts/ChartTypeDerivationTests.cs derives every preset from fixture configurations and covers Combination, Unknown and the scatter variants decided by series features.

#### T16.18.03 — Preset configurations, new-chart defaults and sample data

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.18.02
- Spec: FR-CHM-231, FR-CHM-237
- Files: src/PowerSharp/Charts/Model/ChartPresets.cs, src/PowerSharp/Charts/Resources/ChartSampleData.cs
- Done when: Each preset has a configuration (group element, settings, series features, axes) per the §6.4 table, the provisional new-chart values (gap width 219, overlap −27, hole size 50) being calibration constants; new charts get an automatic title, a bottom legend for multi-series and pie-family charts, major gridlines on the value axis, rounded corners off and blanks shown as gaps; team-authored sample data cover category, scatter, bubble, stock and surface kinds and every extended layout.
- Tests: tests/PowerSharp.Tests/Charts/ChartPresetTests.cs asserts that applying each configuration and deriving the type gives the same preset, and checks the defaults and sample shapes per kind.

#### T16.18.04 — AddChart

- Status: todo
- Estimate: L
- Depends on: T16.18.03, T16.16.03, T16.17.04, T16.17.05, T16.04.02, T16.19.07
- Spec: FR-CHM-230, FR-CHM-231, FR-CHM-236
- Files: src/PowerSharp/Charts/ChartFactory.cs, src/PowerSharp/Shapes/ShapeCollection.Charts.cs
- Done when: `ShapeCollection.AddChart(ChartType, bounds, data)` accepts every preset except Combination and Unknown and creates a `ChartFrame` with a new chart or chartEx part and an embedded workbook written from the template of spec 16 §5.13.11, the data laid out by §6.8, references and caches equal to the cells, explicit formatting materialized from the automatic formatting of style 2 (the PowerSharp default style), and the defaults and sample data of T16.18.03; the frame gets a unique shape ID and the parts take names by SR-CHM-005.
- Tests: tests/PowerSharp.Tests/Charts/AddChartTests.cs creates every preset, saves and reloads it, and asserts the type, the series, caches equal to cells, the workbook table range and the part names.

#### T16.18.05 — Combination rules

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.18.02
- Spec: FR-CHM-240, FR-CHM-241, FR-CHM-242, FR-CHM-243, FR-CHM-244, FR-CHM-246, TR-CHM-017
- Files: src/PowerSharp/Charts/Model/ChartCombinationRules.cs
- Done when: Rules R1 to R7 of spec 16 §6.5 are evaluated by one rules engine used by every editing path and by `ChartTypes.CanCombine(existing, requested, axisGroup)`, which changes nothing; violations throw `ChartCombinationException` with the rule, the requested type and the conflicting group kind; a stock group combines only with one volume bar group (bar on the primary, stock on the secondary axis group); pie-family groups stay alone, the proposed default of open question 8.
- Tests: tests/PowerSharp.Tests/Charts/ChartCombinationRulesTests.cs has a positive and a negative case for every rule and asserts that `CanCombine` matches the editing outcome for every pair of group kinds.

#### T16.18.06 — Series type changes and secondary axes

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.18.05
- Spec: FR-CHM-234, FR-CHM-047, FR-CHM-111, FR-CHM-032
- Files: src/PowerSharp/Charts/Model/ChartSeries.TypeChanges.cs, src/PowerSharp/Charts/Model/SecondaryAxisBuilder.cs
- Done when: `ChartSeries.SetType` and `SetAxisGroup` move the series into an existing or new group of the target kind and axis group, subject to the rules; a new secondary axis group gets a value axis on the opposite side crossing at the maximum and a deleted category axis, with IDs from the largest ID plus one; a group that loses its last series is removed with the axes no other group uses, so empty groups never persist.
- Tests: tests/PowerSharp.Tests/Charts/SeriesTypeChangeTests.cs covers column plus line on a secondary axis, moving it back, removing the last secondary series, axis positions for bar direction and rejected moves.

#### T16.18.07 — Chart type changes

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T16.18.06
- Spec: FR-CHM-232, FR-CHM-233
- Files: src/PowerSharp/Charts/Model/ChartTypeChanger.cs, src/PowerSharp/Charts/Model/ChartTypeChangeResult.cs
- Done when: `Chart.SetType` converts every series to the target preset, keeping data, names and the explicit series and point fills the target supports, and lists the dropped properties (markers, trendlines, error bars, labels at disallowed positions, 3D settings) in `ChartTypeChangeResult`; conversion between classic and extended kinds rewrites the part kind with data and names kept and the target's default formatting, and throws `FeatureNotSupportedException` until it is implemented (P2).
- Tests: tests/PowerSharp.Tests/Charts/ChartTypeChangeTests.cs converts a formatted line chart to column, pie and scatter and asserts the kept and dropped properties.

#### T16.18.08 — Preset schema validation and rule-violating files

- Status: todo
- Estimate: S
- Depends on: T16.18.04, T16.18.05, S36.05
- Spec: FR-CHM-236, FR-CHM-245, TR-CHM-017
- Files: tests/PowerSharp.Conformance/Charts/PresetConformanceTests.cs, corpus/charts/combinations/README.md
- Done when: Every preset created by `AddChart` and saved validates through the S36.05 harness; files whose combinations violate the editing rules (a 3D group with a 2D group, pie with bar, three axis groups) load, round-trip unchanged and carry an informational note for DeckView Full.
- Tests: The suite over the generated presets and the combination fixtures.

### S16.19 — Workbook package reader and writer (SpreadsheetML subset)

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S06.01, S06.02, S01.07, S05.02
- Spec: FR-CHM-270..284, SR-CHM-120..129, IR-CHM-003
- Story: As a data-report developer, and as the Excel import of chapter 31, I want embedded SpreadsheetML workbooks read lazily and written deterministically, so that chart data is editable and untouched workbooks stay byte-identical.
- Acceptance criteria:
  1. Loading a presentation reads no workbook bytes; the first `GetWorkbook` loads only the parts it needs and enforces `MaxCells`.
  2. Cell values, formulas, number formats, hidden rows and columns, defined names and tables load as spec 16 §5.13 states.
  3. New workbooks follow the team-authored template, edited workbooks rewrite only changed parts and preserve everything else, and output is byte-deterministic.
  4. `PowerSharp.Spreadsheet` builds without any reference to `PowerSharp.Charts`.

#### T16.19.01 — Spreadsheet core types, exceptions, options and diagnostics

- Status: done
- Estimate: M
- Depends on: T05.01.01
- Spec: IR-CHM-003, IR-CHM-004, IR-CHM-005, FR-CHM-323
- Files: src/PowerSharp/Spreadsheet/Cells/ChartWorkbook.cs, src/PowerSharp/Spreadsheet/Cells/Worksheet.cs, src/PowerSharp/Spreadsheet/Cells/Cell.cs, src/PowerSharp/Spreadsheet/Cells/CellValue.cs, src/PowerSharp/Spreadsheet/Cells/DefinedName.cs, src/PowerSharp/Spreadsheet/Cells/SpreadsheetTable.cs, src/PowerSharp/Spreadsheet/ChartWorkbookException.cs, src/PowerSharp/Spreadsheet/ChartWorkbookOptions.cs, src/PowerSharp/Spreadsheet/SpreadsheetDiagnostics.cs
- Done when: The types of spec 16 §3.15 and §6.11 exist in `PowerSharp.Spreadsheet` with zero-based indices and sparse storage (a `Cell` is a handle that allocates storage only when a value, formula or format is set); `ChartWorkbookException` with `CellReference` and its four sealed subclasses exist; `ChartWorkbookOptions` on `LoadOptions.Charts` and `CreateOptions.Charts` is an immutable sealed record with the defaults of §3.19, validated on construction; codes PS1610, PS1611, PS1614, PS1620, PS1622 and PS1623 are registered through T05.01.01.
- Tests: tests/PowerSharp.Tests/Spreadsheet/SpreadsheetModelTests.cs covers sparse allocation, exception properties, option defaults and validation, and code registration.

#### T16.19.02 — A1 references and chart reference parsing

- Status: done
- Estimate: M
- Depends on: T16.19.01
- Spec: FR-CHM-275, FR-CHM-301
- Files: src/PowerSharp/Spreadsheet/Cells/CellReferenceParser.cs, src/PowerSharp/Spreadsheet/Cells/CellReferenceFormatter.cs, src/PowerSharp/Spreadsheet/Cells/SheetNameQuoting.cs
- Done when: A1 cells with `$` markers, ranges, whole rows and columns, sheet prefixes (unquoted, or quoted with doubled apostrophes, matched with ordinal case folding), parenthesized unions and defined names parse into `CellReference` and `CellRange` values; the grid is A1:XFD1048576 and letters-then-digits tokens outside it are names; sheet names are quoted on output exactly when spec 16 §6.11.1 requires; malformed text throws `InvalidCellReferenceException` carrying the text; the parser serves `GetCell`, `GetCells` and the chart reference forms 1 to 3 of §6.11.10.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Cells/CellReferenceTests.cs covers each form, quoting round trips, grid bounds, name-like tokens and every error case.

#### T16.19.03 — Package open, classification and workbook part read

- Status: done
- Estimate: M
- Depends on: T16.19.01, S06.03, S06.04
- Spec: FR-CHM-270, FR-CHM-271, SR-CHM-120
- Files: src/PowerSharp/Spreadsheet/Package/WorkbookPackageReader.cs, src/PowerSharp/Spreadsheet/Package/WorkbookPartReader.cs, src/PowerSharp/Spreadsheet/Package/WorkbookFormatDetector.cs, src/PowerSharp/Charts/Data/ChartData.Workbook.cs
- Done when: `ChartData.GetWorkbook` loads the workbook from the blob store on its first call only; `WorkbookFormat` comes from the workbook part's content type (Xlsx, Xlsm, Xltx, Xltm, Xlsb), or from a compound file holding a `Workbook` or `Book` stream (LegacyBiff), and a compound file's `Package` stream is read as the OOXML workbook; Strict packages are read through the [06] namespace normalization; `x:sheets` map in order with names and states (hidden sheets included), chart, dialog and macro sheets being preserved outside `Worksheets`; `date1904` maps to `DateSystem`; defined names map with their scope (`localSheetId` translated to the worksheet index) and `_xlnm.` kept; `iterate="1"` is reported once with PS1623; package limits and `MaxCells` throw `ResourceLimitExceededException`; a standalone package stream opens the same way.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Package/WorkbookPackageReadTests.cs; fixtures corpus/charts/workbooks/{default-powerpoint.xlsx, strict.xlsx, xlsm-with-vba.xlsm, xltx-template.xltx, xlsb-binary.xlsb, legacy-biff.bin, ole-package-wrapper.bin, hidden-sheets.xlsx, chart-sheet.xlsx, defined-names-scoped.xlsx, iterate-on.xlsx, too-many-cells.xlsx}.

#### T16.19.04 — Worksheets, cells, values and formulas read

- Status: done
- Estimate: L
- Depends on: T16.19.03
- Spec: FR-CHM-272, FR-CHM-273
- Files: src/PowerSharp/Spreadsheet/Package/WorksheetReader.cs, src/PowerSharp/Spreadsheet/Package/SharedStringsReader.cs, src/PowerSharp/Spreadsheet/Cells/CellStore.cs
- Done when: A worksheet is parsed when its cells are first accessed; rows and cells without `r` take the next position; `c@t` types values by the value table of spec 16 §5.13.4 (error literals outside the ten `CellError` values load as `Value` with the literal kept, `t="d"` is converted to a serial, `INF` and `NaN` load as `#NUM!`); shared strings load on first use with rich runs preserved and `_xHHHH_` decoded; a value that contradicts its type loads as an empty cell with PS1607 once per worksheet; formula cells keep their text, `ca` flag, cached value, shared-group membership (expanded later by T16.20.07), legacy array ranges and dynamic-array anchors through `c@cm`, and data-table formulas are kept as constants; `row@hidden` and `col@hidden` drive the hidden queries.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Package/WorksheetReadTests.cs; fixtures corpus/charts/workbooks/{all-value-types.xlsx, rows-without-r.xlsx, rich-shared-strings.xlsx, escapes.xlsx, contradicting-types.xlsx, shared-formulas.xlsx, array-formula.xlsx, dynamic-array.xlsx, data-table-formula.xlsx, hidden-rows-cols.xlsx, unknown-error-literal.xlsx}.

#### T16.19.05 — Styles, number formats and tables read

- Status: done
- Estimate: M
- Depends on: T16.19.04, T16.24.07
- Spec: FR-CHM-274
- Files: src/PowerSharp/Spreadsheet/Package/StylesReader.cs, src/PowerSharp/Spreadsheet/Package/TableReader.cs
- Done when: Each cell's `NumberFormatCode` and `BuiltInNumberFormatId` resolve from its `s` index through `x:cellXfs/x:xf@numFmtId` to an `x:numFmt` (which overrides a built-in ID) or to the built-in table, whatever `applyNumberFormat` says; a cell without `s` uses its row's style when the row has `customFormat="1"`, else its column's style, else `xf` 0; an ID that resolves to nothing or a code that does not parse formats as General with PS1614 and the code kept; `x:indexedColors` is available for number-format colors; table parts load with name, display name, range, header and totals row counts and column names.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Package/StylesAndTablesReadTests.cs; fixtures corpus/charts/workbooks/{numfmt-custom.xlsx, numfmt-builtin-override.xlsx, row-col-styles.xlsx, numfmt-unresolved-id.xlsx, numfmt-invalid-code.xlsx, apply-number-format-zero.xlsx, indexed-colors.xlsx, table-with-totals.xlsx}.

#### T16.19.06 — Cell editing API

- Status: done
- Estimate: M
- Depends on: T16.19.02, T16.19.04, T16.24.01, T16.24.05
- Spec: FR-CHM-258, FR-CHM-275, FR-CHM-276, FR-CHM-277
- Files: src/PowerSharp/Spreadsheet/Cells/ChartWorkbook.Editing.cs, src/PowerSharp/Spreadsheet/Cells/Cell.Editing.cs, src/PowerSharp/Spreadsheet/Cells/WorksheetNames.cs, src/PowerSharp/Spreadsheet/Cells/IWorkbookChangeListener.cs
- Done when: `GetCell` and `GetCells` address A1 text (with `skipHidden`, in area order, row-major) and zero-based indices (`ArgumentOutOfRangeException` outside the grid); `SetValue` stores numbers as binary64, text (null empties the cell), booleans, and `DateTime` or `DateOnly` as serials of the workbook date system without time-zone conversion, setting built-in format 14 or 22 on General cells; setting a value removes the formula; NaN, infinities, text over 32,767 code units, dates outside the date system and other types throw `UnsupportedCellValueException` with `ValueType`, leaving the cell unchanged; `SetNumberFormat` rejects codes that do not parse with `ArgumentException`; `AddWorksheet` and `Worksheet.Name` enforce the name rules; `AddDefinedName`, `RemoveDefinedName` and `Clear` behave as FR-CHM-277 states and notify `IWorkbookChangeListener` (wired to stale-cache marking by T16.23.03); reference rewriting on rename comes with T16.20.07.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Cells/CellEditingTests.cs covers each value type, the date formats set on entry, each exception, the name rules and `Clear` keeping tables.

#### T16.19.07 — Workbook writer: new workbooks and deterministic packages

- Status: done
- Estimate: M
- Depends on: T16.19.05
- Spec: FR-CHM-279, FR-CHM-282, SR-CHM-121, SR-CHM-122, SR-CHM-126
- Files: src/PowerSharp/Spreadsheet/Package/WorkbookPackageWriter.cs, src/PowerSharp/Spreadsheet/Package/NewWorkbookTemplate.cs, src/PowerSharp/Spreadsheet/Package/StylesWriter.cs
- Done when: A new workbook is written from the team-authored template of spec 16 §5.13.11 (`Sheet1` with the data at A1, a `Table1` table part over the data range, a minimal style sheet holding only the formats in use, shared strings in first-use order, no theme, document-property or calculation-chain part) with package entries in the order of SR-CHM-121, the workbook part in schema order (`date1904` only for the 1904 system) and number formats taking built-in IDs for the culture-independent codes and custom IDs from 164 in first-use order; output is byte-identical for identical models and options and independent of the clock, culture and randomness, with ZIP entry order, timestamps and compression from the [06] package writer.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Package/NewWorkbookWriterTests.cs asserts golden XML for each part and byte identity across repeated writes and two host cultures.

#### T16.19.08 — Workbook writer: edited workbooks, tables and preservation

- Status: done
- Estimate: L
- Depends on: T16.19.06, T16.19.07
- Spec: FR-CHM-280, FR-CHM-281, FR-CHM-283, SR-CHM-123, SR-CHM-124, SR-CHM-125, SR-CHM-127, SR-CHM-128, SR-CHM-129
- Files: src/PowerSharp/Spreadsheet/Package/WorksheetWriter.cs, src/PowerSharp/Spreadsheet/Package/SharedStringsWriter.cs, src/PowerSharp/Spreadsheet/Package/TableWriter.cs, src/PowerSharp/Spreadsheet/Package/MetadataWriter.cs, src/PowerSharp/Spreadsheet/Package/WorkbookChangeTracker.cs
- Done when: An unmodified workbook (never loaded, or loaded without any change to values, formulas, formats, names, sheets, structure or recalculated values) is written as its original blob; an edited workbook rewrites only the changed parts (workbook, edited worksheets, shared strings, styles, tables, metadata) and copies every other part byte for byte with its relationships, keeping part order and relationship IDs; worksheets follow SR-CHM-123, formulas SR-CHM-124 (changed shared groups written as normal formulas, dynamic-array anchors with `t="array"`, `ref` and `cm`), shared strings SR-CHM-125, tables SR-CHM-127 (resizing `ref`, `autoFilter@ref` and the column list with PS1622, with Excel's generated column names) and metadata SR-CHM-128; `calcChain.xml` is dropped with its relationship and override; unknown content of rewritten parts is re-emitted at its anchors; Strict workbooks are written back in Strict form.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Package/EditedWorkbookWriterTests.cs covers untouched byte identity, a one-cell edit leaving other parts identical, shared-formula splitting, table growth and shrinking with PS1622, `calcChain` removal, `x14` extension preservation and Strict output, over the corpus/charts/workbooks/ fixtures.

### S16.20 — Formula parser, references, defined names and R1C1

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.19
- Spec: FR-CHM-300..303, FR-CHM-314, FR-CHM-277, FR-CHM-278
- Story: As a data-report developer, I want workbook formulas parsed, resolved and rewritten as Excel understands them, so that formulas keep working when chart data changes shape.
- Acceptance criteria:
  1. Every formula of the conformance workbooks parses into an immutable tree, and unchanged text is written back verbatim.
  2. Invalid text throws `FormulaSyntaxException` with the offset of the first offending character.
  3. Inserting and deleting rows and columns and renaming sheets adjust formulas, names, tables, ranges and chart references as Excel does.

#### T16.20.01 — Formula tokenizer

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-CHM-300, FR-CHM-301
- Files: src/PowerSharp/Spreadsheet/Formulas/FormulaTokenizer.cs, src/PowerSharp/Spreadsheet/Formulas/FormulaToken.cs
- Done when: Text tokenizes per spec 16 §6.11.1: invariant numbers, strings of at most 255 characters with doubled quotes, booleans, the ten error constants, array constants, cell and range tokens, sheet prefixes including `Sheet1:Sheet3!` and `[n]Sheet1!`, names, function calls, the `_xlfn.`, `_xlfn._xlws.` and `_xlpm.` prefixes (any case), structured references, the spill `#`, `@`, and whitespace kept for the intersection operator; token positions are zero-based offsets.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Formulas/FormulaTokenizerTests.cs covers each token form, the 256-character string error, `R` and `C` as non-names and name-like out-of-grid tokens.

#### T16.20.02 — Parser and syntax tree

- Status: done
- Estimate: M
- Depends on: T16.20.01
- Spec: FR-CHM-300, FR-CHM-303
- Files: src/PowerSharp/Spreadsheet/Formulas/FormulaParser.cs, src/PowerSharp/Spreadsheet/Formulas/FormulaExpression.cs
- Done when: The grammar of spec 16 §6.11.2 builds an immutable `FormulaExpression` tree with the precedence table, left associativity (`-2^2` is 4, `2^3^2` is 64) and the comma rule; `SetFormula` throws `FormulaSyntaxException` with the offset of the first offending character, and for text longer than `MaxFormulaLength`, nesting deeper than `MaxEvaluationDepth` and calls with more than 255 arguments; unchanged formula text is kept verbatim; a loaded formula that does not parse keeps its text and cached value, is treated as unsupported and is reported with PS1620 naming the cell.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Formulas/FormulaParserTests.cs covers precedence, associativity, the comma rule at top level and inside arguments, error offsets and the limits.

#### T16.20.03 — Reference resolution

- Status: done
- Estimate: M
- Depends on: T16.20.02
- Spec: FR-CHM-301
- Files: src/PowerSharp/Spreadsheet/Formulas/ReferenceResolver.cs, src/PowerSharp/Spreadsheet/Formulas/ReferenceValue.cs
- Done when: References resolve to cells and areas: A1 cells, ranges, whole rows and columns (clipped to the used range for evaluation), sheet-qualified and three-dimensional references over consecutive worksheets, intersections (`#NULL!` when empty), unions, `#REF!`, and the chart reference forms of spec 16 §6.11.10 with cells in area order; references into other workbooks are recognised and handed to the external-link resolver of T16.23.06.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Formulas/ReferenceResolverTests.cs covers each form, 3D references after a sheet reorder, empty intersections and the cell order of chart references.

#### T16.20.04 — Defined names

- Status: done
- Estimate: S
- Depends on: T16.20.03
- Spec: FR-CHM-302
- Files: src/PowerSharp/Spreadsheet/Formulas/DefinedNameResolver.cs
- Done when: Names resolve with sheet scope before workbook scope and may hold references, constants or formulas evaluated in the context of the formula cell (relative references are offsets from A1 applied to the formula cell); undefined names give `#NAME?`; macro names (`function` or `xlm` set) are unsupported; workbook-qualified `[0]!Name` works in chart references; names that reach themselves are handed to the cycle detector.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Formulas/DefinedNameTests.cs covers scope precedence, a relative name used in two cells, constants, undefined and macro names and a two-name cycle.

#### T16.20.05 — Future-function prefixes

- Status: done
- Estimate: S
- Depends on: T16.20.02
- Spec: FR-CHM-300
- Files: src/PowerSharp/Spreadsheet/Formulas/FutureFunctionPrefixes.cs, docs/spec/16-charts-model-data.md, docs/standards/README.md
- Done when: `Cell.Formula` shows formulas without `_xlfn.`, `_xlfn._xlws.` and `_xlpm.`; the writer adds each prefix that the stored-as column of spec 16 §6.11.8 lists, whether or not the caller typed it; the stored-as column is verified against the future-function list of the latest [MS-XLSX], the revision recorded and the chapter corrected in the same change.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Formulas/FutureFunctionPrefixTests.cs round-trips every prefixed function of §6.11.8 and LET parameters.

#### T16.20.06 — R1C1 notation

- Status: done
- Estimate: S
- Priority: P1
- Depends on: T16.20.03
- Spec: FR-CHM-314
- Files: src/PowerSharp/Spreadsheet/Formulas/R1C1Formatter.cs, src/PowerSharp/Spreadsheet/Formulas/R1C1Parser.cs
- Done when: `Cell.FormulaR1C1` renders `R2C3`, `R[-1]C[2]`, `R`, `C`, `R2` and `C[1]` relative to the cell with sheet prefixes as in A1; `SetFormulaR1C1` parses R1C1 text, stores its A1 form and throws `FormulaSyntaxException` for a reference outside the grid; files always store A1.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Formulas/R1C1Tests.cs round-trips A1 and R1C1 text for every reference form and covers out-of-grid errors.

#### T16.20.07 — Structural edits and reference rewriting

- Status: done
- Estimate: L
- Depends on: T16.20.04
- Spec: FR-CHM-278, FR-CHM-277, FR-CHM-273
- Files: src/PowerSharp/Spreadsheet/Formulas/ReferenceRewriter.cs, src/PowerSharp/Spreadsheet/Cells/Worksheet.Structure.cs, src/PowerSharp/Spreadsheet/Cells/IWorkbookReferenceHolder.cs
- Done when: `InsertRows`, `DeleteRows`, `InsertColumns` and `DeleteColumns` shift cells, row and column properties and hidden flags, expand shared-formula groups first, and adjust every reference into the shifted area as Excel does in cell formulas, defined names, table ranges, merged, conditional-formatting, data-validation and hyperlink ranges, and the owning chart's references through `IWorkbookReferenceHolder` (so the namespace never references `PowerSharp.Charts`); ranges shrink at their edges and references to removed cells become `#REF!`; sheet renames rewrite sheet-qualified references the same way.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Formulas/ReferenceRewriterTests.cs covers inserts and deletes before, inside and after ranges, edge shrinking, `#REF!` creation, 3D references, shared groups, tables and a fake reference holder standing in for a chart.

#### T16.20.08 — Operators, coercion and comparison

- Status: done
- Estimate: M
- Depends on: T16.20.03
- Spec: FR-CHM-303, FR-CHM-322
- Files: src/PowerSharp/Spreadsheet/Formulas/FormulaEvaluator.cs, src/PowerSharp/Spreadsheet/Formulas/Coercion.cs, src/PowerSharp/Spreadsheet/Formulas/ValueComparer.cs, src/PowerSharp/Spreadsheet/Formulas/TextToNumber.cs
- Done when: The evaluator applies the operators of spec 16 §6.11.2 in IEEE 754 binary64 arithmetic, coerces by the table of §6.11.3 (number to text by §6.11.3.1, text to number by §6.11.7 with `FormatCulture`), compares by §6.11.4 (numbers before text before booleans, equality to 15 significant digits, invariant upper-casing of text), returns the first error met in evaluation order, turns NaN and infinities into `#NUM!` and negative zero into zero, and applies implicit intersection in legacy formulas.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Formulas/FormulaEvaluatorTests.cs covers every operator, each cell of the coercion table, comparison ordering, 15-digit equality and error precedence.

#### T16.20.09 — Names in the evaluator

- Status: done
- Estimate: S
- Depends on: T16.20.04, T16.20.08
- Spec: FR-CHM-302, FR-CHM-303
- Files: src/PowerSharp/Spreadsheet/Formulas/FormulaEvaluator.cs
- Done when: The evaluator evaluates name leaves through `DefinedNameResolver.EvaluateName`, so constant and formula names give their values instead of `#VALUE!` from reference resolution, with cycles reported to the cycle hook (found by T16.20.04, which could not edit the evaluator while T16.20.08 was in progress).
- Tests: tests/PowerSharp.Tests/Spreadsheet/Formulas/FormulaEvaluatorTests.cs covers constant, formula and reference names, sheet scope over workbook scope, and a name cycle.

### S16.21 — Function library: P0, P1, P2 modern-Excel subset, dynamic-array spills, unsupported-function list

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.20
- Spec: FR-CHM-304..313, FR-CHM-903
- Story: As a data-report developer, I want the functions chart workbooks use evaluated as Excel evaluates them and every other function handled safely, so that recalculated charts show Excel's values and nothing in a workbook can reach outside the process.
- Acceptance criteria:
  1. Every function of spec 16 §6.11.8 evaluates as its table defines, with at least three test cases each.
  2. Unsupported functions give `#NAME?` only when no cached value exists, are reported with PS1610 once per function and workbook, and never overwrite chart caches.
  3. No function performs I/O, network access, process creation or code execution, or reads the clock other than through `TimeProvider`.

#### T16.21.01 — Function table, argument helpers and unsupported functions

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-CHM-313, FR-CHM-903
- Files: src/PowerSharp/Spreadsheet/Functions/FunctionTable.cs, src/PowerSharp/Spreadsheet/Functions/AggregateArguments.cs, src/PowerSharp/Spreadsheet/Functions/Criteria.cs, src/PowerSharp/Spreadsheet/Functions/UnsupportedFunctions.cs
- Done when: Functions dispatch through a static table indexed by function ID (no reflection) with argument counts and lazy-argument flags; helpers implement the aggregate-argument rules of spec 16 §6.11.5 and the criteria rules of §6.11.6 (operator prefixes, numeric and date operands, wildcards escaped by `~`, blank criteria, top-left alignment); a function outside the table, every entry of §6.11.9 included, evaluates to `#NAME?` only when its cell has no cached value and keeps the cached value otherwise, and is recorded for the recalculation result and reported once per function and workbook with PS1610.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Functions/FunctionTableTests.cs covers dispatch, argument-count errors, each aggregate-argument and criteria rule, and unsupported functions with and without cached values.

#### T16.21.02 — P0 functions

- Status: done
- Estimate: M
- Depends on: T16.21.01
- Spec: FR-CHM-304
- Files: src/PowerSharp/Spreadsheet/Functions/CoreFunctions.cs
- Done when: SUM, AVERAGE, MIN, MAX, COUNT, COUNTA, IF, AND, OR, NOT, ROUND, ABS, CONCAT, CONCATENATE, TRUE and FALSE evaluate as the P0 table of spec 16 §6.11.8 defines, including values reached through references versus direct arguments, lazy IF branches, ROUND on the 15-significant-digit decimal value (`ROUND(2.675,2)` is 2.68) and the 32,767-code-unit text limit.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Functions/CoreFunctionTests.cs with at least three cases per function, error cases included.

#### T16.21.03 — P1 math and statistical functions

- Status: done
- Estimate: L
- Priority: P1
- Depends on: T16.21.02
- Spec: FR-CHM-305, FR-CHM-307
- Files: src/PowerSharp/Spreadsheet/Functions/MathFunctions.cs, src/PowerSharp/Spreadsheet/Functions/StatisticalFunctions.cs
- Done when: The 17 P1 math functions and the 15 P1 statistical functions evaluate as their tables define, with `#NUM!` for invalid domains, `#DIV/0!` for division by zero and too few values, two-pass variances and PERCENTILE.INC interpolation; RAND and RANDBETWEEN draw from the evaluation context's random source, which T16.22.05 implements.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Functions/MathFunctionTests.cs and tests/PowerSharp.Tests/Spreadsheet/Functions/StatisticalFunctionTests.cs with at least three cases per function, including domain errors, a fake random source and non-integer k for LARGE and SMALL.

#### T16.21.04 — P1 conditional functions

- Status: done
- Estimate: M
- Priority: P1
- Depends on: T16.21.02
- Spec: FR-CHM-306
- Files: src/PowerSharp/Spreadsheet/Functions/ConditionalFunctions.cs
- Done when: SUMIF, SUMIFS, COUNTIF, COUNTIFS, AVERAGEIF, AVERAGEIFS and COUNTBLANK match cells through the criteria helpers, return `#VALUE!` for differently shaped ranges in the IFS forms, size SUMIF and AVERAGEIF sum ranges from their top-left cell, and return `#DIV/0!` for averages without matches.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Functions/ConditionalFunctionTests.cs with at least three cases per function covering operators, wildcards, dates, blanks and shape errors.

#### T16.21.05 — P1 text, logical and information functions

- Status: done
- Estimate: M
- Priority: P1
- Depends on: T16.21.02, T16.24.03
- Spec: FR-CHM-308
- Files: src/PowerSharp/Spreadsheet/Functions/TextFunctions.cs, src/PowerSharp/Spreadsheet/Functions/InformationFunctions.cs
- Done when: The 23 functions evaluate as their tables define, counting UTF-16 code units, mapping case invariantly, formatting TEXT through the number-format engine in Cell mode with `FormatCulture` and the invariant token set, converting VALUE by the text-to-number rules, evaluating IFERROR and IFNA lazily and giving `#VALUE!` for results over 32,767 code units.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Functions/TextFunctionTests.cs and tests/PowerSharp.Tests/Spreadsheet/Functions/InformationFunctionTests.cs with at least three cases per function.

#### T16.21.06 — P1 date and time functions

- Status: done
- Estimate: M
- Priority: P1
- Depends on: T16.21.02, T16.24.05
- Spec: FR-CHM-309
- Files: src/PowerSharp/Spreadsheet/Functions/DateTimeFunctions.cs
- Done when: DATE, TIME, YEAR, MONTH, DAY, HOUR, MINUTE, SECOND, EDATE, EOMONTH, WEEKDAY, TODAY and NOW evaluate on serials of the workbook's date system by spec 16 §6.11.8 and §6.14 (serial 0 is 1900-01-00 and serial 60 is 1900-02-29; years 0 to 1899 get 1900 added; months and days roll over; time parts round to the nearest second); TODAY and NOW read the time source of the evaluation context and are flagged volatile.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Functions/DateTimeFunctionTests.cs covers both date systems, February 1900, roll-overs, every WEEKDAY return type and a fixed time source.

#### T16.21.07 — P1 lookup and reference functions

- Status: done
- Estimate: M
- Priority: P1
- Depends on: T16.21.02
- Spec: FR-CHM-310
- Files: src/PowerSharp/Spreadsheet/Functions/LookupFunctions.cs
- Done when: INDEX (returning a reference for reference arguments, so `A1:INDEX(A:A,10)` works), MATCH, VLOOKUP, HLOOKUP, CHOOSE (lazy), ROW, COLUMN, ROWS and COLUMNS evaluate as their tables define, approximate matching using binary search with deterministic results on unsorted data.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Functions/LookupFunctionTests.cs with at least three cases per function, including unsorted approximate lookups and reference results.

#### T16.21.08 — P2 modern-Excel functions and array evaluation

- Status: done
- Estimate: L
- Priority: P2
- Depends on: T16.21.04, T16.21.07
- Spec: FR-CHM-311, FR-CHM-312
- Files: src/PowerSharp/Spreadsheet/Functions/ModernFunctions.cs, src/PowerSharp/Spreadsheet/Formulas/ArrayEvaluation.cs, src/PowerSharp/Spreadsheet/Formulas/StructuredReferences.cs
- Done when: XLOOKUP, XMATCH, IFS, SWITCH, MAXIFS, MINIFS, TEXTJOIN, LET (with `_xlpm.` names), SEQUENCE, FILTER, SORT and UNIQUE evaluate as their table defines and return arrays; dynamic-array formulas lift operators and scalar functions element-wise with broadcasting and `#N/A` padding; `@` (`_xlfn.SINGLE`) applies implicit intersection; `#CALC!` marks empty array results; structured references resolve to their table's ranges (`[#All]`, `[#Data]`, `[#Headers]`, `[#Totals]`, `[#This Row]` and column ranges); spilling is T16.22.06.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Functions/ModernFunctionTests.cs with at least three cases per function, plus array lifting, broadcasting and structured-reference cases.

### S16.22 — Recalculation, dependency graph, errors and circular references

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.21
- Spec: FR-CHM-320..327, TR-CHM-012
- Story: As a data-report developer, I want workbook formulas recalculated incrementally, deterministically and safely, so that charts reflect edited data, cycles are reported precisely and nothing changes when a calculation fails.
- Acceptance criteria:
  1. Full and incremental recalculation give identical values in topological order in every calculation mode.
  2. Circular references are found before any value is written: with `ThrowOnCircularReference` the exception carries one cycle, otherwise PS1611 is reported and every other cell evaluates.
  3. Cancellation or an exception leaves every value as it was, and results are identical for identical workbooks and options.

#### T16.22.01 — Dependency graph

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-CHM-320
- Files: src/PowerSharp/Spreadsheet/Calculation/DependencyGraph.cs, src/PowerSharp/Spreadsheet/Calculation/RangeIntervalIndex.cs
- Done when: Nodes are formula cells, defined names and dynamic-array anchors; precedents are found statically in the syntax tree (cells, ranges, whole rows and columns, 3D areas, names, structured references through current table ranges, spill references through their anchors, and every reference argument of reference-returning expressions); single cells are indexed in a hash map and ranges per worksheet in an interval structure, so a whole-column reference costs one entry; the graph is built on first use and updated per formula edit and structural edit.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Calculation/DependencyGraphTests.cs covers the dependants of a cell inside a whole-column range, edge updates after formula edits and the memory used by a 1,048,576-row column reference.

#### T16.22.02 — Calculation modes and dirty marking

- Status: done
- Estimate: S
- Depends on: T16.22.01
- Spec: FR-CHM-320
- Files: src/PowerSharp/Spreadsheet/Calculation/DirtyTracker.cs, src/PowerSharp/Spreadsheet/Calculation/CalculationModes.cs
- Done when: Value and formula edits mark the cell changed and every transitive dependant dirty by a breadth-first walk that visits each node once; table resizes, sheet renames and name changes dirty the formulas that refer to them; `Manual`, `OnRefresh` and `OnEdit` evaluate as the table of spec 16 §6.12.1 states; a formula cell without a cached value is evaluated on first read, except in Manual mode where it reads as empty.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Calculation/CalculationModeTests.cs covers each mode, first-read evaluation and the dirty sets after each kind of edit.

#### T16.22.03 — Recalculation algorithm and results

- Status: done
- Estimate: L
- Depends on: T16.22.02
- Spec: FR-CHM-320, FR-CHM-325, FR-CHM-326
- Files: src/PowerSharp/Spreadsheet/Calculation/Recalculator.cs, src/PowerSharp/Spreadsheet/Calculation/RecalculationOptions.cs, src/PowerSharp/Spreadsheet/Calculation/RecalculationResult.cs
- Done when: `ChartWorkbook.Recalculate` and `Cell.Calculate` follow the nine steps of spec 16 §6.12.4 (collect and sort the set; Tarjan's algorithm with an explicit stack in the specified order; components evaluated into a pending buffer; follow-up passes for spill changes; cancellation checks and progress every 1,024 evaluations; commit only on completion; covered chart caches marked stale through the workbook change listener); chain length is bounded only by `MaxCells` and nesting by `MaxEvaluationDepth`; `RecalculationResult` holds the counts, at most 1,000 changed references in sheet, row and column order with a truncation flag, the cycles and the unsupported functions, identical for identical inputs; the recalculator registers as the workbook calculation service that data edits (T16.17.01) and refresh use.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Calculation/RecalculatorTests.cs covers ordering, incremental and full equality, a 100,000-cell chain without stack overflow, cancellation leaving values unchanged, a data-API edit recalculating its dependants and result determinism.

#### T16.22.04 — Circular references and cycle reporting

- Status: done
- Estimate: M
- Depends on: T16.22.03
- Spec: FR-CHM-321
- Files: src/PowerSharp/Spreadsheet/Calculation/CycleReporter.cs
- Done when: Strongly connected components with more than one node and self-referencing cells are cycles; with `ThrowOnCircularReference` recalculation throws `FormulaCircularReferenceException` before evaluating, carrying one cycle chosen and rotated by spec 16 §6.12.5 as worksheet-qualified A1 references and names; otherwise PS1611 is reported once per cycle, the cells of the cycle keep their cached values (0 when none) and every other cell evaluates; a workbook requesting iterative calculation is treated the same way.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Calculation/CycleTests.cs covers a self-reference, two- and five-cell cycles, a cycle through a defined name, cycle rotation, both settings and the cached-value fallback.

#### T16.22.05 — Volatile functions and the random generator

- Status: done
- Estimate: S
- Priority: P1
- Depends on: T16.22.03
- Spec: FR-CHM-324
- Files: src/PowerSharp/Spreadsheet/Calculation/VolatileContext.cs, src/PowerSharp/Spreadsheet/Calculation/CounterRandom.cs
- Done when: TODAY and NOW read `RecalculationOptions.Time`, else the `TimeProvider` of the load or create options, through `GetLocalNow()`; RAND and RANDBETWEEN draw from the counter-based SplitMix64 generator of spec 16 §6.12.6 keyed by `RandomSeed`, worksheet, row, column and call position, so results do not depend on evaluation order; volatile cells and their dependants keep their cached values unless `RecalculateVolatileFunctions` or `IncludeVolatile` is set, so by default no clock is read (the proposed default of open question 7).
- Tests: tests/PowerSharp.Tests/Spreadsheet/Calculation/VolatileTests.cs uses a fake `TimeProvider` that fails when read by default, fixed seeds with known outputs, and equal RAND values for full and incremental recalculation.

#### T16.22.06 — Spill algorithm and dynamic-array anchors

- Status: done
- Estimate: M
- Priority: P2
- Depends on: T16.22.03
- Spec: FR-CHM-312
- Files: src/PowerSharp/Spreadsheet/Calculation/SpillEngine.cs
- Done when: Dynamic-array anchors spill by spec 16 §6.12.8 (1 × 1 results stay in the anchor; `#SPILL!` past the sheet edge or over values, other spill ranges, tables and merged ranges; cells of the previous spill range emptied; a direct edit of a spilled cell blocking at the next recalculation); spill references `A1#` (`_xlfn.ANCHORARRAY`) resolve to current spill ranges in formulas, names and chart references; follow-up passes stop after the anchor count plus one with remaining changes set to `#SPILL!`; `SetFormula` creates a dynamic-array formula when the result has more than one cell.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Calculation/SpillTests.cs covers each blocking case, shrinking and growing spills, chained anchors and chart references to spill ranges.

#### T16.22.07 — Evaluation trace

- Status: done
- Estimate: S
- Priority: P2
- Depends on: T16.22.03
- Spec: FR-CHM-327
- Files: src/PowerSharp/Spreadsheet/Calculation/EvaluationTracer.cs
- Done when: `Cell.Explain` evaluates on a snapshot of the committed values without writing anything and returns an `EvaluationTrace` of steps in evaluation order with text, value, reference, function and kind (constant, reference, range, name, operator, function, kept cached value, error origin, spill), bounded by `MaxSteps`, `MaxDepth` and `MaxRangeValues` with `Truncated` set, and deterministic.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Calculation/EvaluationTraceTests.cs covers a nested formula, an error origin, an unsupported function keeping its cached value, truncation and unchanged values.

#### T16.22.08 — Error model and exception policy

- Status: done
- Estimate: S
- Depends on: T16.22.04
- Spec: FR-CHM-322, FR-CHM-323, TR-CHM-012
- Files: src/PowerSharp/Spreadsheet/Calculation/ErrorPolicy.cs, tests/PowerSharp.Tests/Spreadsheet/Calculation/RecalculationScenarioTests.cs
- Done when: Evaluation produces and propagates the nine producible error values with their file literals and keeps `#GETTING_DATA` without producing it; exceptions are thrown only for caller errors and under the circular-reference policy, every other problem in a loaded file being reported as a diagnostic; the TR-CHM-012 scenario suite (dependency ordering, incremental updates, both circular settings, volatile functions with a fixed `TimeProvider`, determinism) passes.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Calculation/RecalculationScenarioTests.cs, plus an audit test that loads every fixture workbook and asserts that no exception escapes.

### S16.23 — Cache refresh, workbook recovery and external workbooks

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.22, S16.07, S05.04
- Spec: FR-CHM-340..348, FR-CHM-902
- Story: As a data-report developer, I want chart caches refreshed from cells, workbooks recovered from caches when they are missing or not editable, and linked workbooks reached only through a resolver, so that charts always show consistent data without unexpected file or network access.
- Acceptance criteria:
  1. `Refresh` rewrites every reference's cache from cells as spec 16 §6.9 and §6.15 state, matching PowerPoint's caches for the same data (TR-CHM-015).
  2. Stale caches are refreshed at save by default and reported with PS1612 otherwise, and saving never loads a workbook that was never loaded.
  3. Missing, corrupt and non-editable workbooks are recovered from caches with PS1607 or PS1608, and the original bytes are kept unless the chart data was edited.
  4. External workbooks are reached only through `IResourceResolver`, with PS1609 when resolution is denied, and are read-only until embedded.

#### T16.23.01 — Cache observations for hidden cells, blanks and errors

- Status: todo
- Estimate: S
- Depends on: none
- Spec: TR-CHM-015, FR-CHM-341
- Files: corpus/charts/refresh/manifest.json, corpus/charts/refresh/README.md, docs/notes/chart-observations.md, docs/spec/16-charts-model-data.md
- Done when: Team-created PowerPoint files record the caches PowerPoint writes after data edits with hidden rows and columns (`PlotVisibleOnly` true and false), blanks, text in number ranges, `#N/A` and other errors, multi-level categories and chartEx dimensions; open questions 1 and 2 are answered in the notes, and spec 16 §6.15 is updated in the same change.
- Tests: tests/PowerSharp.Conformance/Charts/Data/RefreshManifestTests.cs asserts that every fixture records its cells and the cache PowerPoint wrote; T16.23.02 compares its refresh output with them.

#### T16.23.02 — Cache refresh engine

- Status: todo
- Estimate: M
- Depends on: T16.23.01, T16.17.01, T16.20.03, T16.24.03
- Spec: FR-CHM-340, FR-CHM-341
- Files: src/PowerSharp/Charts/Data/ChartRefresher.cs, src/PowerSharp/Charts/Data/ChartRefreshOptions.cs, src/PowerSharp/Charts/Data/ChartRefreshResult.cs
- Done when: `ChartData.Refresh` recalculates as `Calculation` requires, then rewrites the cache of every reference (series names, title and label text, categories, values, X and Y values, bubble sizes, chartEx dimensions, custom error values, label ranges) with `ptCount` equal to the cells covered and one point per cell that yields a point by spec 16 §6.15 as T16.23.01 settled it, numbers in the shortest invariant form, the first cell's format code (General when none) with point codes where they differ, string caches formatted in Cell mode with `FormatCulture`, multi-level categories as one level per column or row with group labels at the first leaf they span, and `c:numRef` or `c:strRef` by content; cells that use unsupported functions keep the existing point; it sets `IsCacheStale` false and increments the version once.
- Tests: tests/PowerSharp.Tests/Charts/Data/ChartRefreshTests.cs covers each dimension kind, format codes, multi-level levels, hidden rows with `PlotVisibleOnly` both ways, errors, unsupported-function cells and one version increment; tests/PowerSharp.Conformance/Charts/Data/RefreshObservationTests.cs compares the output with the T16.23.01 caches.

#### T16.23.03 — Stale caches and save-time refresh

- Status: todo
- Estimate: S
- Depends on: T16.23.02, T16.06.05
- Spec: FR-CHM-342, FR-CHM-065
- Files: src/PowerSharp/Charts/Data/StaleCacheTracker.cs, src/PowerSharp/Formats/Pptx/Charts/ChartSaveRefresh.cs
- Done when: Edits of covered cells outside the data API, recalculation changes and `Clear` mark the covering references stale through the workbook change listener; at save, with `RefreshStaleCaches` true each chart with stale caches is refreshed before it is written (making its part dirty), and with false the caches are written as they are with PS1612 once per chart; saving never loads a workbook that was never loaded.
- Tests: tests/PowerSharp.Tests/Charts/Data/StaleCacheTests.cs covers each staleness source, both option values, the PS1612 count and a blob-store counter that stays at zero for unloaded workbooks.

#### T16.23.04 — Workbook recovery from caches

- Status: todo
- Estimate: M
- Depends on: T16.23.02, T16.19.07, T16.17.02
- Spec: FR-CHM-343, FR-CHM-255
- Files: src/PowerSharp/Charts/Data/WorkbookRecovery.cs
- Done when: When `GetWorkbook`, a data edit or `Refresh` needs cells and the workbook is missing or unreadable (PS1607) or not editable (Xlsb, LegacyBiff or an encrypted package; PS1608), and `RecoverWorkbookFromCache` is true, a new Xlsx is built by the five steps of spec 16 §6.9 (cache values and format codes written to the cells the references name, sheets created by name, unparseable references laid out by §6.8 and rewritten, literals laid out by §6.8); the recovered workbook replaces the original payload only when chart data was edited; with the option false the call throws `ChartWorkbookException`; `ChartData.CreateWorkbookFromCaches` builds a workbook for literal-only charts the same way; a `Recovered` flag is exposed for DeckView Full; the proposed default of open question 11 applies until the owner decides.
- Tests: tests/PowerSharp.Tests/Charts/Data/WorkbookRecoveryTests.cs covers missing, corrupt, Xlsb, legacy and encrypted workbooks, multi-sheet references, unparseable references, the keep-original rule and the option off; fixtures corpus/charts/mapping/externaldata/{legacy-ole-workbook.pptx, missing-workbook-target.pptx} and corpus/charts/workbooks/xlsb-binary.xlsb.

#### T16.23.05 — External workbooks through the resource resolver

- Status: todo
- Estimate: M
- Priority: P1
- Depends on: T16.23.02
- Spec: FR-CHM-344, FR-CHM-345, FR-CHM-902
- Files: src/PowerSharp/Charts/Data/ExternalWorkbookLink.cs, src/PowerSharp/Charts/Data/ExternalWorkbookLinkOptions.cs
- Done when: The cells of an external workbook are read only through the S05.04 `IResourceResolver` (kind Workbook, purpose Operation, the chart part as source); denial or failure (the default resolver denies) keeps the caches with PS1609 once per chart; `AutoUpdate` never triggers resolution at load; a resolved linked workbook is read-only, cell edits throwing `ChartWorkbookException` until `EmbedWorkbook`; `LinkExternalWorkbook(target, options)` replaces the embedded workbook with a link written as given, keeps the references, sets `AutoUpdate`, and refreshes the caches when `UpdateChartData` is true, reporting PS1609 when the target cannot be resolved.
- Tests: tests/PowerSharp.Tests/Charts/Data/ExternalWorkbookTests.cs uses recording and denying resolvers to assert call arguments, the PS1609 path and read-only edits, and asserts that no file or network API is used.

#### T16.23.06 — External-link values in formulas

- Status: todo
- Estimate: S
- Priority: P1
- Depends on: T16.20.03
- Spec: FR-CHM-346
- Files: src/PowerSharp/Spreadsheet/Formulas/ExternalLinkResolver.cs, src/PowerSharp/Spreadsheet/Package/ExternalLinkReader.cs
- Done when: Formulas that reference another workbook (`[n]Sheet1!A1` and external names) evaluate from the cached `x:sheetDataSet` values of the external-link part, giving `#REF!` when a value is missing; DDE and OLE links are unsupported (PS1610) and keep their cached values; nothing is resolved, and external-link parts stay unchanged.
- Tests: tests/PowerSharp.Tests/Spreadsheet/Formulas/ExternalLinkTests.cs; fixtures corpus/charts/workbooks/{external-link-cached.xlsx, external-name.xlsx, dde-link.xlsx}.

#### T16.23.07 — Embed, replace and copy workbooks

- Status: todo
- Estimate: S
- Depends on: T16.23.04, T16.23.05
- Spec: FR-CHM-347
- Files: src/PowerSharp/Charts/Data/ChartData.Workbooks.cs
- Done when: `EmbedWorkbook` does nothing for an embedded workbook, embeds the bytes the resolver returns unchanged for a linked one, and otherwise embeds a recovered workbook with PS1609; `ReplaceWorkbook(source, refreshCaches)` accepts only Xlsx, Xlsm, Xltx and Xltm (`UnsupportedFormatException` otherwise), stores the bytes in the blob store under the package limits, removes any link, and refreshes the caches (references that no longer resolve yield no points) or marks them stale; `CopyWorkbookTo` writes the original bytes of an unmodified workbook and the writer's output otherwise.
- Tests: tests/PowerSharp.Tests/Charts/Data/WorkbookReplacementTests.cs covers each method and format, the refresh flag and byte identity of copies.

#### T16.23.08 — Date-system agreement

- Status: todo
- Estimate: XS
- Depends on: T16.23.02
- Spec: FR-CHM-348
- Files: src/PowerSharp/Charts/Data/DateSystemSync.cs
- Done when: Setting `Chart.Date1904` or `ChartWorkbook.DateSystem` sets both without changing stored serials; a mismatch found at load is reported with PS1613; caches are read with the chart's flag until the first refresh, which sets the chart's flag to the workbook's date system.
- Tests: tests/PowerSharp.Tests/Charts/Data/DateSystemSyncTests.cs; fixture corpus/charts/workbooks/date1904-mismatch.pptx.

### S16.24 — Excel-compatible number-format engine and date systems

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S04.01
- Spec: FR-CHM-360..372, FR-CHM-909, IR-CHM-006, TR-CHM-013
- Story: As the chart renderer, the workbook and DeckView, I want one pure, culture-invariant number-format engine that formats values as Excel does, so that labels, axes, caches and summaries show the same text everywhere without ICU.
- Acceptance criteria:
  1. `NumberFormatCode.Parse` never throws, and invalid codes format as General with `Errors` set.
  2. At least 2,000 Excel-produced pairs pass across sections, conditions, colors, both date systems, elapsed times, fractions, scientific notation and both General modes (TR-CHM-013).
  3. Formatting is pure, thread-safe, independent of the host culture and time zone, and allocation-free through `TryFormat`.

#### T16.24.01 — Format-code parser, classification and conformance pairs

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-CHM-360, FR-CHM-361, FR-CHM-909, TR-CHM-013
- Files: src/PowerSharp/Spreadsheet/NumberFormats/NumberFormatCode.cs, src/PowerSharp/Spreadsheet/NumberFormats/NumberFormatParser.cs, src/PowerSharp/Spreadsheet/NumberFormats/NumberFormatSection.cs, tests/PowerSharp.Tests/Spreadsheet/NumberFormats/FormatPairs.cs, corpus/charts/numfmt/README.md
- Done when: A code splits into at most four sections outside quotes, brackets and escapes, with the tokens of spec 16 §6.13.1 (literals, escapes, `_x`, `*x` emitting nothing, `@`, `General`, colors, conditions, locale tags, lenient letters) and the replacements for unsupported tokens; invalid codes (more than four sections, an unclosed quote or bracket, an unknown bracket token, a condition in the text section, `@` mixed with digits or dates, `E+` without digits, more than 255 characters) parse as General with `Errors`; classification follows §6.13.2; parsed codes are cached by text in a thread-safe bounded cache; the pair-file format (code, value, date system, culture, mode, expected text, source workbook) and its loader exist, with pairs exported from team-created Excel workbooks into `corpus/charts/numfmt/`.
- Tests: tests/PowerSharp.Tests/Spreadsheet/NumberFormats/NumberFormatParserTests.cs covers each token, every invalid case, classification and concurrent use of the cache.

#### T16.24.02 — Decimal rounding and General modes

- Status: done
- Estimate: M
- Depends on: T16.24.01
- Spec: FR-CHM-366, FR-CHM-367
- Files: src/PowerSharp/Spreadsheet/NumberFormats/DecimalDigits.cs, src/PowerSharp/Spreadsheet/NumberFormats/GeneralFormatter.cs
- Done when: Values round on their exact decimal expansion, half away from zero, to 15 significant digits and then to the displayed precision with decimal digit arithmetic (1.005 with `0.00` gives `1.01`, 0.285 gives `0.29`); negative zero shows as zero, and a negative value that rounds to zero keeps its sign; General shows text unchanged, booleans as TRUE and FALSE and errors as their literals, and numbers in Chart mode (at most 10 significant digits, fixed notation for −5 ≤ e ≤ 9) and Cell mode (the 11-character rule), with the thresholds calibrated against Excel cells and PowerPoint chart labels (open question 13).
- Tests: tests/PowerSharp.Tests/Spreadsheet/NumberFormats/RoundingAndGeneralTests.cs, plus at least 300 General and rounding pairs.

#### T16.24.03 — Section selection, numeric sections, colors and formatter API

- Status: done
- Estimate: M
- Depends on: T16.24.02
- Spec: FR-CHM-362, FR-CHM-371, IR-CHM-006
- Files: src/PowerSharp/Spreadsheet/NumberFormats/NumberFormatter.cs, src/PowerSharp/Spreadsheet/NumberFormats/NumericSectionFormatter.cs, src/PowerSharp/Spreadsheet/NumberFormats/SectionSelector.cs, src/PowerSharp/Spreadsheet/NumberFormats/NumberFormatColor.cs
- Done when: Sections are selected by spec 16 §6.13.3 (implicit sign handling, conditions, `Overflow` when no section applies); numeric sections implement §6.13.4 (the placeholders `0`, `#` and `?`, the decimal point always emitted, grouping, scaling commas, percent, digits distributed across literals); colors map to `NumberFormatColor` with the default and workbook palettes; `NumberFormatter.Format` for `double`, `CellValue` and `ChartValue` and the span-based `TryFormat` overloads return `FormattedValue` with text, color, `IsNumber` and `Overflow`, purely and thread-safely.
- Tests: tests/PowerSharp.Tests/Spreadsheet/NumberFormats/NumericFormatTests.cs, at least 600 numeric, section and color pairs, and an allocation test for `TryFormat`.

#### T16.24.04 — Scientific notation and fractions

- Status: done
- Estimate: M
- Priority: P1
- Depends on: T16.24.03
- Spec: FR-CHM-363, FR-CHM-364
- Files: src/PowerSharp/Spreadsheet/NumberFormats/ScientificFormatter.cs, src/PowerSharp/Spreadsheet/NumberFormats/FractionFormatter.cs
- Done when: Scientific codes follow spec 16 §6.13.5 (exponent from the integer placeholders, engineering multiples for `#` and `?`, one recomputation after a carry, exponent digits and signs by the letter's case) and fraction codes §6.13.6 (fixed denominators; best rational approximation by convergents and semiconvergents with the smaller denominator on ties; carry into the whole part; padding with `?` and `0`; zero layouts).
- Tests: tests/PowerSharp.Tests/Spreadsheet/NumberFormats/ScientificAndFractionTests.cs, plus at least 300 pairs.

#### T16.24.05 — Date systems and serials

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-CHM-365, FR-CHM-276
- Files: src/PowerSharp/Spreadsheet/NumberFormats/DateSerial.cs, src/PowerSharp/Spreadsheet/NumberFormats/SerialDateParts.cs
- Done when: `DateSerial` converts between serials and calendar dates in the 1900 system (serial 0 as 1900-01-00, serial 60 as 1900-02-29, limit 2,958,466) and the 1904 system (limit 2,957,004), converts times as day fractions with millisecond rounding and day carry, computes weekdays as Excel does, and converts to and from `DateTime`, `DateOnly` and `TimeOnly` using clock components without time-zone conversion (`ArgumentOutOfRangeException` for dates without a serial; the Try methods return false for the two fictitious days and out-of-range serials); nothing reads the host culture or time zone.
- Tests: tests/PowerSharp.Tests/Spreadsheet/NumberFormats/DateSerialTests.cs covers the boundaries of both systems, the 1,462-day relation, the two fictitious days, weekday numbering before 1900-03-01 and round trips of random dates from a fixed seed.

#### T16.24.06 — Date and time sections

- Status: done
- Estimate: M
- Depends on: T16.24.03, T16.24.05
- Spec: FR-CHM-365
- Files: src/PowerSharp/Spreadsheet/NumberFormats/DateTimeSectionFormatter.cs
- Done when: Date and time tokens format by spec 16 §6.13.9 (years, months, the minutes disambiguation, days, hours with 12-hour designators, seconds, fractional seconds, `AM/PM` and `A/P`, elapsed `[h]`, `[m]` and `[s]`), rounding to the smallest displayed unit with carry, with names from `NumberFormatCulture`, serials read in the context's date system and `Overflow` set for serials outside it.
- Tests: tests/PowerSharp.Tests/Spreadsheet/NumberFormats/DateTimeFormatTests.cs, plus at least 500 date and time pairs across both date systems.

#### T16.24.07 — Built-in formats, Invariant culture and FromCultureInfo

- Status: done
- Estimate: M
- Depends on: T16.24.06
- Spec: FR-CHM-368, FR-CHM-369
- Files: src/PowerSharp/Spreadsheet/NumberFormats/BuiltInNumberFormats.cs, src/PowerSharp/Spreadsheet/NumberFormats/NumberFormatCulture.cs
- Done when: `BuiltInNumberFormats.GetCode` returns the codes of spec 16 §6.13.11 (fixed codes for IDs 0–4, 9–13, 15–21, 37–40 and 45–49; culture codes for 5–8, 14, 22 and 41–44; culture-defined codes for 27–36 and 50–81; null otherwise); `NumberFormatCulture.Invariant` holds the en-US values of §6.13.12 and is the default of every option that holds a culture; `FromCultureInfo` is the only member that reads a `CultureInfo` and converts .NET date and currency patterns to format tokens; no engine code reads the host culture or time zone, enforced by the banned-API analyzer.
- Tests: tests/PowerSharp.Tests/Spreadsheet/NumberFormats/BuiltInFormatTests.cs covers every ID and the conversion of the de-DE, ja-JP and en-GB `CultureInfo` patterns, and a run under a non-invariant host culture gives identical output.

#### T16.24.08 — Locale tags and culture tables

- Status: done
- Estimate: M
- Priority: P1
- Depends on: T16.24.07
- Spec: FR-CHM-370, FR-CHM-372
- Files: src/PowerSharp/Spreadsheet/NumberFormats/LocaleTags.cs, src/PowerSharp/Spreadsheet/NumberFormats/CultureTables.cs, src/PowerSharp/Spreadsheet/NumberFormats/CultureTables.Data.cs, THIRD-PARTY-NOTICES.md
- Done when: `[$sym-LCID]`, `[$sym]` and `[$-LCID]` tags insert symbols and select names from the LCID table of spec 16 §6.13.12 (high bits ignored, unlisted LCIDs using the context culture), and `[$-F800]`, `[$-F400]` and their `x-sysdate` and `x-systime` forms expand to the long date and time patterns; `FromLanguageTag` and `FromLcid` return team-authored tables for the listed languages compiled from Unicode CLDR data with the licence recorded per ADR-0009 (unknown tags return Invariant), so applications running with `InvariantGlobalization` format names correctly.
- Tests: tests/PowerSharp.Tests/Spreadsheet/NumberFormats/LocaleTagTests.cs, at least 300 locale pairs and a test run with `InvariantGlobalization` enabled.

### S16.25 — Chart operations (AI surface)

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S38.01, S38.03, S16.16, S16.17, S16.18, S16.23
- Spec: FR-CHM-427..431, FR-CHM-435, FR-CHM-436, TR-CHM-019
- Story: As an AI agent, I want every chart capability of the typed API available as validated, atomic operations with precise errors, so that I can create and edit charts reliably through JSON.
- Acceptance criteria:
  1. Every operation of spec 16 §12.3 has a JSON schema, a validator and an applier registered with the operations engine (FR-CHM-427).
  2. Each operation has tests for a valid apply, each validation error, a dry run and a rollback (TR-CHM-019).
  3. Typed chart APIs and operations produce identical models, and a batch applied twice gives byte-identical chart and workbook parts.

#### T16.25.01 — Chart operation module and error catalog

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-CHM-430, FR-CHM-431, FR-AIX-091
- Files: src/PowerSharp/Agent/Operations/Charts/ChartOperationModule.cs, src/PowerSharp/Agent/Operations/Charts/ChartErrorCodes.cs, src/PowerSharp/Agent/Operations/Charts/ChartOperationChecks.cs, docs/agents/codes/PSA16xx.md
- Done when: `ChartOperationModule` registers the chart operations with the S38.03 registry; PSA1601 to PSA1621 have templates, hints and catalog entries with remediation text, and errors carry a JSON Pointer, expected and found values; shared checks resolve chart, series, point, axis and label targets, apply the `expectValue` and `expectText` guards (PSA3802) and map model exceptions (`ChartCombinationException`, `FormulaSyntaxException`, `InvalidCellReferenceException`, `ResourceLimitExceededException` and the others) to PSA codes.
- Tests: tests/PowerSharp.Tests/Agent/Charts/ChartErrorCatalogTests.cs asserts one catalog entry per code and each exception-to-code mapping.

#### T16.25.02 — Creation and data operations

- Status: todo
- Estimate: L
- Depends on: T16.25.01
- Spec: FR-CHM-427, FR-CHM-428, FR-CHM-429, FR-CHM-430
- Files: src/PowerSharp/Agent/Operations/Charts/AddChartOperation.cs, src/PowerSharp/Agent/Operations/Charts/SetChartDataOperation.cs, src/PowerSharp/Agent/Operations/Charts/SetPointValueOperation.cs, src/PowerSharp/Agent/Operations/Charts/SeriesOperations.cs
- Done when: `addChart` (inline `data`, type names, title, legend, style, palette, data labels, number format, alt text), `setChartData` (replace all or `seriesUpdates`, `matchSeriesBy` position or name, `removeExtraSeries`), `setPointValue` (with the `expectValue` guard), `addSeries`, `deleteSeries` and `moveSeries` validate the parameter ranges and data shapes of spec 16 §12.3 (1 to 255 series, stock 3 or 4, bubble sizes, scatter X values, hierarchy levels and sizes) with their PSA codes, apply through `ChartDataEditor` and `ChartFactory`, and return the refs of the frame, the chart and each series; the `csv`, `json` and `tableRef` sources and the `auto` type are added by T16.28.06 and T16.27.06.
- Tests: tests/PowerSharp.Tests/Agent/Charts/ChartDataOperationTests.cs uses the S38.03 operation test kit for a valid apply, every listed error, a dry run and a rollback per operation.

#### T16.25.03 — Type operations

- Status: todo
- Estimate: S
- Depends on: T16.25.01
- Spec: FR-CHM-427
- Files: src/PowerSharp/Agent/Operations/Charts/SetChartTypeOperation.cs, src/PowerSharp/Agent/Operations/Charts/SetSeriesTypeOperation.cs
- Done when: `setChartType` (`type`, `keepFormatting`) and `setSeriesType` (`type`, `axisGroup`) validate type names (PSA1601 with close names), combination rules (PSA1603 naming the rule and the conflicting group) and extended-chart limits (PSA1617), apply through the typed API and list dropped properties in the result.
- Tests: tests/PowerSharp.Tests/Agent/Charts/ChartTypeOperationTests.cs with the S38.03 operation test kit.

#### T16.25.04 — Title, legend, axis and data-label operations

- Status: todo
- Estimate: M
- Depends on: T16.25.01
- Spec: FR-CHM-427, FR-CHM-430
- Files: src/PowerSharp/Agent/Operations/Charts/SetChartTitleOperation.cs, src/PowerSharp/Agent/Operations/Charts/SetLegendOperation.cs, src/PowerSharp/Agent/Operations/Charts/SetAxisOperation.cs, src/PowerSharp/Agent/Operations/Charts/SetDataLabelsOperation.cs
- Done when: `setChartTitle` (text, runs, null, `auto`, overlay, font size 1–400, bold, color), `setLegend` (visibility, position, overlay, font size, hidden and shown entries), `setAxis` (every parameter of spec 16 §12.3, including `auto` bounds, log base, display units, rotation −90–90, skips and category type) and `setDataLabels` (show flags, position, number format, separator, leader lines, value-from-cells range, point text with fields, delete) validate with PSA1604, PSA1606, PSA1607, PSA1608, PSA1609, PSA1613, PSA3804 and PSA3806 and apply through the typed API.
- Tests: tests/PowerSharp.Tests/Agent/Charts/ChartTextAxisOperationTests.cs with the S38.03 operation test kit.

#### T16.25.05 — Format, style, text and layout operations

- Status: todo
- Estimate: M
- Depends on: T16.25.01, T16.13.06
- Spec: FR-CHM-427
- Files: src/PowerSharp/Agent/Operations/Charts/SetSeriesFormatOperation.cs, src/PowerSharp/Agent/Operations/Charts/SetPointFormatOperation.cs, src/PowerSharp/Agent/Operations/Charts/SetChartStyleOperation.cs, src/PowerSharp/Agent/Operations/Charts/SetChartLayoutOperation.cs, src/PowerSharp/Agent/Operations/Charts/SetChartTextOperation.cs
- Done when: `setSeriesFormat` (fill, gradient, line width 0–1584, dash, marker size 2–72, smooth, invert, inverted fill, explosion 0–400, shape), `setPointFormat` (the point fields, `isSubtotal`, `clear`), `setChartStyle` (style 1–48, palette names including the accessible palettes, `keepOverrides`), `setChartLayout` (finite fractions, factor or edge, inner only on the plot area, `auto`) and `setChartText` (font, size, color, bold, italic, `clearOverrides`) validate with PSA1604, PSA1606, PSA1614, PSA1620 and PSA3806 and apply through the typed API.
- Tests: tests/PowerSharp.Tests/Agent/Charts/ChartFormatOperationTests.cs with the S38.03 operation test kit.

#### T16.25.06 — Decorations, data table, 3D, options and chartEx operations

- Status: todo
- Estimate: M
- Depends on: T16.25.01
- Spec: FR-CHM-427
- Files: src/PowerSharp/Agent/Operations/Charts/TrendlineOperations.cs, src/PowerSharp/Agent/Operations/Charts/SetErrorBarsOperation.cs, src/PowerSharp/Agent/Operations/Charts/SetChartLinesOperation.cs, src/PowerSharp/Agent/Operations/Charts/SetDataTableOperation.cs, src/PowerSharp/Agent/Operations/Charts/SetView3DOperation.cs, src/PowerSharp/Agent/Operations/Charts/SetChartOptionsOperation.cs, src/PowerSharp/Agent/Operations/Charts/SetChartExOptionsOperation.cs
- Done when: `addTrendline`, `setTrendline`, `removeTrendline`, `setErrorBars`, `setChartLines`, `setDataTable`, `setView3D`, `setChartOptions` (group options with every range of spec 16 §12.3) and `setChartExOptions` (binning, quartile method, visibility flags, parent labels, subtotals, connector lines, region labels, projection, area) validate with PSA1604, PSA1606, PSA1609, PSA1617 and PSA3806 and apply through the typed API.
- Tests: tests/PowerSharp.Tests/Agent/Charts/ChartDecorationOperationTests.cs with the S38.03 operation test kit.

#### T16.25.07 — Workbook, link, refresh and switch operations

- Status: todo
- Estimate: M
- Depends on: T16.25.01
- Spec: FR-CHM-427, FR-CHM-436
- Files: src/PowerSharp/Agent/Operations/Charts/SetWorkbookCellsOperation.cs, src/PowerSharp/Agent/Operations/Charts/WorkbookLinkOperations.cs, src/PowerSharp/Agent/Operations/Charts/RefreshChartDataOperation.cs, src/PowerSharp/Agent/Operations/Charts/SwitchRowColumnOperation.cs
- Done when: `setWorkbookCells` (anchor, 2D values with formulas and dates, number format, `recalculate`, `createWorkbook`), `linkExternalWorkbook`, `embedWorkbook`, `refreshChartData` (a chart or `deck`, incremental or full) and `switchRowColumn` validate with PSA1602, PSA1609, PSA1610, PSA1611, PSA1612, PSA1616, PSA1619 and PSA1621; dry runs leave the workbook bytes and the deck version unchanged and load only the workbook data that validation needs.
- Tests: tests/PowerSharp.Tests/Agent/Charts/ChartWorkbookOperationTests.cs with the S38.03 operation test kit, plus blob-store counters for dry runs.

#### T16.25.08 — Typed-API routing, equivalence and determinism

- Status: todo
- Estimate: M
- Depends on: T16.25.02, T16.25.03, T16.25.04, T16.25.05, T16.25.06, T16.25.07, T16.02.03
- Spec: FR-CHM-260, FR-CHM-435, TR-CHM-003, TR-CHM-019, FR-ARC-090, FR-AIX-144
- Files: src/PowerSharp/Charts/Data/ChartData.Operations.cs, tests/PowerSharp.Tests/Agent/Charts/ChartTypedApiEquivalenceTests.cs, tests/PowerSharp.Conformance/Charts/ChartOperationDeterminismTests.cs
- Done when: Typed chart and chart-data methods that mirror an operation run through the chapter 38 typed-API bridge on the same engine path; equivalence tests prove identical models for every mirrored method; recorded batches applied twice give byte-identical chart and workbook parts; every operation fixture is added to the PowerPoint open check of T16.02.03.
- Tests: The equivalence and determinism suites; the operation fixtures appear in the nightly open-check report.

### S16.26 — Chart DeckView fields, refs and structural lint (AI surface)

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S38.01, S38.02, S38.04, S16.16
- Spec: FR-CHM-420..426, FR-CHM-432, FR-CHM-433, TR-CHM-020, TR-CHM-021
- Story: As an AI agent, I want charts addressable by refs, described in DeckView at every detail level and checked by structural lint, so that I can understand charts and fix common problems without rendering.
- Acceptance criteria:
  1. Every chart ref step of spec 16 §12.2 resolves to its node and formats canonically.
  2. DeckView chart fields at every detail level match the snapshots of the chart corpus, respect `MaxTokens` and escape untrusted text (TR-CHM-020).
  3. Rules PSL1601 to PSL1614 run without PowerSharp.Rendering, have positive and negative fixtures, and their suggested operations clear or reduce the finding (TR-CHM-021).

#### T16.26.01 — Chart ref steps

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-CHM-420
- Files: src/PowerSharp/Agent/Refs/ChartStepResolver.cs, src/PowerSharp/Agent/Refs/ChartRefFormatter.cs
- Done when: The steps `chart`, `series:N`, `point:N`, the axis roles, `title`, `legend` and `dataLabels` resolve through `IRefStepResolver` to model nodes; the added steps (`axis:secondaryCategory`, `legendEntry:N`, `trendline:N`, `errorBars:x` and `errorBars:y`, `plotArea`, `dataTable`, `floor`, `backWall`, `sideWall`, `upBars`, `downBars`, `workbook`, `sheet:N`, `cell:rRcC`) are registered once the chapter 38 owner decides open question 14, behind an internal flag until then; `ChartElement.Ref` formats canonically and failures return `RefError` with the step index.
- Tests: tests/PowerSharp.Tests/Agent/Charts/ChartRefTests.cs resolves and formats every step on a combination chart with a workbook and covers out-of-range indices.

#### T16.26.02 — DeckView Content fields

- Status: todo
- Estimate: M
- Depends on: T16.26.01
- Spec: FR-CHM-421, FR-CHM-425, FR-CHM-426
- Files: src/PowerSharp/Agent/View/ChartViewBuilder.cs, src/PowerSharp/Agent/View/ChartViewContracts.cs
- Done when: Chart frames contribute `chart.ref`, `type` (camelCase), `kind`, `title`, `categories` and `categoryLevels` as formatted text, `series[]` (ref, name, type for combinations, axis group, values with null for blanks and errors listed separately, X values, bubble sizes, sizes), `axes[]` (ref, role, title), `dataSource` and `counts`; categories and values truncate per series under `MaxTokens` with counts, `"truncated": true` and a ref for requesting the series; names, labels, cell text and titles appear only in data fields and are escaped per [38] §5.4; the contract types use source-generated JSON.
- Tests: tests/PowerSharp.Tests/Agent/Charts/ChartContentViewTests.cs covers each field, truncation at small budgets and an injection string in a series name.

#### T16.26.03 — DeckView Layout and Style fields

- Status: todo
- Estimate: S
- Depends on: T16.26.02
- Spec: FR-CHM-422, FR-CHM-423
- Files: src/PowerSharp/Agent/View/ChartViewBuilder.Layout.cs, src/PowerSharp/Agent/View/ChartViewBuilder.Style.cs
- Done when: Layout adds the legend (visible, position, overlay), the declared manual layouts and the declared axis fields of spec 16 §12.1; Style adds the style number, the palette, effective series fill, line and marker (hex and theme slot, width in points), the overridden points with their effective fill, and the effective chart font.
- Tests: tests/PowerSharp.Tests/Agent/Charts/ChartLayoutStyleViewTests.cs on charts with manual layouts, secondary axes, varied colors and theme colors.

#### T16.26.04 — DeckView Full fields

- Status: todo
- Estimate: M
- Priority: P1
- Depends on: T16.26.03, T16.22.03, T16.23.04
- Spec: FR-CHM-424, FR-CHM-401
- Files: src/PowerSharp/Agent/View/ChartViewBuilder.Full.cs
- Done when: Full adds the effective data-label settings per series, trendlines, error bars, the workbook summary (format, sheets, data range, formula count, unsupported functions, external link, recovered flag), stale-cache flags, informational notes (rule-violating combinations, recovered data), extended settings, protection, preserved-content markers and the optional per-element effective-format sources (`chart.explain`); the `chart.summary` field is added by T16.27.03.
- Tests: tests/PowerSharp.Tests/Agent/Charts/ChartFullViewTests.cs on a linked chart, a recovered workbook, a waterfall chart and a protected pivot chart.

#### T16.26.05 — DeckView chart snapshots

- Status: todo
- Estimate: S
- Depends on: T16.26.04
- Spec: TR-CHM-020
- Files: tests/PowerSharp.Tests/Agent/Charts/ChartDeckViewSnapshotTests.cs, tests/PowerSharp.Tests/Agent/Charts/Snapshots/README.md
- Done when: Snapshot tests cover the chart fields of every detail level over the chart-corpus subset tagged for agents, with stable ordering and normalized refs.
- Tests: The snapshot suite.

#### T16.26.06 — Structural lint rules PSL1601 to PSL1607

- Status: todo
- Estimate: M
- Priority: P1
- Depends on: T16.26.01
- Spec: FR-CHM-432
- Files: src/PowerSharp/Agent/Lint/Charts/ChartDataRules.cs, src/PowerSharp/Agent/Lint/Charts/ChartAxisRules.cs, docs/agents/codes/PSL16xx.md
- Done when: PSL1601 (pie family with negative values or a zero total), PSL1602 (pie or doughnut with more than 7 slices), PSL1603 (3D preset with a 2D equivalent), PSL1604 (stale caches), PSL1605 (external workbook), PSL1606 (column or bar value axis minimum above zero) and PSL1607 (secondary value axis without titles on both value axes) run in the core package through `ILintRule` with `LintOptions` thresholds, chart or series refs and the measured value in `found`, emit the suggested operations of spec 16 §12.5, and have catalog entries with remediation text.
- Tests: tests/PowerSharp.Tests/Agent/Charts/ChartLintRulesATests.cs with a positive and a negative fixture per rule and threshold overrides.

#### T16.26.07 — Structural lint rules PSL1608 to PSL1614

- Status: todo
- Estimate: M
- Priority: P1
- Depends on: T16.26.01
- Spec: FR-CHM-432
- Files: src/PowerSharp/Agent/Lint/Charts/ChartPresentationRules.cs, src/PowerSharp/Agent/Lint/Charts/ChartWorkbookRules.cs
- Done when: PSL1608 (legend on a single-series chart outside the pie family), PSL1609 (no chart title and no axis titles), PSL1610 (series without a plottable value), PSL1611 (more than 8 series), PSL1612 (plotted cells with errors other than `#N/A`, the hint naming the cells), PSL1613 (stacked chart with negative values) and PSL1614 (unsupported functions, the hint listing them) run as T16.26.06 describes, without loading a workbook for rules that do not need one.
- Tests: tests/PowerSharp.Tests/Agent/Charts/ChartLintRulesBTests.cs with a positive and a negative fixture per rule, plus blob-store counters for workbook loads.

#### T16.26.08 — Lint fixtures and fix verification

- Status: todo
- Estimate: S
- Priority: P1
- Depends on: T16.26.06, T16.26.07, T16.25.08
- Spec: FR-CHM-433, TR-CHM-021
- Files: tests/PowerSharp.Tests/Agent/Charts/ChartLintFixVerificationTests.cs, corpus/charts/lint/README.md
- Done when: For every PSL16xx rule, applying its suggested operations to the positive fixture through the operations engine clears or reduces the finding, and the rules without a suggestion (PSL1612, PSL1614) carry their hints.
- Tests: The verification suite.

### S16.27 — Accessible chart summaries and chart type recommendation

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S16.16, S16.18, S16.24
- Spec: FR-CHM-390..396, FR-CHM-434, NFR-CHM-011, TR-CHM-022
- Story: As an accessibility-focused developer and as an AI agent, I want deterministic chart summaries with alt-text candidates and data-driven chart type recommendations, so that charts get meaningful descriptions and suitable types without calling a model.
- Acceptance criteria:
  1. `Chart.CreateSummary` is deterministic, uses the chart's categories and formats verbatim, marks truncation and produces alt text within the length limit.
  2. `ChartRecommender.Recommend` ranks types deterministically with reasons and never proposes 3D presets.
  3. Golden summaries per family and golden rankings for the rule table pass (TR-CHM-022).
  4. Agents receive the summary in DeckView Full and can apply it as alt text.

#### T16.27.01 — Chart summary builder

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-CHM-390, FR-CHM-391
- Files: src/PowerSharp/Charts/ChartSummaryBuilder.cs, src/PowerSharp/Charts/ChartSummary.cs, src/PowerSharp/Charts/ChartSummaryOptions.cs
- Done when: `Chart.CreateSummary` builds the type phrase, title, axes (declared bounds only), per-series statistics (count, minimum, maximum, sum, first and last values with their categories, trend by the 60% rule) for at most `MaxSeries` series, and the data table limited to `MaxCategories` with values formatted by each series' effective number format; it never invents values and sets `Truncated` when a limit applies.
- Tests: tests/PowerSharp.Tests/Charts/ChartSummaryTests.cs with golden summaries per chart family and truncation cases.

#### T16.27.02 — Alt-text templates

- Status: todo
- Estimate: S
- Depends on: T16.27.01
- Spec: FR-CHM-392
- Files: src/PowerSharp/Charts/Resources/ChartSummaryTemplates.cs, src/PowerSharp/Charts/ChartAltTextComposer.cs
- Done when: Alt text is composed from team-authored, versioned templates (English built in, others through `ChartSummaryOptions.Templates`, the shipped set following the owner's answer to open question 15), names the chart type, subject, extremes and trend, uses the chart's language when a template exists for it, and is cut at a word boundary to `MaxAltTextLength` (default 250).
- Tests: tests/PowerSharp.Tests/Charts/ChartAltTextTests.cs covers each family, a custom template, the length cut and determinism.

#### T16.27.03 — Summary in DeckView, applyChartSummary and PSL3810

- Status: todo
- Estimate: S
- Depends on: T16.27.02, T16.26.04, T16.25.01, S38.04
- Spec: FR-CHM-393, FR-CHM-424, FR-CHM-434
- Files: src/PowerSharp/Agent/Operations/Charts/ApplyChartSummaryOperation.cs, src/PowerSharp/Agent/View/ChartViewBuilder.Summary.cs, src/PowerSharp/Agent/Lint/Charts/ChartAltTextSuggestion.cs
- Done when: DeckView Full adds `chart.summary` (type phrase, alt-text candidate and series statistics, with the data table only when `DescribeOptions` asks for it); `applyChartSummary` (`overwrite`, `includeTitle`) writes the alt text into the frame description when it is empty, or always with `overwrite`; PSL3810 findings on charts without alt text carry an `applyChartSummary` suggested operation, coordinated with the chapter 38 rule.
- Tests: tests/PowerSharp.Tests/Agent/Charts/ChartSummaryAgentTests.cs covers the view field, the operation with the S38.03 operation test kit and the suggested operation clearing PSL3810.

#### T16.27.04 — Chart data shape

- Status: todo
- Estimate: S
- Depends on: T16.28.01
- Spec: FR-CHM-396
- Files: src/PowerSharp/Charts/ChartDataShape.cs
- Done when: `ChartDataShape.FromValues`, `FromCsv` (through the RFC 4180 reader of T16.28.01) and `FromChart` describe series and point counts, the category kind (Text, Date, Number or None), negatives, part-to-whole data, hierarchy depth, X–Y and X–Y–size tuples, distributions and the caller's cumulative flag.
- Tests: tests/PowerSharp.Tests/Charts/ChartDataShapeTests.cs covers each property from each source.

#### T16.27.05 — Chart type recommender

- Status: todo
- Estimate: M
- Depends on: T16.27.04
- Spec: FR-CHM-394, FR-CHM-395, NFR-CHM-011
- Files: src/PowerSharp/Charts/ChartRecommender.cs, src/PowerSharp/Charts/Resources/ChartRecommendationRules.cs, src/PowerSharp/Charts/IChartReadabilityScorer.cs, benchmarks/PowerSharp.Benchmarks/Charts/SummaryRecommendationBenchmarks.cs
- Done when: `ChartRecommender.Recommend` evaluates the team-authored, versioned rule table of spec 16 §6.17 in order, adding scores and reasons, caps scores at 1, breaks ties by `ChartType` order, excludes 3D presets, returns at most `MaxResults`, and multiplies each score by an optional `IChartReadabilityScorer` (implemented by chapter 17) for the target bounds; summary and recommendation each take under 1 ms for 20 series of 100 categories.
- Tests: tests/PowerSharp.Tests/Charts/ChartRecommenderTests.cs with golden rankings for every rule row and a fake scorer re-ranking candidates; the benchmark runs in the performance suite.

#### T16.27.06 — addChart with type auto

- Status: todo
- Estimate: S
- Depends on: T16.27.05, T16.25.02
- Spec: FR-CHM-428, FR-CHM-394
- Files: src/PowerSharp/Agent/Operations/Charts/AddChartOperation.Auto.cs
- Done when: `addChart` accepts `type: "auto"`, builds a `ChartDataShape` from the operation's data, creates the top recommendation and returns the chosen type and its reasons in the result.
- Tests: tests/PowerSharp.Tests/Agent/Charts/AddChartAutoTests.cs covers representative data for each rule row and a dry run.

### S16.28 — Data binding and chart specifications

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S16.17, S16.18
- Spec: FR-CHM-397..400, IR-CHM-007, TR-CHM-022
- Story: As a data-report developer and as an AI agent, I want to bind chart data from CSV, JSON, data tables and row sequences and to round-trip charts through a declarative specification, so that generated reports and agents create charts from data in one call.
- Acceptance criteria:
  1. CSV, JSON, DataTable and row bindings build chart data by spec 16 §6.18 and reject bad cells with row, column and reason.
  2. `Bind` is atomic and idempotent: binding the same input twice produces identical parts.
  3. `Chart.ToSpec` followed by `ChartSpec.Apply` on a new chart reproduces data, type, titles, legend, axis options and label settings.

#### T16.28.01 — CSV binding

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-CHM-397
- Files: src/PowerSharp/Charts/Data/Binding/CsvChartBinding.cs, src/PowerSharp/Charts/Data/Binding/Rfc4180Reader.cs
- Done when: `ChartDataBinding.FromCsv` parses RFC 4180 with a configurable delimiter, quote and header row, takes categories from the first column or `CategoryColumn`, parses numbers invariantly unless `Culture` is set, treats empty fields as blanks and rejects other text in value columns with its row and column.
- Tests: tests/PowerSharp.Tests/Charts/Binding/CsvBindingTests.cs covers quoting, embedded line breaks, delimiters, cultures and rejections.

#### T16.28.02 — JSON binding

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-CHM-397
- Files: src/PowerSharp/Charts/Data/Binding/JsonChartBinding.cs
- Done when: `FromJson` selects a node by RFC 6901 pointer, maps an array of objects by `CategoryField` and `SeriesFields` (by default the first string property is the category and the numeric properties are series in first-seen order) and an object of arrays by key, and accepts numeric strings only with `CoerceStrings`, reading `JsonElement` without reflection-based serialization.
- Tests: tests/PowerSharp.Tests/Charts/Binding/JsonBindingTests.cs covers both shapes, pointers, defaults and coercion.

#### T16.28.03 — DataTable and row binding

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-CHM-397, FR-CHM-398
- Files: src/PowerSharp/Charts/Data/Binding/RowChartBinding.cs, src/PowerSharp/Charts/Data/Binding/DataTableChartBinding.cs
- Done when: `FromRows` maps typed rows with a column schema, and `FromDataTable` maps `System.Data.DataTable` columns using only trim-safe members; if AOT analysis reports warnings, the DataTable adapter moves to an optional package as open question 6 proposes.
- Tests: tests/PowerSharp.Tests/Charts/Binding/RowBindingTests.cs, plus the AOT smoke app compiling the adapter with zero warnings.

#### T16.28.04 — Bind, results and idempotence

- Status: todo
- Estimate: M
- Depends on: T16.28.01, T16.28.02, T16.28.03
- Spec: FR-CHM-399
- Files: src/PowerSharp/Charts/Data/Binding/ChartBinder.cs, src/PowerSharp/Charts/Data/Binding/ChartBindingResult.cs
- Done when: `ChartData.Bind` validates everything first, writes cells in the §6.8 layout through `ChartDataEditor` (reusing series by name with `MatchSeriesBy` Name and removing extra series with `RemoveExtraSeries`), refreshes the caches and returns the created and updated series, coerced values, rejected cells and the resulting data range; binding the same input twice produces identical workbook and chart parts.
- Tests: tests/PowerSharp.Tests/Charts/Binding/ChartBinderTests.cs covers an atomic failure, name matching, extra-series removal and byte-identical repeated binds.

#### T16.28.05 — Chart specification

- Status: todo
- Estimate: M
- Depends on: T16.28.04
- Spec: FR-CHM-400, IR-CHM-007
- Files: src/PowerSharp/Charts/ChartSpec.cs, src/PowerSharp/Charts/ChartSpecJsonContext.cs
- Done when: `ChartSpec` mirrors the `addChart` operation schema; `Chart.ToSpec`, `ChartSpec.Apply(chart)` and `ShapeCollection.AddChart(spec)` round-trip data, type, titles, legend, axis options and data-label settings; the enhancement records (`ChartSummary`, `ChartRecommendation`, `ChartDataShape`, `ChartBindingResult`, `ChartSpec`) serialize with source-generated System.Text.Json contracts.
- Tests: tests/PowerSharp.Tests/Charts/ChartSpecTests.cs round-trips one chart per family through JSON and asserts equal specifications and models.

#### T16.28.06 — addChart from CSV, JSON and table shapes

- Status: todo
- Estimate: S
- Depends on: T16.28.04, T16.25.02
- Spec: FR-CHM-428
- Files: src/PowerSharp/Agent/Operations/Charts/AddChartOperation.Sources.cs
- Done when: `addChart` accepts `csv`, `json` (`value`, `pointer`, `categoryField`, `seriesFields`) and `tableRef` (a table shape; PSA1618 when it is empty or has merged cells in the data area) as data sources, with PSA1605 for parse errors carrying row, column and reason, and `setChartData` accepts `csv` and `json` the same way.
- Tests: tests/PowerSharp.Tests/Agent/Charts/AddChartSourcesTests.cs with the S38.03 operation test kit.

### S16.29 — Performance, limits, security and fuzzing

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.02, S16.03, S36.06
- Spec: NFR-CHM-001..012, FR-CHM-900..909, TR-CHM-018, TR-CHM-023
- Story: As a server developer, I want chart and workbook processing bounded, safe and fast, so that untrusted decks cannot exhaust resources or reach the network and large charts stay responsive.
- Acceptance criteria:
  1. Every limit of spec 16 §8.3 is enforced with `ResourceLimitExceededException` naming it, and cancellation is honoured at least every 4,096 cells or points.
  2. Fuzzing chart XML, chartEx XML, style parts, workbook packages and formulas finds no crash, hang or unbounded allocation in the nightly time box (TR-CHM-018).
  3. The benchmarks of spec 16 §9 run with trend storage and meet their M4 budgets (TR-CHM-023).
  4. Chart and spreadsheet code is NativeAOT and trim clean and safe for concurrent reads (NFR-CHM-012).

#### T16.29.01 — Chart limits

- Status: todo
- Estimate: S
- Depends on: S05.02
- Spec: FR-CHM-900
- Files: src/PowerSharp/Charts/ChartLimits.cs
- Done when: Series per chart (1,024), points per dimension (1,048,576), points per chart (8,000,000), cache text length (32,767 characters), extended hierarchy levels (32) and user shapes per chart (10,000) are enforced by readers and editors through the S05.02 resource limits, configurable there, throwing `ResourceLimitExceededException` naming the limit.
- Tests: tests/PowerSharp.Tests/Charts/ChartLimitTests.cs exceeds each limit with generated parts and with edits.

#### T16.29.02 — Workbook and formula limits and cancellation

- Status: todo
- Estimate: S
- Depends on: S05.02, S05.03
- Spec: FR-CHM-901, FR-CHM-908
- Files: src/PowerSharp/Spreadsheet/SpreadsheetLimits.cs
- Done when: Package size and decompression ratio (through [05] and [06]), `MaxCells`, the grid of 1,048,576 rows and 16,384 columns, `MaxFormulaLength`, 64 levels of function nesting, 255 arguments per call and `MaxEvaluationDepth` are enforced; `Refresh`, `Recalculate`, `Bind` and workbook loading check cancellation at least every 4,096 cells or points.
- Tests: tests/PowerSharp.Tests/Spreadsheet/SpreadsheetLimitTests.cs exceeds each limit and cancels each long operation with a counting token.

#### T16.29.03 — Security behaviour audit

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-CHM-902, FR-CHM-903, FR-CHM-904, FR-CHM-905, FR-CHM-906
- Files: tests/PowerSharp.Tests/Charts/ChartSecurityTests.cs, tests/PowerSharp.Architecture.Tests/ChartBannedApiTests.cs
- Done when: Tests prove that external data is reached only through `IResourceResolver` (PS1609 without one); formulas perform no I/O, network access, process creation or code execution (functions that would need them give `#NAME?`); macro-enabled workbooks keep `vbaProject.bin` byte for byte without parsing it; chart-family and workbook parts reject DTDs and external entities and enforce depth and size limits; missing or corrupt chart parts and workbooks degrade to caches and diagnostics, `CorruptDocumentException` being reserved for frames whose structure cannot be represented; an architecture test scans the chart and spreadsheet code for banned APIs.
- Tests: The two test files with hostile fixtures (XXE, entity expansion, deep nesting, WEBSERVICE and CALL formulas, an Xlsm with macros).

#### T16.29.04 — Diagnostics completeness

- Status: todo
- Estimate: XS
- Depends on: none
- Spec: FR-CHM-907
- Files: tests/PowerSharp.Tests/Charts/ChartDiagnosticsCoverageTests.cs
- Done when: Every code of spec 16 §8.1 is raised by at least one fixture with its stable code, part name and element path, and no chart or spreadsheet code emits an unregistered PS16xx code.
- Tests: The coverage test over the mapping, workbook and refresh fixtures.

#### T16.29.05 — Fuzz targets

- Status: todo
- Estimate: M
- Depends on: none
- Spec: TR-CHM-018
- Files: fuzz/Charts/ChartXmlFuzzTarget.cs, fuzz/Charts/ChartExFuzzTarget.cs, fuzz/Charts/ChartStyleFuzzTarget.cs, fuzz/Charts/WorkbookPackageFuzzTarget.cs, fuzz/Charts/FormulaFuzzTarget.cs, fuzz/Charts/NumberFormatFuzzTarget.cs, fuzz/Charts/Seeds/README.md
- Done when: Targets for chart XML, chartEx XML, style parts, workbook packages, formulas and number-format codes run in the S36.06 harness with seed corpora taken from the mapping and workbook fixtures and oracles for crashes, hangs, unbounded allocation and round-trip stability, and run clean for the nightly time box; findings become regression inputs.
- Tests: The smoke runner executes each target for 60 seconds in CI.

#### T16.29.06 — Chart model and mapping benchmarks

- Status: todo
- Estimate: M
- Priority: P1
- Depends on: T16.26.02
- Spec: NFR-CHM-001, NFR-CHM-002, NFR-CHM-007, NFR-CHM-008, NFR-CHM-009, NFR-CHM-010, TR-CHM-023
- Files: benchmarks/PowerSharp.Benchmarks/Charts/ChartLoadBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Charts/ChartWriteBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Charts/ChartEffectiveBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Charts/ChartDeckViewBenchmarks.cs
- Done when: Benchmarks measure loading a chart part with 10 series of 1,000 points (under 15 ms and 4 MB after warm-up), zero workbook bytes read at load, writing that part (under 10 ms), the memory of 1,000,000 numeric points (the M7 budget of 12 MB tracked), effective formatting of a 20-series chart (under 1 ms) and Content-level DeckView for 50 charts (under 10 ms), with results stored in the performance suite's trend database.
- Tests: The benchmark job; the M4 budgets are asserted by the performance gate.

#### T16.29.07 — Workbook, formula and number-format benchmarks

- Status: todo
- Estimate: M
- Priority: P1
- Depends on: none
- Spec: NFR-CHM-003, NFR-CHM-004, NFR-CHM-005, NFR-CHM-006, TR-CHM-023
- Files: benchmarks/PowerSharp.Benchmarks/Charts/WorkbookBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Charts/RecalculationBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Charts/NumberFormatBenchmarks.cs
- Done when: Benchmarks measure loading a 10,000-cell workbook (under 30 ms), full recalculation of 10,000 formula cells using P0 functions (under 50 ms), incremental recalculation after one edit with 100 dependants (under 1 ms), refreshing caches for 100,000 points (under 40 ms) and number-format throughput through `TryFormat` for `0.00` and date codes (the M7 targets tracked), with results stored in the trend database.
- Tests: The benchmark job; the M4 budgets are asserted by the performance gate.

#### T16.29.08 — NativeAOT, trimming and concurrent reads

- Status: todo
- Estimate: S
- Depends on: none
- Spec: NFR-CHM-012
- Files: tests/PowerSharp.Aot.Smoke/ChartDataSmoke.cs, tests/PowerSharp.Tests/Charts/ChartConcurrencyTests.cs
- Done when: The AOT smoke app loads, edits, recalculates, refreshes and saves charts and formats numbers with zero IL2xxx and IL3xxx warnings; eight reader threads over an unmodified presentation read effective values, caches, DeckView fields and label texts with consistent results.
- Tests: The AOT CI job and the concurrency stress test.

### S16.30 — Documentation and samples

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S16.25, S16.26
- Spec: FR-CHM-437, TR-CHM-024
- Story: As a developer or agent author, I want chart documentation, schemas and samples, so that I can use charts, workbooks and chart operations correctly from the first try.
- Acceptance criteria:
  1. Every chart operation and DeckView chart field appears in the agent documentation and schema catalog with examples.
  2. `docs/guide/charts.md` covers creation, data editing, workbooks, formulas, number formats and extended charts with compiled samples.
  3. A recheck procedure exists for new revisions of [MS-ODRAWXML], [MS-OI29500] and [MS-XLSX].

#### T16.30.01 — Agent documentation and schema catalog

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-CHM-437, FR-AIX-090
- Files: docs/agents/charts.md, docs/agents/schemas/charts/README.md, tests/PowerSharp.Tests/Agent/Charts/ChartAgentDocsTests.cs
- Done when: Each chart operation has its generated JSON schema in the catalog and a documentation section with parameters, ranges, error codes and two examples (one valid batch and one error result); the DeckView chart fields per detail level and the chart ref steps are documented with examples; a test fails when an operation or a field lacks documentation.
- Tests: tests/PowerSharp.Tests/Agent/Charts/ChartAgentDocsTests.cs.

#### T16.30.02 — Developer guide for charts

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-CHM-230, FR-CHM-250, FR-CHM-340, FR-CHM-360
- Files: docs/guide/charts.md, docs/guide/chart-workbooks.md, tests/PowerSharp.Tests/Docs/ChartGuideSnippetTests.cs
- Done when: The guide explains creating each chart family, editing data and categories, working with the embedded workbook (cells, formulas, recalculation, refresh, recovery, external links and their security model), number formats and cultures, extended charts, styles and palettes, and the observed-behaviour notes, with snippets compiled and run by a docs test.
- Tests: tests/PowerSharp.Tests/Docs/ChartGuideSnippetTests.cs compiles and runs every snippet.

#### T16.30.03 — Samples

- Status: todo
- Estimate: S
- Depends on: T16.30.02, T16.28.04
- Spec: FR-CHM-437, FR-CHM-397
- Files: samples/Charts/CreateCharts/Program.cs, samples/Charts/EditChartData/Program.cs, samples/Charts/AgentChartBatch/Program.cs
- Done when: Three samples (one chart per family; editing data and refreshing from a CSV binding; an agent batch with `addChart` and `setAxis`) build in CI with the AOT settings of the smoke app, run, and produce files that pass schema validation.
- Tests: The samples CI job.

#### T16.30.04 — Standards revision recheck procedure

- Status: todo
- Estimate: XS
- Depends on: none
- Spec: TR-CHM-024
- Files: docs/standards/recheck-charts.md, tests/PowerSharp.Tests/Charts/StandardsRevisionTests.cs
- Done when: A checklist describes how to recheck the extension URIs, defaults and deviation tables of spec 16 §5.9 and §5.14 and the future-function list when [MS-ODRAWXML], [MS-OI29500] or [MS-XLSX] publish a new revision, and a test fails when `docs/standards/README.md` lacks the recorded revision of any of the three.
- Tests: tests/PowerSharp.Tests/Charts/StandardsRevisionTests.cs.
