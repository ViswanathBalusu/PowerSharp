# E17 — Charts: layout and rendering

- Status: todo
- Milestones: M4, M7
- Priority: P0
- Spec: [17-charts-rendering.md](../spec/17-charts-rendering.md)
- Depends on: E16, E24, E03, E10, E12, E25, E29, E36, E38
- Goal: Every chart PowerPoint can show is laid out and drawn through the display list with PowerPoint-compatible axis scaling, labels, legends and statistics, and the same layout is available to callers (`GetActualLayout`), writers (snapshot service) and agents (`chart.layout`, vision marks, chart lint).

## Scope

The chart layout engine, automatic axis scaling, tick-label fitting, legend layout, data-label composition and placement, trendline and error-bar math, geometry of every classic chart family and its 3D variants, chartEx algorithms (treemap, sunburst, histogram, Pareto, box and whisker, waterfall, funnel, region map from cached geometry), the computed-layout API, the chart snapshot service, the chart rendering AI surface, limits, visual and performance tests, and docs. The chart model, chart XML mapping, workbook, number-format engine, effective chart formatting and chart editing operations are E16. Slide composition, fills, lines, effects and text layout come from E24, E10 and E12. PPT and ODP chart conversion are E22 and E23, which call the snapshot service.

## Exit criteria

1. All 82 `ChartType` presets and all chartEx families render; chart crops of the visual corpus reach median SSIM 0.95 at M4 (TR-CHR-002) and 0.97 with p05 0.92 at M7.
2. The axis-scaling table (TR-CHR-020) passes and every provisional constant in spec 17 §6.1 is calibrated or confirmed.
3. `GetActualLayout`, `ChartSnapshotService`, `chart.layout` in `DeckView`, `MarkScope.ChartElements` and rules PSL1701 to PSL1712 ship with tests and docs.
4. NFR-CHR-001 to NFR-CHR-005 benchmarks are within budget at M4; NFR-CHR-010 and NFR-CHR-011 at M7.
5. The chart fuzz harness runs clean for the nightly time box.
6. The P1 enhancements (accessible chart output, layout trace, readability score, vector-only output) pass their tests; the P2 rendering modes pass theirs or are deferred by the owner.

## Stories

### S17.01 — Chart rendering skeleton and scene integration

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S16.01, T16.16.04, T16.16.05, S16.18, T24.07.01, S03.02, S03.09
- Spec: FR-CHR-001..009, IR-CHR-005, SR-CHR-007, RR-CHR-001..003, TR-CHR-003, TR-CHR-004
- Story: As a server developer, I want charts on any slide to go through one deterministic chart pipeline, so that every chart family plugs into the same render input, layout and emission stages.
- Acceptance criteria:
  1. A slide with a chart frame renders through `ChartLayoutEngine` and `ChartSceneEmitter` into the slide display list.
  2. Unknown chart groups are skipped with PS1705, and a frame with an `mc:Fallback` picture draws that picture.
  3. Rendering the same deck twice on two Tier 1 RIDs gives identical debug-serialized display lists, and saving after rendering gives byte-identical files.

#### T17.01.01 — Chart render input builder

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-CHR-002, FR-CHR-003, SR-CHR-007
- Files: src/PowerSharp.Rendering/Charts/Input/ChartRenderInput.cs, src/PowerSharp.Rendering/Charts/Input/ChartRenderInputBuilder.cs, src/PowerSharp.Rendering/Charts/Input/PlottedSeries.cs
- Done when: The builder snapshots effective formats, automatic colors and text properties from the E16 resolver, and produces per-series plotted values after `plotVisOnly`, `dispBlanksAs` (gap, span, zero; span acting as zero for area and column) and `dispNaAsBlank`, with counts of skipped values; it never reads the model again after building.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Input/ChartRenderInputBuilderTests.cs asserts plotted arrays for each blank mode, hidden series exclusion, `#N/A` handling with and without `dispNaAsBlank`, and that the input is immutable.

#### T17.01.02 — Family renderer table

- Status: done
- Estimate: S
- Depends on: T17.01.01
- Spec: FR-CHR-005, FR-CHR-006, IR-CHR-005
- Files: src/PowerSharp.Rendering/Charts/Families/IChartFamilyRenderer.cs, src/PowerSharp.Rendering/Charts/Families/ChartFamilyTable.cs
- Done when: An internal `IChartFamilyRenderer` (`Measure`, `Layout`, `Emit`) exists; a static table maps every `ChartGroupKind` and chartEx layout ID to a renderer (stub renderers for families not yet built); unknown kinds return null and the caller reports PS1705.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/ChartFamilyTableTests.cs asserts every `ChartGroupKind` value and every known layout ID resolves, an unknown ID yields PS1705, and no reflection is used (AOT analyzer clean).

#### T17.01.03 — Scene emitter with z-order and clipping

- Status: done
- Estimate: M
- Depends on: T17.01.02
- Spec: FR-CHR-001, FR-CHR-009, RR-CHR-001, RR-CHR-002, RR-CHR-003
- Files: src/PowerSharp.Rendering/Charts/Scene/ChartSceneEmitter.cs, src/PowerSharp.Rendering/Charts/Scene/ChartDrawOrder.cs
- Done when: The emitter writes chart content in the ten-step order of spec 17 §6.12 using the display-list builder, clips series layers to the inner plot area and everything to the chart area, ignores frame rotation and flips with PS1708, and emits nothing for zero-size frames.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Scene/ChartSceneEmitterTests.cs uses fake family renderers to assert command order, clip balance, the PS1708 diagnostic and the empty output for a zero-size frame.

#### T17.01.04 — Integration with slide scene construction

- Status: done
- Estimate: S
- Depends on: T17.01.03
- Spec: FR-CHR-007, FR-CHR-008, FR-CHR-006
- Files: src/PowerSharp.Rendering/Scene/Shapes/ChartFrameSceneBuilder.cs, src/PowerSharp.Rendering/Charts/ChartRenderer.cs
- Done when: Chart frames on slides, layouts, masters, notes pages, handouts and inside groups are rendered with the composed transform from E24; the fallback picture of an unknown chart is drawn through the picture renderer; cancellation is checked between series and elements.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartRendererIntegrationTests.cs renders a group-nested chart, a master-level chart and a cancelled render, asserting transforms, fallback drawing and `OperationCanceledException`.

#### T17.01.05 — Determinism and no-mutation round-trip tests

- Status: done
- Estimate: S
- Depends on: T17.01.04, S36.03
- Spec: FR-CHR-004, TR-CHR-003, TR-CHR-004
- Files: tests/PowerSharp.Rendering.Tests/Charts/ChartDeterminismTests.cs, tests/PowerSharp.Conformance/Charts/ChartRenderRoundTripTests.cs
- Done when: Snapshot tests serialize chart display lists with the debug serializer; the CI matrix compares hashes across Tier 1 RIDs; a round-trip test renders every chart in the corpus and then saves, asserting byte-identical output to a save without rendering.
- Tests: The two test files; the cross-RID hash comparison runs in the nightly workflow.

### S17.02 — Chart text, formatting and tagging services

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.01, S24.02, S24.03, S24.04, S12.05, S03.07
- Spec: RR-CHR-004..012, FR-CHR-215
- Story: As a document-generation developer, I want chart elements to use the same fills, lines, effects and text engine as shapes, so that charts match the rest of the slide.
- Acceptance criteria:
  1. A gradient-filled, shadowed column series renders like an equivalent shape.
  2. Chart text is emitted as glyph runs with source text and correct rotation.
  3. The chart is one `Figure` tag with the frame's alt text in PDF output.

#### T17.02.01 — Chart text layout adapter

- Status: done
- Estimate: M
- Depends on: none
- Spec: RR-CHR-005, RR-CHR-006
- Files: src/PowerSharp.Rendering/Charts/Text/ChartTextMeasurer.cs, src/PowerSharp.Rendering/Charts/Text/ChartTextEmitter.cs
- Done when: Chart text (plain or rich, with effective chart text properties) is measured and laid out by the E12 paragraph engine into `ChartTextLayout` (box, lines, rotation) and emitted as glyph runs rotated about the box center; `vert` values follow spec 11 body-property rules.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Text/ChartTextTests.cs asserts measured sizes for fixed test fonts, wrapping at a width, −90° and −45° rotation boxes, and glyph-run source text.

#### T17.02.02 — Element fill, line and effect adapter

- Status: done
- Estimate: S
- Depends on: none
- Spec: RR-CHR-004, RR-CHR-012
- Files: src/PowerSharp.Rendering/Charts/Scene/ChartElementPainter.cs
- Done when: Any chart element path is painted with the E24 fill, line and effect renderers, gradients relative to the element bounds, effects as layers, and bar and tile outlines drawn without changing the value extent.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Scene/ChartElementPainterTests.cs snapshot-tests solid, gradient, pattern and picture fills, dashed lines and an outer shadow on a bar path.

#### T17.02.03 — Point-over-series formats and interning

- Status: done
- Estimate: S
- Depends on: T17.02.02
- Spec: RR-CHR-010, RR-CHR-011
- Files: src/PowerSharp.Rendering/Charts/Scene/ChartFormatCache.cs
- Done when: Effective point formats from E16 are applied per property over series formats, automatic colors are taken unchanged from E16, and identical paths, paints and strokes (gridlines, markers, keys) are interned through the builder.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Scene/ChartFormatCacheTests.cs asserts a point fill override with an inherited line, and that 100 identical markers share one path resource.

#### T17.02.04 — Structure tag, link and hidden-element rules

- Status: done
- Estimate: S
- Depends on: T17.02.02
- Spec: RR-CHR-007, RR-CHR-008, RR-CHR-009
- Files: src/PowerSharp.Rendering/Charts/Scene/ChartTagging.cs
- Done when: The chart is wrapped in one `Figure` tag with the frame's alt text (artifact when decorative), a frame click hyperlink becomes one `Link` region, and deleted axes, legend entries, labels and hidden series emit no commands.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Scene/ChartTaggingTests.cs asserts tag balance and attributes, the link region bounds, and zero commands for deleted elements.

#### T17.02.05 — Vector-only chart emission guard

- Status: done
- Estimate: S
- Depends on: T17.02.02
- Spec: FR-CHR-215
- Files: src/PowerSharp.Rendering/Charts/Scene/ChartVectorGuard.cs, tests/PowerSharp.Rendering.Tests/Charts/Scene/ChartVectorGuardTests.cs
- Done when: A debug-build guard and a test helper check that chart display lists contain `DrawImage` only for source pictures (picture fills, picture markers, fallback pictures) and layers with effects only where the chart element has effects; every family emitter is run through it.
- Tests: ChartVectorGuardTests.cs runs one chart per family (including 3D, contour, treemap and sunburst) and asserts the guard passes, and a fixture that draws a rasterized band fails it.

### S17.03 — Layout bands: chart area, title, legend, data table, plot area

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.02
- Spec: FR-CHR-010..017, FR-CHR-024, FR-CHR-025, SR-CHR-001..006
- Story: As a document-generation developer, I want titles, legends and data tables to take the same space PowerPoint gives them, so that generated charts look as they do in PowerPoint.
- Acceptance criteria:
  1. Title, legend and data-table bands match the reference renders of TR-CHR-021 within 2 pt.
  2. Overlaid titles and legends reserve no space.
  3. Pie and radar plot regions are centered squares and circles in the inner plot area.

#### T17.03.01 — Layout parameters and chart area

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-CHR-010, SR-CHR-001, IR-CHR-003
- Files: src/PowerSharp.Rendering/Charts/Layout/ChartLayoutParameters.cs, src/PowerSharp.Rendering/Charts/Layout/ChartRenderParameters.cs, src/PowerSharp.Rendering/Charts/Layout/ChartAreaLayout.cs
- Done when: `ChartLayoutParameters`, `ChartGeometryParameters` and `ChartRenderParameters` records exist with the provisional defaults of spec 17 §6.1 and `[EditorBrowsable(Advanced)]`; the chart area is the frame rectangle, inset by `ChartAreaPadding`, with rounded corners of `RoundedCornerRadius` when `c:roundedCorners` is true.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Layout/ChartAreaLayoutTests.cs asserts insets, the rounded-corner path radius and record defaults.

#### T17.03.02 — Title placement and automatic title rules

- Status: done
- Estimate: M
- Depends on: T17.03.01
- Spec: FR-CHR-011, FR-CHR-012, FR-CHR-013, SR-CHR-002
- Files: src/PowerSharp.Rendering/Charts/Layout/TitleLayout.cs, src/PowerSharp.Rendering/Charts/ChartStrings.cs
- Done when: Titles follow spec 17 §6.2.1 (explicit title, automatic title for single-series charts unless `autoTitleDeleted`, default texts from `ChartStrings`), are centered and wrapped at `TitleMaxWidthFraction`, and reserve height plus `ElementGap` unless overlaid.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Layout/TitleLayoutTests.cs covers explicit, automatic, deleted, multi-series default text, overlay and wrapping cases.

#### T17.03.03 — Legend band reservation and placement

- Status: done
- Estimate: S
- Depends on: T17.03.01
- Spec: FR-CHR-014, FR-CHR-015, SR-CHR-003
- Files: src/PowerSharp.Rendering/Charts/Layout/LegendBandLayout.cs
- Done when: Given a measured legend size (from S17.09 or a stub), the band for `r`, `l`, `t`, `b` and `tr` is reserved with `ElementGap`, centered as spec 17 §6.4.2 states, not reserved when overlaid or manually placed.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Layout/LegendBandLayoutTests.cs asserts the remaining rectangle and legend position for each position value, overlay and manual layout.

#### T17.03.04 — Data table band

- Status: done
- Estimate: M
- Depends on: T17.03.01
- Spec: FR-CHR-016, SR-CHR-006
- Files: src/PowerSharp.Rendering/Charts/Layout/DataTableLayout.cs
- Done when: The data table band below the inner plot area has a header row and one row per series (spec 17 §6.2.4), columns aligned to category slots, a series-name column with optional keys, and the category tick labels of the aligned axis are suppressed.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Layout/DataTableLayoutTests.cs asserts row heights, column alignment with slots and label suppression.

#### T17.03.05 — Outer plot area and centered plot regions

- Status: done
- Estimate: S
- Depends on: T17.03.02, T17.03.03, T17.03.04
- Spec: FR-CHR-017, FR-CHR-024, FR-CHR-025
- Files: src/PowerSharp.Rendering/Charts/Layout/PlotAreaLayout.cs
- Done when: The outer plot area is the remaining rectangle inset by `PlotAreaPadding`; pie, doughnut and of-pie use the largest centered square (of-pie: the two-plot box), radar the largest circle after reserving category-label space.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Layout/PlotAreaLayoutTests.cs asserts rectangles for wide, tall and square frames and each family.

### S17.04 — Manual layout and iterative inner plot area

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.03
- Spec: FR-CHR-018..023, SR-CHR-004, SR-CHR-005
- Story: As a developer editing existing decks, I want manually positioned plot areas, titles and legends to stay where the author put them, so that edited charts keep their design.
- Acceptance criteria:
  1. Edge and factor modes for x, y, w and h produce the rectangles of spec 17 §6.2.2.
  2. Inner and outer plot-area targets match reference renders within 1.5 pt.
  3. The iterative pass converges within four passes on the whole corpus or reports PS1701.

#### T17.04.01 — Manual layout evaluator

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-CHR-020, FR-CHR-022, SR-CHR-004
- Files: src/PowerSharp.Rendering/Charts/Layout/ManualLayoutEvaluator.cs
- Done when: The evaluator implements the mode table of spec 17 §6.2.2 for every element kind, using only x and y for titles, axis titles and display-units labels, and factor offsets for data and trendline labels.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Layout/ManualLayoutEvaluatorTests.cs tables all mode combinations and element kinds, including absent w and h.

#### T17.04.02 — Plot-area inner and outer targets

- Status: done
- Estimate: S
- Depends on: T17.04.01
- Spec: FR-CHR-021, SR-CHR-005
- Files: src/PowerSharp.Rendering/Charts/Layout/PlotAreaLayout.cs
- Done when: A manual inner target fixes the inner plot area and places bands outside it; an outer target fixes the outer area and derives the inner area by the iterative pass; the plot-area fill is drawn on the inner area.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Layout/PlotAreaTargetTests.cs asserts both targets and that the fill path equals the inner rectangle.

#### T17.04.03 — Iterative pass with convergence

- Status: done
- Estimate: M
- Depends on: T17.04.02
- Spec: FR-CHR-018, FR-CHR-019
- Files: src/PowerSharp.Rendering/Charts/Layout/ChartLayoutEngine.cs, src/PowerSharp.Rendering/Charts/Layout/AxisBandMeasurer.cs
- Done when: The engine runs the pass loop of spec 17 §6.2.3 with axis scaling and label measurement callbacks, stops when every edge moves less than 0.25 pt, stops after `MaxLayoutIterations` with `Converged` false and PS1701 otherwise, and enlarges bands for overhanging end labels.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Layout/ChartLayoutEngineTests.cs uses fake axes whose label widths depend on length to assert convergence, the non-convergence path and overhang handling.

#### T17.04.04 — Clamping and fallback of invalid layouts

- Status: done
- Estimate: XS
- Depends on: T17.04.01
- Spec: FR-CHR-023
- Files: src/PowerSharp.Rendering/Charts/Layout/ManualLayoutEvaluator.cs
- Done when: Manual rectangles are clamped to the chart area; rectangles still of non-positive size fall back to automatic layout with PS1704.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Layout/ManualLayoutClampTests.cs covers negative sizes, rectangles outside the frame and NaN inputs.

### S17.05 — Linear value-axis scaling

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.04, S16.24
- Spec: FR-CHR-030..040, FR-CHR-049, SR-CHR-011, SR-CHR-017, SR-CHR-018
- Story: As a data-report developer, I want automatic axis bounds and units to match PowerPoint's, so that converted and generated charts show the same scale readers expect.
- Acceptance criteria:
  1. The zero-baseline, headroom and narrow-range rules produce the documented bounds for the synthetic table in the tests.
  2. Tick values never show floating-point residue.
  3. Stacked, percent-stacked and display-unit axes scale as spec 17 §6.3 states.

#### T17.05.01 — Scaling parameters and nice numbers

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-CHR-034, FR-CHR-036, FR-CHR-049
- Files: src/PowerSharp.Rendering/Charts/Axes/AxisScalingParameters.cs, src/PowerSharp.Rendering/Charts/Axes/NiceNumbers.cs
- Done when: `AxisScalingParameters` holds the defaults of spec 17 §6.1; `NiceNumbers` returns the smallest mantissa × 10^k at or above a raw step, floors and ceils to a unit, and generates tick values in integer arithmetic rounded to 15 significant digits.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Axes/NiceNumbersTests.cs covers steps from 1e−9 to 1e15, negative bounds and the 0.1 + 0.2 residue case.

#### T17.05.02 — Automatic bounds rules

- Status: done
- Estimate: M
- Depends on: T17.05.01
- Spec: FR-CHR-031, FR-CHR-032, FR-CHR-033
- Files: src/PowerSharp.Rendering/Charts/Axes/LinearAxisScaler.cs
- Done when: The five cases of the spec 17 §6.3.2 table are implemented with `ZeroBaselineRatio`, `HeadroomFraction` and `NarrowRangeExtension`.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Axes/LinearAxisScalerBoundsTests.cs has at least 40 cases across the five rows, including values exactly at the 1/6 threshold.

#### T17.05.03 — Interval budget and rounding iteration

- Status: done
- Estimate: M
- Depends on: T17.05.02
- Spec: FR-CHR-034, FR-CHR-035, FR-CHR-036
- Files: src/PowerSharp.Rendering/Charts/Axes/LinearAxisScaler.cs
- Done when: The interval budget is derived from axis length and label extent (vertical: line heights; horizontal: widest label plus one em), the major unit is the smallest nice step within the budget, rounding repeats up to `MaxRoundingIterations`, and the minor unit is major / `MinorDivisions`.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Axes/LinearAxisScalerUnitTests.cs asserts majors for axis lengths 60 to 600 pt with fixed label extents and the re-rounding case.

#### T17.05.04 — Fixed bounds, fixed units and degenerate data

- Status: done
- Estimate: S
- Depends on: T17.05.03
- Spec: FR-CHR-037, FR-CHR-038, SR-CHR-011, SR-CHR-017
- Files: src/PowerSharp.Rendering/Charts/Axes/LinearAxisScaler.cs
- Done when: Fixed `c:min`, `c:max`, `c:majorUnit` and `c:minorUnit` are honoured with the other values computed relative to them; inconsistent fixed bounds give PS1704 and automatic scaling; empty, constant and all-zero data follow spec 17 §6.3.4.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Axes/FixedAndDegenerateScalingTests.cs covers each fixed combination and each degenerate case.

#### T17.05.05 — Stacked, percent-stacked and display units

- Status: done
- Estimate: S
- Depends on: T17.05.03
- Spec: FR-CHR-039, FR-CHR-040, SR-CHR-018
- Files: src/PowerSharp.Rendering/Charts/Axes/StackedRangeCalculator.cs, src/PowerSharp.Rendering/Charts/Axes/DisplayUnits.cs
- Done when: Stacked groups scale on per-category positive and negative sums, percent-stacked groups on 0 to 1 or −1 to 1, and display units divide label values by built-in or custom divisors without changing the scale.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Axes/StackedRangeTests.cs and DisplayUnitsTests.cs assert ranges with mixed signs and label values for each built-in unit.

### S17.06 — Log, date and category axes, crossing and secondary axes

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.05
- Spec: FR-CHR-041..048, SR-CHR-010, SR-CHR-012, SR-CHR-016, SR-CHR-019..021
- Story: As a data-report developer, I want logarithmic, date and category axes and axis crossings to behave like PowerPoint's, so that scientific, time-series and combination charts read correctly.
- Acceptance criteria:
  1. Log axes scale by whole powers and skip non-positive values with PS1702.
  2. Date axes pick base and major units per spec 17 §6.3.6.
  3. Crossing rules of the spec 17 §6.3.8 table hold for value and category axes, reversed or not.

#### T17.06.01 — Logarithmic axes

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-CHR-041
- Files: src/PowerSharp.Rendering/Charts/Axes/LogAxisScaler.cs
- Done when: Bounds are whole powers of `logBase` around the positive values; major unit is multiplicative (default base); automatic minor ticks at j × b^n for integer bases up to 10; non-positive values are dropped with PS1702; `autoZero` crosses at the minimum.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Axes/LogAxisScalerTests.cs covers bases 2, 10 and 1000, a single decade, explicit units and non-positive data.

#### T17.06.02 — Date axes

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-CHR-042, FR-CHR-043, SR-CHR-020
- Files: src/PowerSharp.Rendering/Charts/Axes/DateAxisScaler.cs
- Done when: Base unit detection (years, months, days), automatic bounds truncated to the base unit, major unit chosen from the candidate lists within the interval budget, explicit time units honoured, both date systems supported, and `c:auto` category axes with all-date categories become date axes.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Axes/DateAxisScalerTests.cs covers daily, monthly, yearly and irregular series, the 1904 system and explicit units.

#### T17.06.03 — Category positions and orientation

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-CHR-044, FR-CHR-045, SR-CHR-019
- Files: src/PowerSharp.Rendering/Charts/Axes/CategoryAxisMapper.cs
- Done when: `between` and `midCat` positions, single-category centering, `tickMarkSkip`, and `maxMin` reversal of positions and sides are implemented.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Axes/CategoryAxisMapperTests.cs asserts positions and tick positions for n = 1, 2 and 12 in both orientations.

#### T17.06.04 — Crossing rules

- Status: done
- Estimate: S
- Depends on: T17.06.01, T17.06.03
- Spec: FR-CHR-046, SR-CHR-012, SR-CHR-016, SR-CHR-010
- Files: src/PowerSharp.Rendering/Charts/Axes/AxisCrossing.cs
- Done when: `autoZero`, `min`, `max` and `crossesAt` are resolved for value and category crossing axes with clamping, `c:axPos` is used only for deleted or absent crossing axes, and deleted axes still position their series.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Axes/AxisCrossingTests.cs tables every row of the spec 17 §6.3.8 table with normal and reversed orientation.

#### T17.06.05 — Secondary axes and scatter x axes

- Status: done
- Estimate: S
- Depends on: T17.06.04
- Spec: FR-CHR-047, FR-CHR-048, SR-CHR-021
- Files: src/PowerSharp.Rendering/Charts/Axes/AxisSetBuilder.cs
- Done when: Primary, secondary and series axes are assembled per plot area; secondary axes scale only from secondary groups; a deleted secondary category axis reuses primary categories; scatter and bubble x axes use the value scaler, with index x values for series with non-numeric x.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Axes/AxisSetBuilderTests.cs covers a column-plus-line combo on two axes, a deleted secondary category axis and a scatter series with text x values.

### S17.07 — Axis-scaling calibration against PowerPoint

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.06, T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: TR-CHR-020, FR-CHR-030
- Story: As the project owner, I want the scaling constants proven against PowerPoint, so that axis bounds match on real decks rather than on assumptions.
- Acceptance criteria:
  1. At least 300 team-made cases have PowerPoint-recorded minimum, maximum and major unit values.
  2. The table-driven test passes for every case or the case is listed with an explained deviation.
  3. Spec 17 §6.1 shows the calibrated constants.

#### T17.07.01 — Axis-scaling corpus and recording macro

- Status: todo
- Estimate: M
- Depends on: none
- Spec: TR-CHR-020
- Files: corpus/charts/axis-scaling/README.md, corpus/charts/axis-scaling/cases.json, tools/ChartCorpus/RecordAxisScales.bas
- Done when: A generator writes team-made decks for the case matrix (signs, magnitudes 1e−6 to 1e12, stacked, percent-stacked, log, date, frame heights 120 to 540 pt), and a PowerPoint VBA macro run by the team records `MinimumScale`, `MaximumScale` and `MajorUnit` per axis into `cases.json`; provenance and licensing follow S36.02.
- Tests: Manual: the macro run log and the case count (≥ 300) are recorded in the PR.

#### T17.07.02 — Table-driven scaling test

- Status: todo
- Estimate: S
- Depends on: T17.07.01
- Spec: TR-CHR-020
- Files: tests/PowerSharp.Rendering.Tests/Charts/Axes/AxisScalingCorpusTests.cs
- Done when: Each case is laid out with the corpus deck's fonts and compared with the recorded values (exact for bounds and units after rounding to 12 significant digits).
- Tests: The test file itself, run in CI; failures name the case and both values.

#### T17.07.03 — Calibrate constants and update the spec

- Status: todo
- Estimate: M
- Depends on: T17.07.02
- Spec: FR-CHR-030, TR-CHR-020
- Files: src/PowerSharp.Rendering/Charts/Axes/AxisScalingParameters.cs, docs/spec/17-charts-rendering.md
- Done when: Mismatching cases are analysed, constants or rules are adjusted (including the interval-budget spacing), spec 17 §6.1 and §6.3 are updated in the same change, and remaining deviations are listed in an open question.
- Tests: AxisScalingCorpusTests passes with the updated constants.

### S17.08 — Tick labels, axis titles, gridlines and tick marks

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.06, S16.24
- Spec: FR-CHR-050..061, FR-CHR-063..066, SR-CHR-013..015, SR-CHR-022, RR-CHR-180..182
- Story: As a reader of generated reports, I want axis labels that are formatted, rotated, wrapped and skipped the way PowerPoint does it, so that crowded charts stay legible and familiar.
- Acceptance criteria:
  1. Category-label fitting chooses the same strategy as the reference renders on the label corpus.
  2. Multi-level category axes draw grouped labels with dividers.
  3. Gridlines, tick marks and axis titles match the reference renders within 1 pt.

#### T17.08.01 — Value tick labels

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-CHR-050, FR-CHR-056
- Files: src/PowerSharp.Rendering/Charts/Axes/ValueTickLabeler.cs
- Done when: Labels are formatted with the axis format or the first series' source format through the E16 number formatter, percent-stacked axes default to `0%`, display divisors apply, and labels are never skipped.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Axes/ValueTickLabelerTests.cs covers General, currency, percent, date and display-unit cases.

#### T17.08.02 — Category label fitting

- Status: done
- Estimate: L
- Depends on: none
- Spec: FR-CHR-051, FR-CHR-052, FR-CHR-053, FR-CHR-054, FR-CHR-055
- Files: src/PowerSharp.Rendering/Charts/Axes/CategoryLabelFitter.cs
- Done when: The ordered strategy of spec 17 §6.5.2 (one line, wrap, −45°, −90°, skip) is implemented for horizontal axes, explicit rotation and explicit skips are honoured, and vertical category axes wrap within `MaxCategoryBandFraction` and skip by block height.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Axes/CategoryLabelFitterTests.cs covers each step with synthetic widths, explicit rotations of 30° and −90°, explicit skips and a vertical axis (TR-CHR-027).

#### T17.08.03 — Multi-level category labels

- Status: done
- Estimate: M
- Depends on: T17.08.02
- Spec: FR-CHR-057, FR-CHR-058, RR-CHR-182
- Files: src/PowerSharp.Rendering/Charts/Axes/MultiLevelLabelLayout.cs
- Done when: Levels are laid out innermost first, outer labels centered over their child spans and wrapped, divider lines drawn at group boundaries, and `noMultiLvlLbl` joins level texts in one row.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Axes/MultiLevelLabelLayoutTests.cs covers two and three levels, empty outer labels and the joined mode.

#### T17.08.04 — Label alignment, offset and position

- Status: done
- Estimate: S
- Depends on: T17.08.02
- Spec: FR-CHR-059, FR-CHR-060, FR-CHR-064
- Files: src/PowerSharp.Rendering/Charts/Axes/TickLabelPlacer.cs
- Done when: `lblAlgn`, `lblOffset` and `tickLblPos` (`nextTo`, `low`, `high`, `none`) position labels, and end labels that would leave the chart area enlarge the axis band.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Axes/TickLabelPlacerTests.cs asserts boxes for each value with an axis crossing in the middle of the plot.

#### T17.08.05 — Axis titles and display-units labels

- Status: done
- Estimate: S
- Depends on: T17.08.04
- Spec: FR-CHR-061, FR-CHR-063, SR-CHR-022
- Files: src/PowerSharp.Rendering/Charts/Axes/AxisTitleLayout.cs
- Done when: Axis titles sit outside tick labels, centered on the band, with default texts and −90° default rotation for vertical axes; display-units labels sit beside value labels with the unit name or their own text.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Axes/AxisTitleLayoutTests.cs covers the four axis positions and both label sources.

#### T17.08.06 — Axis lines, tick marks and gridlines

- Status: done
- Estimate: S
- Depends on: T17.08.04
- Spec: SR-CHR-013, SR-CHR-014, SR-CHR-015, RR-CHR-180, RR-CHR-181
- Files: src/PowerSharp.Rendering/Charts/Axes/AxisEmitter.cs
- Done when: Axis lines at the crossing position, major and minor tick marks (`cross`, `in`, `out`, `none`) of the provisional lengths, gridlines at ticks or slot boundaries, and tick labels at their boxes are emitted in the spec 17 §6.12 order.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Axes/AxisEmitterTests.cs snapshot-tests a column chart and a scatter chart with all gridlines and tick-mark kinds.

#### T17.08.07 — Radar and series-axis labels

- Status: done
- Estimate: S
- Depends on: T17.08.06
- Spec: FR-CHR-065, FR-CHR-066
- Files: src/PowerSharp.Rendering/Charts/Axes/RadarAxisLayout.cs, src/PowerSharp.Rendering/Charts/ThreeD/SpaceAxisLayout.cs
- Done when: Radar category labels sit outside the web aligned away from the center with value labels on the first spoke; 3D series-axis labels show series names with `tickLblSkip`.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Axes/RadarAxisLayoutTests.cs asserts label boxes for 5, 8 and 12 categories, and tests/PowerSharp.Rendering.Tests/Charts/ThreeD/ThreeDSceneFitterTests.cs a 2-series depth axis.

### S17.09 — Legend layout and rendering

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.03
- Spec: FR-CHR-070..078, SR-CHR-003, RR-CHR-190, TR-CHR-024
- Story: As a document-generation developer, I want legends with the same entries, order, keys and wrapping as PowerPoint, so that readers can match series to colors.
- Acceptance criteria:
  1. Entry lists follow the seven rules of spec 17 §6.4.1 for every chart kind in the corpus.
  2. Horizontal and vertical flows wrap and truncate as specified, with truncation counted.
  3. Keys match the series kind table of spec 17 §6.4.3.

#### T17.09.01 — Legend item ordering from Legend.GetEntries

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-CHR-070, FR-CHR-071, FR-CHR-072, FR-CHR-073
- Files: src/PowerSharp.Rendering/Charts/Legend/LegendItemOrdering.cs
- Done when: The legend takes its items from E16's `Legend.GetEntries()` unchanged in content, text and index, drops deleted items, reverses the drawing order of stacked column and area series items in vertical flows, and localizes automatic texts through `ChartStrings`; no entry list is built locally.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Legend/LegendItemOrderingTests.cs covers deleted items, the stacked reversal with unchanged indices, localization, and of-pie, branch and color-scale items.

#### T17.09.02 — Flows, sizes and truncation

- Status: done
- Estimate: M
- Depends on: T17.09.01
- Spec: FR-CHR-074, FR-CHR-075, FR-CHR-076
- Files: src/PowerSharp.Rendering/Charts/Legend/LegendLayouter.cs
- Done when: Vertical legends are one column bounded by `LegendMaxWidthFraction` with wrapped text; horizontal legends are row-major grids bounded by `LegendMaxHeightFraction`; manual sizes are honoured; entries beyond the bounds are truncated and counted.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Legend/LegendLayouterTests.cs covers 3, 12 and 60 entries in both flows and a manual rectangle.

#### T17.09.03 — Keys, entry formatting and emission

- Status: done
- Estimate: S
- Depends on: T17.09.02
- Spec: FR-CHR-077, FR-CHR-078, RR-CHR-190
- Files: src/PowerSharp.Rendering/Charts/Legend/LegendEmitter.cs
- Done when: The legend box, keys per series kind (swatch, line with marker, marker, bubble, gradient bar) and per-entry text formats are emitted.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Legend/LegendEmitterTests.cs snapshot-tests keys for column, line with markers, scatter markers only, bubble, surface band and region map.

#### T17.09.04 — Legend and draw-order corpus checks

- Status: todo
- Estimate: S
- Depends on: T17.09.03, S36.04
- Spec: TR-CHR-024
- Files: corpus/charts/legend-order/README.md, tests/PowerSharp.Rendering.Tests/Visual/Charts/LegendOrderVisualTests.cs
- Done when: Team-made combination, stacked and trendline charts with right, top and bottom legends have reference renders, and visual tests confirm entry order and series draw order; deviations update spec 17 §6.4.1 and §6.12.
- Tests: The visual test file; results recorded in the PR.

### S17.10 — Bar and column family

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.08
- Spec: RR-CHR-020..024, SR-CHR-030
- Story: As a data-report developer, I want clustered, stacked and percent-stacked bars and columns drawn exactly, so that the most common business charts look right.
- Acceptance criteria:
  1. Bar widths and offsets follow the gap-width and overlap formula for 1 to 6 series.
  2. Negative values, inverted fills and series lines render as in the reference renders.
  3. Horizontal bars order categories and series from the crossing point outward.

#### T17.10.01 — Clustered geometry

- Status: done
- Estimate: M
- Depends on: none
- Spec: RR-CHR-020, RR-CHR-021, SR-CHR-030
- Files: src/PowerSharp.Rendering/Charts/Families/Bar/BarGeometry.cs, src/PowerSharp.Rendering/Charts/Families/Bar/BarFamilyRenderer.cs
- Done when: Bar width, cluster width and bar offsets follow spec 17 §6.9.1 for any gap width (0 to 500) and overlap (−100 to 100), bars grow from the base line, and later series overlap earlier ones.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/BarGeometryTests.cs tables widths and offsets; a display-list snapshot for a 3-series clustered column chart.

#### T17.10.02 — Stacked and percent-stacked bars

- Status: done
- Estimate: S
- Depends on: T17.10.01
- Spec: RR-CHR-020
- Files: src/PowerSharp.Rendering/Charts/Families/Bar/BarStacking.cs
- Done when: Positive and negative values stack separately from the base line in series order, and percent stacking divides by the category's absolute sum.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/BarStackingTests.cs covers mixed signs, zeros and blanks.

#### T17.10.03 — Horizontal bars and date-axis bars

- Status: done
- Estimate: S
- Depends on: T17.10.01
- Spec: RR-CHR-020, RR-CHR-022
- Files: src/PowerSharp.Rendering/Charts/Families/Bar/BarFamilyRenderer.cs
- Done when: `barDir bar` swaps axes with the first category and series nearest the crossing point; bars on date axes are centered on their dates with the base-unit slot width.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/HorizontalAndDateBarTests.cs snapshot-tests both cases with reversed orientation.

#### T17.10.04 — Series lines and inverted negative fills

- Status: done
- Estimate: S
- Depends on: T17.10.02
- Spec: RR-CHR-023, RR-CHR-024
- Files: src/PowerSharp.Rendering/Charts/Families/Bar/BarDecorations.cs
- Done when: Stacked groups draw series lines between adjacent categories; `invertIfNegative` bars use the `c14:invertSolidFillFmt` color or white, keeping the outline.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/BarDecorationsTests.cs asserts series-line endpoints and inverted fills with and without the extension.

### S17.11 — Line, area, scatter and stock families

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.08
- Spec: RR-CHR-040..043, RR-CHR-060, RR-CHR-061, RR-CHR-100, RR-CHR-110, SR-CHR-031, SR-CHR-032, SR-CHR-035, SR-CHR-036, TR-CHR-031
- Story: As a data-report developer, I want trend, area, scatter and stock charts drawn like PowerPoint's, so that time series and correlations read correctly.
- Acceptance criteria:
  1. Gaps, spans and zeros for blanks render per `dispBlanksAs`.
  2. Smoothed lines stay within 1 px at 96 DPI of the reference renders.
  3. Stock charts draw hi-low lines, up/down bars and volume columns.

#### T17.11.01 — Line polylines and blanks

- Status: done
- Estimate: S
- Depends on: none
- Spec: RR-CHR-040, RR-CHR-043, SR-CHR-031
- Files: src/PowerSharp.Rendering/Charts/Families/Line/LineFamilyRenderer.cs
- Done when: Standard, stacked and percent-stacked lines are drawn through category or date positions, broken or spanned per blank mode; series without lines still draw markers.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/LineFamilyTests.cs snapshot-tests each blank mode and a no-line series.

#### T17.11.02 — Smoothing spline

- Status: done
- Estimate: S
- Depends on: T17.11.01
- Spec: RR-CHR-041, TR-CHR-031
- Files: src/PowerSharp.Rendering/Charts/Geometry/ChartSpline.cs
- Done when: Smoothed segments are cubic Béziers with `SmoothingTension` control points, limited and with mirrored end points as spec 17 §6.9.2 says, shared by line and scatter series.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Geometry/ChartSplineTests.cs asserts control points for known inputs; the same file compares whole lines with what PowerPoint drew, within 0.12 pt.

#### T17.11.03 — Drop lines, hi-low lines and up/down bars

- Status: done
- Estimate: S
- Depends on: T17.11.01
- Spec: RR-CHR-042
- Files: src/PowerSharp.Rendering/Charts/Families/Line/LineDecorations.cs
- Done when: Drop lines reach the category axis line, hi-low lines span all series per category, and up/down bars use the group gap width with up and down formats.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/LineDecorationsTests.cs asserts geometry for 2 and 4 series.

#### T17.11.04 — Area polygons

- Status: done
- Estimate: S
- Depends on: none
- Spec: RR-CHR-060, RR-CHR-061, SR-CHR-032
- Files: src/PowerSharp.Rendering/Charts/Families/Area/AreaFamilyRenderer.cs
- Done when: Standard, stacked and percent-stacked areas are closed polygons from the base line or the previous series, blanks follow spec 17 §6.9.3, outlines include the base edge, and drop lines are drawn when enabled.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/AreaFamilyTests.cs snapshot-tests the three groupings with negative values.

#### T17.11.05 — Scatter

- Status: done
- Estimate: S
- Depends on: T17.11.02
- Spec: RR-CHR-100, SR-CHR-035
- Files: src/PowerSharp.Rendering/Charts/Families/Scatter/ScatterFamilyRenderer.cs
- Done when: Points at (x, y) with lines in data order, smoothing, markers and blank handling; `scatterStyle` is treated as a hint and series formats decide what is drawn.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/ScatterFamilyTests.cs covers all six styles and conflicting style versus format cases.

#### T17.11.06 — Stock

- Status: done
- Estimate: S
- Depends on: T17.11.03
- Spec: RR-CHR-110, SR-CHR-036
- Files: src/PowerSharp.Rendering/Charts/Families/Stock/StockFamilyRenderer.cs
- Done when: High-low-close, open-high-low-close and both volume variants draw hi-low lines, up/down bars, close markers and volume columns on the primary axis.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/StockFamilyTests.cs snapshot-tests the four stock presets.

### S17.12 — Pie, doughnut and of-pie families

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.03
- Spec: RR-CHR-070..075, SR-CHR-033, TR-CHR-022
- Story: As a document-generation developer, I want pies, doughnuts and of-pie charts with correct angles, explosion and splits, so that share charts match PowerPoint.
- Acceptance criteria:
  1. Slices start at 12 o'clock plus `firstSliceAng` and run clockwise.
  2. Exploded slices fit inside the plot region.
  3. Of-pie split modes, the Other slice and the secondary plot match the reference renders.

#### T17.12.01 — Pie slices and explosion

- Status: done
- Estimate: M
- Depends on: none
- Spec: RR-CHR-070, RR-CHR-071, RR-CHR-072
- Files: src/PowerSharp.Rendering/Charts/Families/Pie/PieGeometry.cs, src/PowerSharp.Rendering/Charts/Families/Pie/PieFamilyRenderer.cs
- Done when: Slice angles use absolute values, zero slices have zero width, explosion (series and point) offsets slices, that of the series shrinks the radius, and each slice is outlined separately.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/PieGeometryTests.cs asserts angles for `firstSliceAng` 0, 90 and 270, negative and zero values, and the radius under 40% explosion.

#### T17.12.02 — Doughnut rings

- Status: done
- Estimate: S
- Depends on: T17.12.01
- Spec: RR-CHR-073
- Files: src/PowerSharp.Rendering/Charts/Families/Pie/DoughnutFamilyRenderer.cs
- Done when: Rings are drawn from the inside out in series order with the hole size and per-ring normalization, and the outer ring explodes as spec 17 §6.9.5 says.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/DoughnutTests.cs asserts ring radii for 1 to 3 series and hole sizes 10 and 90.

#### T17.12.03 — Pie-of-pie and bar-of-pie

- Status: done
- Estimate: L
- Depends on: T17.12.01
- Spec: RR-CHR-074, TR-CHR-022
- Files: src/PowerSharp.Rendering/Charts/Families/Pie/OfPieFamilyRenderer.cs, corpus/charts/of-pie/README.md
- Done when: Split by position, value, percent, custom and auto; the Other slice is oriented toward the secondary plot; secondary size, gap and series lines follow spec 17 §6.9.6; the auto split rule is confirmed or corrected against team-made reference renders.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/OfPieTests.cs covers each split type and compares splits, sizes and series lines with what PowerPoint drew, within 0.12 pt.

#### T17.12.04 — Varied and uniform colors

- Status: done
- Estimate: XS
- Depends on: T17.12.01
- Spec: RR-CHR-075
- Files: src/PowerSharp.Rendering/Charts/Families/Pie/PieFamilyRenderer.cs
- Done when: Groups with `varyColors` color each point with its E16 automatic color; groups without use the series color for all points.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/PieColorTests.cs asserts paints for both settings.

### S17.13 — Radar, surface, bubble and markers

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.08
- Spec: RR-CHR-090, RR-CHR-120..122, RR-CHR-130..132, RR-CHR-140..142, SR-CHR-034, SR-CHR-037, SR-CHR-038, SR-CHR-040
- Story: As a data-report developer, I want radar, contour, bubble charts and markers drawn faithfully, so that less common chart types are usable too.
- Acceptance criteria:
  1. Radar webs, spokes and series styles match the reference renders.
  2. Contour bands are continuous across grid cells.
  3. Bubble diameters follow `sizeRepresents` and `bubbleScale`.

#### T17.13.01 — Radar

- Status: done
- Estimate: M
- Depends on: none
- Spec: RR-CHR-090, SR-CHR-034
- Files: src/PowerSharp.Rendering/Charts/Families/Radar/RadarFamilyRenderer.cs
- Done when: Spokes clockwise from 12 o'clock, polygon gridlines at major ticks, value scale from center, and `standard`, `marker` and `filled` styles are drawn.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/RadarTests.cs snapshot-tests the three styles with a negative axis minimum.

#### T17.13.02 — Contour and wireframe contour

- Status: done
- Estimate: L
- Depends on: none
- Spec: RR-CHR-120, RR-CHR-121, SR-CHR-037
- Files: src/PowerSharp.Rendering/Charts/Families/Surface/MarchingTriangles.cs, src/PowerSharp.Rendering/Charts/Families/Surface/ContourFamilyRenderer.cs
- Done when: Grid cells are split into triangles, clipped at band boundaries and filled per band (band formats or automatic band colors); wireframe contours draw only boundaries; band polygons are watertight across cells.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/MarchingTrianglesTests.cs asserts total band area equals the grid area within 1e−9 and shared edges match; snapshot test of a 10 × 10 contour.

#### T17.13.03 — Bubbles

- Status: done
- Estimate: S
- Depends on: none
- Spec: RR-CHR-130, RR-CHR-131, RR-CHR-132, SR-CHR-038
- Files: src/PowerSharp.Rendering/Charts/Families/Bubble/BubbleFamilyRenderer.cs
- Done when: Diameters follow spec 17 §6.9.11 for area and width scaling, negative bubbles render only with `showNegBubbles`, 3D bubbles use the radial highlight, bubbles draw in data order and clip to the plot.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/BubbleTests.cs asserts diameters for both modes and scales 50, 100 and 300.

#### T17.13.04 — Marker symbols

- Status: done
- Estimate: S
- Depends on: none
- Spec: RR-CHR-140, RR-CHR-141, RR-CHR-142, SR-CHR-040
- Files: src/PowerSharp.Rendering/Charts/Geometry/MarkerGeometry.cs
- Done when: All symbols of the spec 17 §6.9.12 table are generated at sizes 2 to 72 pt, stroke-only symbols use the marker line, picture markers use the blip fill, and markers are drawn after the series line.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Geometry/MarkerGeometryTests.cs snapshot-tests each symbol at 5 and 20 pt.

### S17.14 — 3D projection, solids and shading

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.08
- Spec: RR-CHR-150..153, RR-CHR-156, RR-CHR-157, FR-CHR-026, SR-CHR-044, TR-CHR-029
- Story: As a developer converting legacy decks, I want 3D charts projected, ordered and shaded like PowerPoint's, so that 3D charts from older decks stay recognizable.
- Acceptance criteria:
  1. Perspective and right-angle projections reproduce the 12-view rotation grid within the visual threshold.
  2. No nearer face is covered by a farther one for the six bar shapes within the schema angle ranges.
  3. 3D scenes fit the inner plot area with upright labels.

#### T17.14.01 — Projection math

- Status: done
- Estimate: M
- Depends on: none
- Spec: RR-CHR-150, SR-CHR-044
- Files: src/PowerSharp.Rendering/Charts/ThreeD/ChartProjection.cs
- Done when: Model-space dimensions from `depthPercent` and `hPercent` (or autoscale), rotation from `rotX` and `rotY` with clamping (PS1711), perspective with field of view `perspective` / 2, and oblique projection for `rAngAx` are implemented as spec 17 §6.10.1 to §6.10.3 state.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ThreeD/ChartProjectionTests.cs asserts projected corners for known views and clamping diagnostics.

#### T17.14.02 — Bar solids

- Status: done
- Estimate: M
- Depends on: T17.14.01
- Spec: RR-CHR-151
- Files: src/PowerSharp.Rendering/Charts/ThreeD/BarSolids.cs
- Done when: Box, cylinder (`CylinderSegments` facets), cone, cone-to-max, pyramid and pyramid-to-max solids are generated as convex faces with normals.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ThreeD/BarSolidsTests.cs asserts face counts, closure and frustum radii at given values.

#### T17.14.03 — Face ordering

- Status: done
- Estimate: M
- Depends on: T17.14.02
- Spec: RR-CHR-152
- Files: src/PowerSharp.Rendering/Charts/ThreeD/FaceOrdering.cs
- Done when: Bars are emitted in grid order according to the view direction, other faces are sorted by view-space centroid depth with deterministic tie-breaks, as spec 17 §6.10.6 states.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ThreeD/FaceOrderingTests.cs checks, for the 12-view grid, that rasterized depth order has no inversions for a 3 × 3 bar grid.

#### T17.14.04 — Lighting and shading

- Status: done
- Estimate: S
- Depends on: T17.14.02
- Spec: RR-CHR-153, RR-CHR-157, FR-CHR-215
- Files: src/PowerSharp.Rendering/Charts/ThreeD/FaceShading.cs
- Done when: Face colors are modulated by ambient plus diffuse lighting with the `Light` parameters, gradient fills by modulating stop colors and picture fills by a gray, partly transparent path over them (no layer and no effect, so output stays vector), and `a:sp3d` bevels are approximated by shading only.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ThreeD/FaceShadingTests.cs asserts modulated colors for front, top and side faces and that shaded gradient and picture faces emit no layer effects.

#### T17.14.05 — Fitting and 3D axis labels

- Status: done
- Estimate: M
- Depends on: T17.14.03
- Spec: FR-CHR-026, RR-CHR-156
- Files: src/PowerSharp.Rendering/Charts/ThreeD/ThreeDSceneFitter.cs
- Done when: The projected scene with axis labels is scaled uniformly and centered in the inner plot area inside the iterative pass, and labels, gridlines and titles are placed on projected axes and walls with upright text.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ThreeD/ThreeDSceneFitterTests.cs asserts the fitted bounds stay inside the plot area for the 12-view grid.

### S17.15 — 3D families, walls, floor and picture fills

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.14, S17.10, S17.12
- Spec: RR-CHR-154, RR-CHR-155, RR-CHR-122, RR-CHR-170..172, SR-CHR-045
- Story: As a developer converting legacy decks, I want every 3D chart preset drawn with its walls, floor and picture fills, so that no 3D chart renders blank.
- Acceptance criteria:
  1. All 3D presets of `ChartType` render on the 3D corpus within the visual threshold.
  2. Walls, floor and wall gridlines appear with their formats and thickness.
  3. Picture fills stretch, stack and stack-scale as specified.

#### T17.15.01 — 3D bar and column groups

- Status: done
- Estimate: M
- Depends on: none
- Spec: RR-CHR-151, RR-CHR-154
- Files: src/PowerSharp.Rendering/Charts/Families/Bar/Bar3DFamilyRenderer.cs
- Done when: Clustered, stacked, percent-stacked and standard (series rows) 3D bar and column groups place solids with `gapWidth` and `gapDepth` and use the S17.14 pipeline.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/Bar3DTests.cs snapshot-tests each grouping and each shape.

#### T17.15.02 — 3D line ribbons and 3D areas

- Status: done
- Estimate: S
- Depends on: none
- Spec: RR-CHR-154
- Files: src/PowerSharp.Rendering/Charts/Families/Line/Line3DFamilyRenderer.cs, src/PowerSharp.Rendering/Charts/Families/Area/Area3DFamilyRenderer.cs
- Done when: 3D lines are ribbons of row depth and 3D areas are extruded areas, including stacked and percent-stacked areas.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/Line3DAndArea3DTests.cs snapshot-tests each preset.

#### T17.15.03 — 3D pie

- Status: done
- Estimate: M
- Depends on: none
- Spec: RR-CHR-155
- Files: src/PowerSharp.Rendering/Charts/Families/Pie/Pie3DFamilyRenderer.cs
- Done when: The pie cylinder uses `Pie3DThicknessFraction` and `hPercent`, elevation from `rotX`, side faces in the spec 17 §6.10.7 order and exploded slices offset in the base plane.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/Pie3DTests.cs snapshot-tests elevations 15°, 30° and 75° with an exploded slice.

#### T17.15.04 — 3D surface

- Status: done
- Estimate: M
- Depends on: none
- Spec: RR-CHR-122
- Files: src/PowerSharp.Rendering/Charts/Families/Surface/Surface3DFamilyRenderer.cs
- Done when: Grid quads are projected, split at band boundaries, shaded and drawn back to front; wireframe surfaces draw grid and band lines only.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Families/Surface3DTests.cs snapshot-tests a 10 × 10 surface filled and wireframe.

#### T17.15.05 — Walls, floor and wall gridlines

- Status: done
- Estimate: S
- Depends on: none
- Spec: RR-CHR-170, RR-CHR-171
- Files: src/PowerSharp.Rendering/Charts/ThreeD/WallsAndFloor.cs
- Done when: Back wall, the viewer-facing side wall and the floor are drawn as slabs of `c:thickness` or planes, with major and minor value gridlines on the walls.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ThreeD/WallsAndFloorTests.cs asserts wall selection by `rotY` and slab thickness.

#### T17.15.06 — Picture fills on bars, walls and floor

- Status: done
- Estimate: S
- Depends on: T17.15.01, T17.15.05
- Spec: RR-CHR-172, SR-CHR-045
- Files: src/PowerSharp.Rendering/Charts/Scene/ChartPictureFill.cs
- Done when: `stretch`, `stack` and `stackScale` (with `pictureStackUnit`) fill bar faces, walls and floor, and `applyToFront`, `applyToSides` and `applyToEnd` select faces, for 2D and 3D bars.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Scene/ChartPictureFillTests.cs asserts tile counts and transforms for each mode.

### S17.16 — Data-label text composition

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.02, S16.24
- Spec: FR-CHR-080..085, FR-CHR-092..094, SR-CHR-008, SR-CHR-041
- Story: As a data-report developer, I want data labels with the same fields, separators and number formats as PowerPoint, so that labelled values read identically.
- Acceptance criteria:
  1. Field order, separators and formats match the label corpus.
  2. Rich-text labels keep their runs and update field values when data changes.
  3. Labels of blank, deleted and out-of-bounds points are not drawn.

#### T17.16.01 — Field composition and number formats

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-CHR-080, FR-CHR-081
- Files: src/PowerSharp.Rendering/Charts/Labels/DataLabelTextComposer.cs, src/PowerSharp.Rendering/Charts/Labels/DataLabelInput.cs, src/PowerSharp/Charts/Effective/DataLabelResolver.cs
- Done when: Fields are composed in the fixed order of spec 17 §6.6.1 with the effective separator (including line breaks), the value uses the label format, source format or General, and scatter and bubble use x and y values.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Labels/DataLabelTextComposerTests.cs tables every field combination for column, scatter and bubble series.

#### T17.16.02 — Percentages

- Status: done
- Estimate: XS
- Depends on: T17.16.01
- Spec: FR-CHR-082
- Files: src/PowerSharp/Charts/Effective/DataLabelShares.cs
- Done when: Percentages are computed only for pie, doughnut and of-pie groups from absolute values, formatted with `0%` by default, and ignored elsewhere.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Labels/PercentageLabelTests.cs covers negative values, zero totals and a column chart request.

#### T17.16.03 — Rich text and field runs

- Status: done
- Estimate: M
- Depends on: T17.16.01
- Spec: FR-CHR-083
- Files: src/PowerSharp.Rendering/Charts/Labels/RichLabelBuilder.cs
- Done when: `c:tx/c:rich` labels are laid out with their runs, and field runs of the seven types are replaced by current field text with the run's formatting.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Labels/RichLabelBuilderTests.cs asserts substituted text and preserved run properties after a value change.

#### T17.16.04 — Value from cells and legend keys in labels

- Status: done
- Estimate: S
- Depends on: T17.16.01
- Spec: FR-CHR-084, FR-CHR-085
- Files: src/PowerSharp.Rendering/Charts/Labels/DataLabelTextComposer.cs, src/PowerSharp.Rendering/Charts/Labels/DataLabelKey.cs
- Done when: Value-from-cells text comes from `c15:dlblRangeCache` (empty when missing) and `showLegendKey` draws the key before the text, sized to the first line.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Labels/ValueFromCellsTests.cs asserts cache lookups and key boxes.

#### T17.16.05 — Label visibility rules

- Status: done
- Estimate: S
- Depends on: T17.16.01
- Spec: FR-CHR-092, FR-CHR-093, FR-CHR-094, SR-CHR-008
- Files: src/PowerSharp.Rendering/Charts/Labels/DataLabelVisibility.cs
- Done when: Blank and not-plotted points get no label, `showDLblsOverMax` false hides labels beyond the axis bounds, deleted labels are skipped, and surface charts never draw labels.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Labels/DataLabelVisibilityTests.cs covers each rule.

### S17.17 — Data-label placement, leader lines and callouts

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.16, S17.10, S17.11, S17.12, S09.03
- Spec: FR-CHR-086..091, RR-CHR-200, RR-CHR-201, TR-CHR-028
- Story: As a document-generation developer, I want labels placed where PowerPoint places them, so that labelled charts look the same and pie labels do not collide.
- Acceptance criteria:
  1. Every valid position per family produces the box of spec 17 §6.6.3.
  2. Pie best-fit labels move outside when they do not fit and do not overlap afterwards when space allows.
  3. Callout pointers touch the anchor.

#### T17.17.01 — Position geometry per family

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-CHR-086
- Files: src/PowerSharp.Rendering/Charts/Labels/DataLabelPlacer.cs, src/PowerSharp.Rendering/Charts/Labels/DataLabelAnchor.cs, src/PowerSharp.Rendering/Charts/Labels/PlacedDataLabels.cs, src/PowerSharp.Rendering/Charts/Families/ChartPointLocator.cs
- Done when: The valid-position table and defaults of spec 17 §6.6.2 and the geometry of §6.6.3 are implemented for bars, markers, areas, pies, doughnuts, radar and chartEx families; invalid positions are replaced by the default with PS1704.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Labels/DataLabelPlacerTests.cs tables every family and position, including negative bars.

#### T17.17.02 — Pie best fit and collision resolution

- Status: done
- Estimate: M
- Depends on: T17.17.01
- Spec: FR-CHR-087, FR-CHR-088
- Files: src/PowerSharp.Rendering/Charts/Labels/PieLabelResolver.cs
- Done when: Best-fit labels go inside when the box fits the sector, otherwise outside; outside labels are de-overlapped per half by the two sweeps of spec 17 §6.6.4; labels of other families are never moved and overlaps are flagged.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Labels/PieLabelResolverTests.cs covers 3, 12 and 30 slices and asserts no remaining overlaps when space allows.

#### T17.17.03 — Manual positions and label sizes

- Status: done
- Estimate: S
- Depends on: T17.17.01
- Spec: FR-CHR-089
- Files: src/PowerSharp.Rendering/Charts/Labels/DataLabelPlacer.cs
- Done when: `c:dLbl/c:layout` offsets labels in factor mode and `c15:layout` sizes the box with wrapped text.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Labels/ManualLabelTests.cs asserts moved boxes and wrapped sizes.

#### T17.17.04 — Leader lines

- Status: done
- Estimate: S
- Depends on: T17.17.02, T17.17.03
- Spec: FR-CHR-090, RR-CHR-201
- Files: src/PowerSharp.Rendering/Charts/Labels/LeaderLines.cs
- Done when: Leader lines are drawn with their format when enabled and the label is farther than `LeaderLineMinDistance` from its anchor, from the anchor side to the nearest box point.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Labels/LeaderLinesTests.cs covers pie and column labels with and without the c15 flag.

#### T17.17.05 — Callout pointers and label boxes

- Status: done
- Estimate: M
- Depends on: T17.17.01
- Spec: FR-CHR-091, RR-CHR-200
- Files: src/PowerSharp.Rendering/Charts/Labels/CalloutLabel.cs
- Done when: Callout presets from `c15:spPr` are drawn through the preset geometry engine with pointer adjust values solved so the tip lands on the anchor, and label boxes draw their fill, outline and key.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Labels/CalloutLabelTests.cs asserts the tip position for the four wedge callouts.

### S17.18 — Trendlines and error bars

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.11, S17.10
- Spec: FR-CHR-100..108, FR-CHR-110..115, SR-CHR-042, SR-CHR-043, RR-CHR-210, RR-CHR-211, TR-CHR-023
- Story: As an analyst, I want trendlines, equations, R² and error bars computed exactly as PowerPoint shows them, so that the numbers on my slides are right.
- Acceptance criteria:
  1. Coefficients and R² match reference values within 1e−9 relative error.
  2. Equation and R² label texts match PowerPoint renders on team-made files.
  3. Error bars of every value type and direction draw as specified.

#### T17.18.01 — Linear, exponential, logarithmic, power and moving-average fits

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-CHR-100, FR-CHR-101, FR-CHR-102, FR-CHR-103
- Files: src/PowerSharp.Rendering/Charts/Analytics/TrendlineMath.cs, src/PowerSharp.Rendering/Charts/Analytics/ChartMath.cs
- Done when: The fits of spec 17 §6.7.1 and §6.7.2 are implemented on category-index or data x values, with domain checks reporting PS1703, and exposed through `ChartMath.FitTrendline`.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Analytics/TrendlineMathTests.cs uses recorded reference values for each type with and without a set intercept.

#### T17.18.02 — Polynomial fit by QR

- Status: done
- Estimate: M
- Depends on: T17.18.01
- Spec: FR-CHR-104
- Files: src/PowerSharp.Rendering/Charts/Analytics/PolynomialFit.cs
- Done when: Orders 2 to 6 are fitted on centered and scaled x with Householder QR, mapped back to x coefficients, constrained for a set intercept, lowered to the number of distinct x values less one, and rejected with PS1703 for fewer than two.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Analytics/PolynomialFitTests.cs includes ill-conditioned x (years around 2020) and exact polynomial data.

#### T17.18.03 — R² and label text

- Status: done
- Estimate: S
- Depends on: T17.18.02
- Spec: FR-CHR-106, FR-CHR-107
- Files: src/PowerSharp.Rendering/Charts/Analytics/TrendlineLabelFormatter.cs
- Done when: R² follows spec 17 §6.7.3 (none for moving averages) and equation and R² texts follow §6.7.4 with superscripts and the label number format.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Analytics/TrendlineLabelFormatterTests.cs asserts exact strings and superscript runs for each type.

#### T17.18.04 — Trendline domain, sampling and drawing

- Status: done
- Estimate: S
- Depends on: T17.18.03
- Spec: FR-CHR-105, FR-CHR-108, RR-CHR-210
- Files: src/PowerSharp.Rendering/Charts/Analytics/TrendlineRenderer.cs
- Done when: Forward and backward extend the domain, curves are sampled at most every 1 pt (at most 2,000 samples), lines are clipped, categories are added as spec 17 §6.7.5 states, and labels are placed at the right end or by manual layout.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Analytics/TrendlineRendererTests.cs asserts sample counts, domains and clipping on a log axis.

#### T17.18.05 — Error amounts

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-CHR-110, FR-CHR-111, FR-CHR-114
- Files: src/PowerSharp.Rendering/Charts/Analytics/ErrorBarMath.cs
- Done when: Fixed, percentage, standard deviation (centered on the mean), standard error and custom amounts follow the spec 17 §6.8 table, with n = 1 and missing custom values handled.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Analytics/ErrorBarMathTests.cs asserts amounts and centers for each type.

#### T17.18.06 — Error-bar drawing

- Status: done
- Estimate: S
- Depends on: T17.18.05
- Spec: FR-CHR-112, FR-CHR-113, FR-CHR-115, RR-CHR-211
- Files: src/PowerSharp.Rendering/Charts/Analytics/ErrorBarRenderer.cs
- Done when: Both, plus and minus directions, caps of `ErrorBarCapLength` unless `noEndCap`, x and y bars for scatter and bubble, value-direction bars elsewhere (horizontal for bar charts), and clipping including log-axis minimums are drawn.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Analytics/ErrorBarRendererTests.cs snapshot-tests column, bar and scatter series.

#### T17.18.07 — Reference values and PowerPoint label checks

- Status: done
- Estimate: S
- Depends on: T17.18.04, T17.18.06
- Spec: TR-CHR-023
- Files: tests/PowerSharp.Rendering.Tests/Charts/Analytics/Reference/trendline-reference.json, tests/PowerSharp.Rendering.Tests/Charts/Analytics/Reference/trendline-labels.json, corpus/charts/trendlines/README.md
- Done when: Reference coefficients computed offline in extended precision are checked in, team-made charts with every trendline and error-bar type were exported by PowerPoint as PDF, and label texts and bar extents are compared; outcomes update open question 4 of spec 17.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Analytics/TrendlineMathTests.cs and tests/PowerSharp.Rendering.Tests/Charts/Analytics/TrendlineLabelFormatterTests.cs, driven by the two JSON files.

### S17.19 — Treemap and sunburst

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.03, S16.14
- Spec: FR-CHR-120..124, RR-CHR-230, RR-CHR-231, TR-CHR-026
- Story: As a data-report developer, I want hierarchical treemaps and sunbursts drawn with squarified tiles and rings, so that hierarchy charts from Excel render in my decks.
- Acceptance criteria:
  1. Tiles partition each parent with no overlap and good aspect ratios.
  2. Parent label layouts and branch colors match the reference renders.
  3. Sunburst angles start at 12 o'clock clockwise and sum to 360°.

#### T17.19.01 — Hierarchy aggregation

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-CHR-124
- Files: src/PowerSharp.Rendering/Charts/ChartEx/Hierarchy/ChartHierarchy.cs
- Done when: Category levels and size values become a node tree with aggregated sizes, iterative construction, ragged branches as leaves, and non-positive or non-finite sizes skipped with PS1710.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartEx/ChartHierarchyTests.cs covers ragged, duplicate-label and 64-level inputs.

#### T17.19.02 — Squarified layout

- Status: done
- Estimate: M
- Depends on: T17.19.01
- Spec: FR-CHR-120
- Files: src/PowerSharp.Rendering/Charts/ChartEx/Hierarchy/Squarify.cs
- Done when: The algorithm of spec 17 §6.11.1 lays out children sorted by size descending (stable) in each parent rectangle and is exposed through `ChartMath.Squarify`.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartEx/SquarifyTests.cs property-tests partition, no overlap and determinism on random inputs (TR-CHR-026), plus the worked example of Bruls et al.

#### T17.19.03 — Treemap labels and banners

- Status: done
- Estimate: S
- Depends on: T17.19.02
- Spec: FR-CHR-121, RR-CHR-230
- Files: src/PowerSharp.Rendering/Charts/ChartEx/TreemapFamilyRenderer.cs
- Done when: `banner`, `overlapping` and `none` parent labels are drawn, leaf labels are inset and hidden when a tile is shorter than one line, and tiles are inset by half their outline width.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartEx/TreemapRendererTests.cs snapshot-tests the three parent layouts.

#### T17.19.04 — Branch colors

- Status: done
- Estimate: XS
- Depends on: T17.19.02
- Spec: FR-CHR-122
- Files: src/PowerSharp.Rendering/Charts/ChartEx/Hierarchy/BranchColors.cs
- Done when: Each top-level branch takes the next automatic color from E16 and descendants inherit it, with `cx:dataPt` overrides applied per node.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartEx/BranchColorsTests.cs asserts colors for three branches and one override.

#### T17.19.05 — Sunburst

- Status: done
- Estimate: M
- Depends on: T17.19.01
- Spec: FR-CHR-123, RR-CHR-231
- Files: src/PowerSharp.Rendering/Charts/ChartEx/SunburstFamilyRenderer.cs
- Done when: Rings per level with `SunburstHoleRings`, proportional angles from 12 o'clock clockwise, shallow leaves kept on their own ring, and labels centered or rotated along the bisector are drawn.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartEx/SunburstTests.cs asserts angles summing to 360° and ring radii; a display-list snapshot.

### S17.20 — Histogram, Pareto and box-and-whisker

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.08, S16.14
- Spec: FR-CHR-125..133, RR-CHR-232, RR-CHR-233, TR-CHR-025
- Story: As an analyst, I want statistical chartEx charts binned and summarized exactly as Excel and PowerPoint do it, so that distributions on slides are correct.
- Acceptance criteria:
  1. Automatic, size and count binning plus underflow and overflow bins match the reference renders.
  2. Quartiles match the Hyndman–Fan reference tables for both methods.
  3. Pareto cumulative lines reach 100% on the secondary axis.

#### T17.20.01 — Histogram binning

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-CHR-125, FR-CHR-129
- Files: src/PowerSharp.Rendering/Charts/ChartEx/Statistics/HistogramBinner.cs
- Done when: Bin width from size, count or Scott's rule, bins from the minimum with right- or left-closed intervals, the single-bin degenerate case, and the `MaxHistogramBins` clamp with PS1712 are implemented and exposed through `ChartMath.ComputeHistogramBins`.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartEx/HistogramBinnerTests.cs covers each mode, boundary values on bin edges and the clamp.

#### T17.20.02 — Underflow, overflow, labels and aggregation

- Status: done
- Estimate: S
- Depends on: T17.20.01
- Spec: FR-CHR-126, FR-CHR-127, FR-CHR-128
- Files: src/PowerSharp.Rendering/Charts/ChartEx/Statistics/HistogramLabels.cs
- Done when: Underflow and overflow bins collect their values with "≤ u" and "> o" labels, bin labels use bracket notation with the axis format, and by-category aggregation sums values in first-occurrence order.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartEx/HistogramLabelsTests.cs asserts label strings and sums.

#### T17.20.03 — Pareto

- Status: done
- Estimate: S
- Depends on: T17.20.02
- Spec: FR-CHR-130, RR-CHR-232
- Files: src/PowerSharp.Rendering/Charts/ChartEx/ParetoFamilyRenderer.cs
- Done when: Columns are sorted descending, the `paretoLine` series is the cumulative percentage on a secondary axis fixed at 0% to 100%, and histogram and Pareto bars render on bin or category axes.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartEx/ParetoTests.cs asserts sort order, cumulative values and the axis range.

#### T17.20.04 — Quartile statistics

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-CHR-131
- Files: src/PowerSharp.Rendering/Charts/ChartEx/Statistics/BoxStatistics.cs
- Done when: Exclusive and inclusive quartiles, median, mean, IQR, whisker ends and outliers follow spec 17 §6.11.4 with clamping, exposed through `ChartMath.ComputeBoxStatistics`.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartEx/BoxStatisticsTests.cs matches the Hyndman–Fan tables for n = 1 to 10 and a data set with outliers.

#### T17.20.05 — Box-and-whisker glyphs

- Status: done
- Estimate: M
- Depends on: T17.20.04
- Spec: FR-CHR-132, FR-CHR-133, RR-CHR-233
- Files: src/PowerSharp.Rendering/Charts/ChartEx/BoxWhiskerFamilyRenderer.cs
- Done when: Boxes, median lines, whiskers with caps, mean markers, mean lines, inner points and outliers are drawn per visibility flags, with several series clustered per category.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartEx/BoxWhiskerRendererTests.cs snapshot-tests all flag combinations for two series.

### S17.21 — Waterfall, funnel, region map and chartEx integration

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.19, S17.20, S17.16
- Spec: FR-CHR-134..140, SR-CHR-050..055, RR-CHR-234..236
- Story: As a developer rendering modern decks, I want every chartEx chart drawn or, when that is impossible, replaced by its fallback, so that no chart silently disappears.
- Acceptance criteria:
  1. ChartEx titles, legends, axes and data labels use the classic engines.
  2. Waterfall subtotals, connector lines and kind colors match the reference renders.
  3. Region maps draw their fallback picture or placeholder with PS1706 when geometry is unavailable.

#### T17.21.01 — ChartEx plot area, axes, title and legend

- Status: done
- Estimate: M
- Depends on: none
- Spec: SR-CHR-050, SR-CHR-052, SR-CHR-054
- Files: src/PowerSharp.Rendering/Charts/ChartEx/ChartExLayoutAdapter.cs
- Done when: `cx:series@layoutId` selects renderers (hidden series excluded), `cx:axis` scaling and labels go through the S17.05 to S17.08 engines, and `cx:title` and `cx:legend` with `align` go through S17.03 and S17.09.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartEx/ChartExLayoutAdapterTests.cs covers each layout ID, a hidden series and `align` values.

#### T17.21.02 — Waterfall

- Status: done
- Estimate: M
- Depends on: T17.21.01
- Spec: FR-CHR-134, FR-CHR-135, FR-CHR-136, RR-CHR-234
- Files: src/PowerSharp.Rendering/Charts/ChartEx/WaterfallFamilyRenderer.cs
- Done when: Running totals, subtotal bars from the axis that reset the total, increase, decrease and total kind colors, legend kinds and connector lines follow spec 17 §6.11.5.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartEx/WaterfallTests.cs asserts bar extents for a start-change-subtotal-end sequence with negative totals.

#### T17.21.03 — Funnel

- Status: done
- Estimate: S
- Depends on: T17.21.01
- Spec: FR-CHR-137, RR-CHR-235
- Files: src/PowerSharp.Rendering/Charts/ChartEx/FunnelFamilyRenderer.cs
- Done when: Bars are centered, ordered top to bottom in data order with widths proportional to value over maximum, category labels on the vertical axis, non-positive values drawn as nothing.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartEx/FunnelTests.cs asserts bar boxes for five categories.

#### T17.21.04 — Region map fallback path

- Status: done
- Estimate: S
- Depends on: T17.21.01
- Spec: FR-CHR-138, FR-CHR-139
- Files: src/PowerSharp.Rendering/Charts/ChartEx/RegionMapFamilyRenderer.cs
- Done when: Without decodable `cx:geoCache` geometry the frame's `mc:Fallback` picture is drawn, or a placeholder with the chart title and a note, and PS1706 is reported; no geographic data is fetched or bundled.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartEx/RegionMapFallbackTests.cs covers both fallbacks and asserts no resolver call.

#### T17.21.05 — Region map from decoded geometry

- Status: done
- Estimate: L
- Depends on: T17.21.04
- Spec: FR-CHR-140, RR-CHR-236
- Files: src/PowerSharp.Rendering/Charts/ChartEx/RegionMapGeometry.cs, src/PowerSharp.Rendering/Charts/ChartEx/MapProjections.cs
- Done when: Subject to open question 1 of spec 17, decoded regions are projected (mercator, miller, robinson, albers), fitted, colored from the two- or three-color scale, labelled per `regionLabelLayout`, with a gradient color-scale legend; if the owner decides against decoding, the task is marked `wont-do` with that decision.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartEx/RegionMapGeometryTests.cs asserts projection formulas and color interpolation on synthetic polygons.

#### T17.21.06 — ChartEx data labels and per-point fills

- Status: done
- Estimate: S
- Depends on: T17.21.02, T17.21.03
- Spec: SR-CHR-051, SR-CHR-053, SR-CHR-055
- Files: src/PowerSharp.Rendering/Charts/ChartEx/ChartExLabelAdapter.cs
- Done when: `cx:dataLabels` (position, format, visibility, separator, per-point labels and hidden labels), `cx:layoutPr` flags and `cx:dataPt` fills are routed to the classic label engine and the family renderers.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartEx/ChartExLabelAdapterTests.cs asserts composed texts and positions for waterfall, funnel and treemap labels.

### S17.22 — Computed layout API

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.04, S17.08, S17.09, S17.17
- Spec: FR-CHR-150..154, IR-CHR-001, IR-CHR-002, IR-CHR-003, NFR-CHR-006
- Story: As a developer positioning content around charts, I want the actual positions of chart elements and the actual axis scale, so that I can align overlays, callouts and animations with what is drawn.
- Acceptance criteria:
  1. `GetActualLayout` returns every box and scale listed in spec 17 §3.3 for the corpus charts.
  2. Boxes equal the geometry used for drawing.
  3. Cached layouts are returned until the model changes.

#### T17.22.01 — ChartLayout records and population

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-CHR-151, FR-CHR-152, IR-CHR-001
- Files: src/PowerSharp.Rendering/Charts/ChartLayout.cs, src/PowerSharp.Rendering/Charts/ChartLayoutRecords.cs, src/PowerSharp.Rendering/PublicAPI.Unshipped.txt
- Done when: `ChartLayout`, `ChartBox`, `ChartTextLayout`, `LegendLayout`, `AxisLayout`, `AxisScale`, `TickLabelLayout`, `SeriesLayout`, `DataPointLayout`, `DataLabelLayout`, `TrendlineLayout` and `ErrorBarLayout` are public, sealed and immutable and are filled by the engine from its final pass.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartLayoutPopulationTests.cs asserts presence and consistency (inner inside outer inside chart area, labels attached to points) on one chart per family.

#### T17.22.02 — GetActualLayout and options

- Status: done
- Estimate: S
- Depends on: T17.22.01
- Spec: FR-CHR-150, IR-CHR-002, IR-CHR-003
- Files: src/PowerSharp.Rendering/Charts/ChartLayoutExtensions.cs, src/PowerSharp.Rendering/Charts/ChartLayoutOptions.cs
- Done when: `ChartFrame.GetActualLayout(ChartLayoutOptions?)` runs the engine with the options' fonts, parameters and strings, `IncludePoints` and `IncludeLabels` skip their boxes only, and options validate themselves.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/GetActualLayoutTests.cs asserts equality with the boxes captured during a slide render and the effect of both flags.

#### T17.22.03 — Hit testing

- Status: done
- Estimate: S
- Depends on: T17.22.01
- Spec: FR-CHR-153
- Files: src/PowerSharp.Rendering/Charts/ChartHitTester.cs
- Done when: `HitTest` returns the topmost drawn element at a point in reverse draw order with its chart ref steps (series, point, axis, legend entry, title, plot area).
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartHitTesterTests.cs probes points on a bar, a label over a bar, a legend entry and empty plot area.

#### T17.22.04 — Layout cache

- Status: done
- Estimate: S
- Depends on: T17.22.02
- Spec: FR-CHR-154, NFR-CHR-006
- Files: src/PowerSharp.Rendering/Charts/ChartLayoutCache.cs
- Done when: Layouts are cached in a `ConditionalWeakTable` keyed by chart with model version, parameter identity and font provider identity, recomputed after any mutation, and safe under concurrent reads.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartLayoutCacheTests.cs asserts reuse, invalidation after a data edit and an 8-thread read test; benchmark in benchmarks/PowerSharp.Benchmarks/Charts/ChartLayoutCacheBenchmarks.cs.

### S17.23 — Chart snapshot service

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.22, T01.09.03, S25.07, S29.01, S29.13
- Spec: FR-CHR-160..165, SR-CHR-060..063, IR-CHR-004, TR-CHR-030
- Story: As a writer implementer, I want a chart picture service, so that chartEx fallbacks, PPT OLE previews and ODP replacement images come from the same renderer.
- Acceptance criteria:
  1. PNG, EMF and SVG snapshots decode with the PowerSharp readers and have the requested size.
  2. Snapshot bytes are identical across runs and Tier 1 RIDs.
  3. The E16 chartEx writer obtains fallback pictures through the service.

#### T17.23.01 — Service and request types

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-CHR-160, IR-CHR-004
- Files: src/PowerSharp.Rendering/Charts/Snapshot/ChartSnapshotService.cs, src/PowerSharp.Rendering/Charts/Snapshot/ChartSnapshotRequest.cs, src/PowerSharp.Rendering/RenderingLayoutServices.cs
- Done when: `ChartSnapshotService` implements `IChartSnapshotService`, the request and result records exist, and `RenderingLayoutServices.Default` exposes the service.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Snapshot/ChartSnapshotServiceTests.cs asserts registration and request validation.

#### T17.23.02 — PNG snapshots

- Status: done
- Estimate: S
- Depends on: T17.23.01
- Spec: FR-CHR-161, FR-CHR-162, SR-CHR-060
- Files: src/PowerSharp.Rendering/Charts/Snapshot/ChartSnapshotRenderer.cs
- Done when: A chart-only display list is rasterized by the managed backend at the requested DPI with optional transparency and encoded by the deterministic PNG encoder with a pHYs chunk.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Snapshot/PngSnapshotTests.cs asserts pixel size, pHYs and transparency.

#### T17.23.03 — EMF and SVG snapshots

- Status: done
- Estimate: M
- Depends on: T17.23.02
- Spec: SR-CHR-061, SR-CHR-062
- Files: src/PowerSharp.Rendering/Charts/Snapshot/ChartSnapshotRenderer.cs, src/PowerSharp.Export.Svg/ (`WithVectorFormats`, which gives the service the writers of that package)
- Done when: EMF snapshots use the E29 EMF writer with the frame size as picture frame, SVG snapshots the E29 SVG writer with a point `viewBox`.
- Tests: tests/PowerSharp.Export.Svg.Tests/Charts/VectorSnapshotTests.cs re-reads EMF output with the E14 EMF interpreter and parses SVG output (TR-CHR-030).

#### T17.23.04 — Determinism, limits, cancellation and version metadata

- Status: done
- Estimate: S
- Depends on: T17.23.03
- Spec: FR-CHR-163, FR-CHR-165, SR-CHR-063
- Files: src/PowerSharp.Rendering/Charts/Snapshot/ChartSnapshotRenderer.cs
- Done when: Identical requests give identical bytes, limits raise `ResourceLimitExceededException` without partial output, cancellation is honoured, and results carry the model version.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Snapshot/SnapshotDeterminismTests.cs hashes repeated renders and tests a pixel-limit breach and a cancelled render.

#### T17.23.05 — ChartEx fallback integration

- Status: done
- Estimate: S
- Depends on: T17.23.04, S16.14
- Spec: FR-CHR-164
- Files: tests/PowerSharp.Integration.Tests/Charts/ChartExFallbackIntegrationTests.cs
- Done when: Saving a deck with an edited chartEx chart and `RenderingLayoutServices.Default` writes a fresh fallback picture produced by the service; without services the existing fallback is kept as E16 specifies.
- Tests: The integration test opens the saved package and compares the fallback image with a direct snapshot.

### S17.24 — AI surface: DeckView chart layout fields and vision marks

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.22, S38.02, S38.05, S16.26
- Spec: FR-CHR-170..174, FR-CHR-179, TR-CHR-035, TR-CHR-036, FR-AIX-010, FR-AIX-060
- Story: As an AI agent, I want the computed chart layout in my deck view and chart elements marked in vision renders, so that I can check whether my chart edits produced a readable chart.
- Acceptance criteria:
  1. `Describe` at Layout level shows `chart.layout` with plot area, axes scales and label counts; without rendering services `layoutAvailable` is false.
  2. Style level shows rendered series colors with theme slots.
  3. Vision renders with `MarkScope.ChartElements` mark chart elements whose bounds match the drawn pixels.

#### T17.24.01 — Layout-provider hook adapter

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-CHR-170, FR-CHR-172
- Files: src/PowerSharp.Rendering/Agent/View/ChartLayoutViewProvider.cs, src/PowerSharp.Rendering/RenderingLayoutServices.cs
- Done when: `ChartLayoutViewProvider` implements the DeckView layout-provider hook proposed in spec 17 §12.1 (or the shape API review settles on), and chart nodes get `layoutAvailable` false when no provider is passed.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/View/ChartLayoutViewProviderTests.cs asserts both paths on a one-chart deck.

#### T17.24.02 — Layout-level fields

- Status: done
- Estimate: M
- Depends on: T17.24.01
- Spec: FR-CHR-170
- Files: src/PowerSharp.Rendering/Agent/View/ChartLayoutViewProvider.cs, src/PowerSharp.Rendering/Agent/View/ChartLayoutViewContracts.cs
- Done when: `converged`, plot-area boxes in EMU and percent, title and legend boxes with counts, axes scales with automatic flags and label rotation, skip and hidden counts, data-label counts, series counts, trendline texts and diagnostic notes are emitted with deterministic rounding through source-generated JSON contracts.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/View/ChartLayoutFieldsTests.cs asserts field values and rounding for a combo chart.

#### T17.24.03 — Style-level colors and statistics

- Status: done
- Estimate: S
- Depends on: T17.24.02
- Spec: FR-CHR-171, FR-CHR-179
- Files: src/PowerSharp.Rendering/Agent/View/ChartLayoutViewProvider.cs
- Done when: Rendered series and point colors (theme slot and hex, at most 50 points per series) appear at Style level, and box statistics, histogram bins and waterfall totals at Full level.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/View/ChartStyleFieldsTests.cs asserts colors for theme and literal fills and statistics for a box-and-whisker chart.

#### T17.24.04 — DeckView snapshot tests

- Status: done
- Estimate: S
- Depends on: T17.24.03, S38.10
- Spec: TR-CHR-035
- Files: tests/PowerSharp.Rendering.Tests/Agent/View/ChartDeckViewSnapshotTests.cs, tests/PowerSharp.Rendering.Tests/Agent/View/Snapshots/
- Done when: Golden decks with every chart family have Layout and Style snapshots validated against the published DeckView schema.
- Tests: The snapshot test file.

#### T17.24.05 — Chart element marks

- Status: done
- Estimate: M
- Depends on: T17.24.01
- Spec: FR-CHR-173
- Files: src/PowerSharp.Rendering/Agent/Vision/ChartMarkProvider.cs
- Done when: With `MarkScope.ChartElements`, marks are placed in the order of spec 17 §12.2 (plot area, title, legend, axes, series, up to `MaxPointMarks` points) with refs from E16's chart steps and bounds from `ChartLayout`.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Vision/ChartMarkProviderTests.cs asserts mark order, refs and the point cap.

#### T17.24.06 — Crops to chart elements

- Status: done
- Estimate: S
- Depends on: T17.24.05
- Spec: FR-CHR-174
- Files: src/PowerSharp.Rendering/Agent/Vision/ChartCropResolver.cs, src/PowerSharp.Rendering/Agent/Errors/ChartAgentErrors.cs
- Done when: `Crop` with a chart element ref crops to its box plus padding; elements not drawn fail with PSA1701 and inapplicable steps with PSA1702, each with expected and found values and a catalog entry.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Vision/ChartCropResolverTests.cs covers a legend crop, a deleted axis (PSA1701) and `axis:value` on a pie (PSA1702).

#### T17.24.07 — Marks and boxes match drawn pixels

- Status: done
- Estimate: S
- Depends on: T17.24.05
- Spec: TR-CHR-036
- Files: tests/PowerSharp.Rendering.Tests/Agent/Vision/ChartMarksPixelTests.cs
- Done when: For a chart of each family, rendering each element alone confirms its pixels lie inside its `ChartLayout` box and mark bounds.
- Tests: The visual test file.

### S17.25 — AI surface: chart rendering lint

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.22, S38.04, S16.25
- Spec: FR-CHR-175..178, TR-CHR-034, FR-AIX-051, FR-AIX-052
- Story: As an AI agent, I want lint findings for unreadable charts with ready-to-apply fixes, so that I can repair overlapping labels, truncated legends and poor colors without guessing.
- Acceptance criteria:
  1. Rules PSL1701 to PSL1712 report findings with refs, measured values and thresholds from `LintOptions`.
  2. Applying the suggested operations clears or reduces each finding on its fixture.
  3. Chart text produces no duplicate PSL3823 or PSL3824 findings.

#### T17.25.01 — Chart lint infrastructure and PSL1701

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-CHR-175, FR-CHR-176, FR-CHR-177
- Files: src/PowerSharp.Rendering/Agent/Lint/Charts/ChartLintContext.cs, src/PowerSharp.Rendering/Agent/Lint/Charts/DataLabelOverlapRule.cs
- Done when: Chart rules run on the cached `ChartLayout`, report the frame ref and the most specific chart element ref, and PSL1701 detects label overlaps above 15% of the smaller label or with titles, tick labels and the legend, suggesting the operations of spec 17 §12.4.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/Charts/DataLabelOverlapRuleTests.cs with positive and negative fixtures and suggested-op application.

#### T17.25.02 — Label and legend rules PSL1702 to PSL1704

- Status: done
- Estimate: S
- Depends on: T17.25.01
- Spec: FR-CHR-175, FR-CHR-176
- Files: src/PowerSharp.Rendering/Agent/Lint/Charts/CategoryLabelRules.cs, src/PowerSharp.Rendering/Agent/Lint/Charts/LegendTruncatedRule.cs
- Done when: Skipped labels, labels rotated to −90° or wrapped to the line limit, and truncated legends are reported with counts and suggested operations.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/Charts/CategoryLabelRulesTests.cs and LegendTruncatedRuleTests.cs.

#### T17.25.03 — Series color distinctness PSL1705

- Status: done
- Estimate: M
- Depends on: T17.25.01
- Spec: FR-CHR-175, FR-CHR-176
- Files: src/PowerSharp.Rendering/Agent/Lint/Charts/SeriesColorDistinctnessRule.cs, src/PowerSharp.Rendering/Agent/Lint/Color/Ciede2000.cs, src/PowerSharp.Rendering/Agent/Lint/Color/ColorVisionDeficiency.cs
- Done when: ΔE00 is computed per Sharma et al. 2005, protanopia and deuteranopia are simulated with the Machado et al. 2009 severity-1.0 matrices, and pairs under the thresholds are reported with suggested accent changes.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/Color/Ciede2000Tests.cs uses the Sharma et al. test pairs; SeriesColorDistinctnessRuleTests.cs covers normal and simulated failures.

#### T17.25.04 — Text size and contrast rules PSL1706 to PSL1708

- Status: done
- Estimate: S
- Depends on: T17.25.01
- Spec: FR-CHR-175, FR-CHR-176, FR-CHR-178
- Files: src/PowerSharp.Rendering/Agent/Lint/Charts/ChartTextRules.cs, src/PowerSharp.Rendering/Agent/Lint/Charts/ChartNonTextContrastRule.cs
- Done when: Chart text below `MinChartTextSize`, text contrast below WCAG thresholds against the effective background, and unoutlined fills below 3:1 are reported; generic PSL3823 and PSL3824 skip chart-internal text.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/Charts/ChartTextRulesTests.cs asserts findings and the absence of duplicate generic findings.

#### T17.25.05 — Plot, clipping and drawing rules PSL1709 to PSL1712

- Status: done
- Estimate: S
- Depends on: T17.25.01
- Spec: FR-CHR-175, FR-CHR-176
- Files: src/PowerSharp.Rendering/Agent/Lint/Charts/PlotAreaRules.cs, src/PowerSharp.Rendering/Agent/Lint/Charts/ChartElementNotDrawnRule.cs
- Done when: Small plot areas, values clipped by fixed bounds, values not plotted on log axes and elements not drawn (from PS1703, PS1705, PS1706, PS1707) are reported with suggested operations.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/Charts/PlotAreaRulesTests.cs and ChartElementNotDrawnRuleTests.cs.

#### T17.25.06 — Suggested-operation verification and catalog entries

- Status: done
- Estimate: S
- Depends on: T17.25.02, T17.25.03, T17.25.04, T17.25.05
- Spec: TR-CHR-034, FR-AIX-091
- Files: tests/PowerSharp.Rendering.Tests/Agent/Lint/Charts/ChartLintSuggestedOpsTests.cs, docs/agents/codes/PSL17xx.md, docs/agents/codes/PSA17xx.md
- Done when: Every rule's suggested operations are applied to its fixture through the operations engine and the finding clears or its measured value improves; every PSL17xx and PSA17xx code has a catalog entry with remediation text.
- Tests: The suggested-ops test file; the catalog check of FR-AIX-091 passes.

### S17.26 — Limits, diagnostics and fuzzing

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.01, S05.01, S05.02, S36.06
- Spec: FR-CHR-185, FR-CHR-186, TR-CHR-032
- Story: As a server developer, I want hostile or huge charts to render within bounded time and memory with clear diagnostics, so that one bad deck cannot take down a conversion service.
- Acceptance criteria:
  1. Every limit of spec 17 §8.2 truncates with PS1707 and the limit name.
  2. Non-finite and extreme values never crash layout or produce NaN coordinates.
  3. The chart fuzz harness runs clean for its nightly time box.

#### T17.26.01 — Render limits and diagnostic codes

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-CHR-185
- Files: src/PowerSharp.Rendering/Charts/ChartRenderLimits.cs, src/PowerSharp.Rendering/Charts/ChartDiagnostics.cs
- Done when: `ChartRenderLimits` holds the defaults of spec 17 §8.2, codes PS1701 to PS1712 are registered in the diagnostics code registry, and diagnostics are aggregated once per chart and code with counts, slide, shape ID and element ref.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartDiagnosticsTests.cs asserts aggregation and each limit's truncation behaviour.

#### T17.26.02 — Hostile numeric handling

- Status: done
- Estimate: S
- Depends on: T17.26.01
- Spec: FR-CHR-186
- Files: src/PowerSharp.Rendering/Charts/Input/ChartRenderInputBuilder.cs, src/PowerSharp.Rendering/Charts/Axes/LinearAxisScaler.cs
- Done when: NaN, infinities and magnitudes beyond 1e307 are excluded with PS1710, range arithmetic cannot overflow, and numeric failures drop only the affected element.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/HostileValuesTests.cs renders charts with each hostile value class and asserts finite coordinates and diagnostics.

#### T17.26.03 — Chart fuzz harness

- Status: done
- Estimate: M
- Depends on: T17.26.02
- Spec: TR-CHR-032, FR-CHR-186
- Files: fuzz/PowerSharp.Fuzz/Targets/ChartRenderTarget.cs (the seeds are made in code)
- Done when: A fuzz target mutates chart parts of seed decks and render inputs (values, hierarchy depth, counts, layouts, view3D) and asserts no crash, at most 1 s per chart and memory within limits.
- Tests: The fuzz target runs in the nightly workflow; crashes are minimized into regression tests under tests/PowerSharp.Rendering.Tests/Charts/FuzzRegressions/.

### S17.27 — Visual corpus and calibration

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S17.21, S17.15, S17.18, S16.02, T36.02.04, T36.02.06, T36.02.07, T36.02.09, S36.04
- Spec: TR-CHR-001, TR-CHR-002, TR-CHR-010, TR-CHR-021, TR-CHR-029, TR-CHR-037
- Story: As the project owner, I want every chart type compared with PowerPoint's own renders, so that rendering fidelity is measured rather than assumed.
- Acceptance criteria:
  1. The corpus has at least three team-made files per `ChartType` preset with reference renders.
  2. Chart crops reach median SSIM 0.95 per family at M4.
  3. Every provisional constant in spec 17 §6.1 is calibrated or confirmed, with the spec updated.

#### T17.27.01 — Team-made chart corpus

- Status: done
- Estimate: L
- Depends on: none
- Spec: TR-CHR-001
- Files: corpus/charts/README.md, corpus/charts/manifest.json, tools/ChartCorpus/GenerateChartCorpus.cs
- Done when: A generator builds decks covering all 82 presets with style, legend, label, axis and 3D variants (at least 246 files), the team opens and saves them in PowerPoint, reference renders are captured through the S36.04 harness, and provenance is recorded.
- Tests: Manifest validation in tests/PowerSharp.Conformance/Charts/ChartCorpusManifestTests.cs asserts coverage of every preset at least three times.

#### T17.27.02 — Visual regression suite

- Status: done
- Estimate: M
- Depends on: T17.27.01
- Spec: TR-CHR-002
- Files: tests/PowerSharp.Rendering.Tests/Charts/Visual/ChartVisualTests.cs, tests/PowerSharp.Rendering.Tests/Charts/Visual/thresholds.json
- Done when: Each corpus chart is rendered and compared to its reference crop with SSIM, thresholds per family start at 0.95 median, and results feed the nightly report.
- Tests: The visual test file in the nightly workflow.

#### T17.27.03 — Layout-box measurement on reference renders

- Status: done
- Estimate: M
- Depends on: T17.27.01
- Spec: TR-CHR-010
- Files: tools/ChartCorpus/Export-ChartCorpus.ps1, corpus/charts/reference-boxes.json, tests/PowerSharp.Rendering.Tests/Charts/Visual/ChartLayoutBoxTests.cs
- Done when: Plot-area edges, title and legend boxes are measured on reference renders of files whose elements have distinct solid colors, and `ChartLayout` boxes are compared within 1.5 pt and 2 pt.
- Tests: ChartLayoutBoxTests.cs.

#### T17.27.04 — Title, legend and manual-layout observation files

- Status: done
- Estimate: S
- Depends on: T17.27.01
- Spec: TR-CHR-021
- Files: corpus/charts/title-legend/README.md, tests/PowerSharp.Rendering.Tests/Charts/Visual/TitleLegendVisualTests.cs
- Done when: Files cover automatic titles, deleted titles, overlays, every legend position and every manual-layout mode; visual tests confirm the rules of spec 17 §6.2 or record corrections.
- Tests: TitleLegendVisualTests.cs.

#### T17.27.05 — 3D view grid

- Status: done
- Estimate: S
- Depends on: T17.27.01
- Spec: TR-CHR-029
- Files: corpus/charts/view3d-grid/README.md, tests/PowerSharp.Rendering.Tests/Charts/Visual/View3DGridVisualTests.cs
- Done when: Twelve rotation and perspective combinations for column, pie and surface charts with all six bar shapes have reference renders and pass the visual threshold.
- Tests: View3DGridVisualTests.cs.

#### T17.27.06 — Calibration pass

- Status: done
- Estimate: M
- Depends on: T17.27.02, T17.27.03, T17.27.04
- Spec: TR-CHR-002, TR-CHR-010
- Files: src/PowerSharp.Rendering/Charts/Layout/ChartLayoutParameters.cs, src/PowerSharp.Rendering/Charts/Layout/ChartRenderParameters.cs, docs/spec/17-charts-rendering.md
- Done when: Each layout and geometry constant of spec 17 §6.1 is fitted to the measured boxes and renders, the defaults and the spec table are updated together, and residual deviations are listed as open questions.
- Tests: ChartLayoutBoxTests.cs and ChartVisualTests.cs pass with the new defaults.

#### T17.27.07 — Parity corpus registration

- Status: done
- Estimate: XS
- Depends on: T17.27.02, S36.07
- Spec: TR-CHR-037
- Files: tests/PowerSharp.Conformance/Parity/parity-corpus.json
- Done when: Chart corpus files are added to the rasterizer parity corpus used by the native backend comparison.
- Tests: The parity harness lists the chart files.

#### T17.27.08 — Resolution-independent export test

- Status: done
- Estimate: S
- Depends on: T17.27.01, T17.02.05
- Spec: TR-CHR-039, FR-CHR-215
- Files: tests/PowerSharp.Conformance/Charts/ChartVectorExportTests.cs
- Done when: Every corpus chart without effects is exported to SVG and PDF, and the outputs contain no raster images other than the chart's source pictures.
- Tests: ChartVectorExportTests.cs inspects SVG `<image>` elements and PDF image XObjects per chart.

### S17.28 — Performance benchmarks and budgets

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S17.22, S17.21, S36.01
- Spec: NFR-CHR-001..009, NFR-CHR-012, TR-CHR-033
- Story: As a server developer, I want chart rendering cost measured against budgets, so that chart-heavy decks convert as fast as others.
- Acceptance criteria:
  1. Benchmarks exist for every scenario of NFR-CHR-001 to NFR-CHR-007.
  2. Results are within budget on the reference runner or a task documents the gap.
  3. Concurrent rendering of different pages is safe and culture-invariant.

#### T17.28.01 — Chart benchmark suite

- Status: done
- Estimate: M
- Depends on: none
- Spec: NFR-CHR-001, NFR-CHR-002, NFR-CHR-003, NFR-CHR-004, TR-CHR-033
- Files: benchmarks/PowerSharp.Benchmarks/Charts/ChartLayoutBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Charts/ChartFamilyBenchmarks.cs
- Done when: Benchmarks cover the typical column chart, 10,000-point line, 100,000-point scatter, 3D column, 3D surface, 10,000-leaf treemap and sunburst and 1,000,000-value histogram, with trend storage in the nightly workflow.
- Tests: The benchmark project runs in CI in short mode.

#### T17.28.02 — Allocation and command budgets

- Status: todo
- Estimate: S
- Depends on: T17.28.01
- Spec: NFR-CHR-005, NFR-CHR-007
- Files: benchmarks/PowerSharp.Benchmarks/Charts/ChartAllocationBenchmarks.cs, tests/PowerSharp.Rendering.Tests/Charts/ChartBudgetTests.cs
- Done when: Allocation per typical chart, display-list command counts and PNG snapshot time are measured and asserted against their budgets.
- Tests: ChartBudgetTests.cs asserts command counts; the allocation benchmark reports bytes per operation.

#### T17.28.03 — Concurrency, AOT and culture checks

- Status: done
- Estimate: S
- Depends on: none
- Spec: NFR-CHR-008, NFR-CHR-009, NFR-CHR-012
- Files: tests/PowerSharp.Rendering.Tests/Charts/ChartConcurrencyTests.cs, tests/PowerSharp.Aot.Smoke/ChartSmoke.cs
- Done when: Parallel rendering of 16 chart slides matches sequential output, the AOT smoke app renders a chart with zero warnings, and rendering under three cultures gives identical output.
- Tests: ChartConcurrencyTests.cs and the AOT smoke run.

### S17.29 — Performance hardening

- Status: todo
- Milestone: M7
- Priority: P1
- Depends on: T17.28.01, T17.28.03
- Spec: NFR-CHR-010, NFR-CHR-011
- Story: As a server developer, I want chart rendering free of per-point allocations, so that very large charts do not dominate conversion time.
- Acceptance criteria:
  1. Point geometry uses pooled spans with no per-point allocations on hot paths.
  2. Chart layout takes under 15% of render time on the 50-chart deck.

#### T17.29.01 — Pooled point geometry

- Status: todo
- Estimate: M
- Depends on: none
- Spec: NFR-CHR-010
- Files: src/PowerSharp.Rendering/Charts/Geometry/PointBuffers.cs, src/PowerSharp.Rendering/Charts/Families/Line/LineFamilyRenderer.cs, src/PowerSharp.Rendering/Charts/Families/Scatter/ScatterFamilyRenderer.cs
- Done when: Point coordinates, markers and label anchors use `ArrayPool`-backed buffers and struct records; allocation benchmarks show no growth with point count beyond output resources.
- Tests: benchmarks/PowerSharp.Benchmarks/Charts/ChartAllocationBenchmarks.cs comparison recorded in the PR.

#### T17.29.02 — Deck-level chart cost

- Status: todo
- Estimate: S
- Depends on: T17.29.01
- Spec: NFR-CHR-011
- Files: benchmarks/PowerSharp.Benchmarks/Charts/ChartDeckBenchmarks.cs
- Done when: The 50-slide one-chart-per-slide benchmark reports chart layout share below 15% of total render time, with profiles attached for any regression.
- Tests: The deck benchmark in the nightly workflow.

#### T17.29.03 — Text measurement reuse

- Status: done
- Estimate: S
- Depends on: T17.29.01
- Spec: NFR-CHR-001, NFR-CHR-011
- Files: src/PowerSharp.Rendering/Charts/Text/ChartTextMeasurer.cs
- Done when: Measurements of identical label texts with identical properties are reused across layout passes and across charts in a render session.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Text/ChartTextMeasurerCacheTests.cs asserts cache hits across passes and unchanged output.

#### T17.29.04 — Light layout of chart labels

- Status: todo
- Estimate: M
- Depends on: T17.29.03
- Spec: NFR-CHR-001, NFR-CHR-005
- Files: src/PowerSharp.Rendering/Charts/Text/, src/PowerSharp.Rendering/Charts/Labels/
- Done when: A label of one line and one format is measured and laid out without a `TextBody`, `LayoutItem` or cluster objects of its own and emitted without an `AutoShape`, with the same picture as before; the typical chart of `ChartLayoutBenchmarks` keeps NFR-CHR-005 (813,000 bytes measured on 2026-12-24, budget 262,144: texts 465 KB, layout without texts 147 KB, emission 160 KB; all three have to shrink) and NFR-CHR-001, and `ChartBudgetTests` asserts the bytes.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartBudgetTests.cs; the chart pictures do not change.

### S17.30 — Documentation, samples and standards tracking

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S17.22, S17.23, S17.25
- Spec: FR-CHR-150, FR-CHR-160, FR-CHR-175, FR-CHR-190, FR-CHR-191, TR-CHR-038, FR-AIX-092
- Story: As a developer new to PowerSharp charts, I want docs and samples for chart rendering, computed layout, snapshots and chart lint, and the standards revisions behind them recorded, so that I can use them without reading the spec and trust which Office behaviour they follow.
- Acceptance criteria:
  1. Conceptual docs explain the layout pipeline, axis scaling and the provisional constants.
  2. Samples render a chart, read its actual layout and produce a snapshot.
  3. Agent docs describe `chart.layout`, chart marks and PSL17xx rules.
  4. The standards index names the [MS-ODRAWXML] and [MS-OI29500] revisions this chapter follows, and a register lists every rendering default and deviation with its source.

#### T17.30.01 — Chart rendering guide

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-CHR-150, FR-CHR-030
- Files: docs/guide/charts/rendering.md, docs/guide/charts/axis-scaling.md
- Done when: Guides explain the pipeline, PowerPoint-compatible behaviour, provisional constants and how to read `ChartLayout`, with diagrams of bands and slots.
- Tests: Docs build check; links validated.

#### T17.30.02 — Samples

- Status: done
- Estimate: S
- Depends on: T17.30.01
- Spec: FR-CHR-150, FR-CHR-160
- Files: samples/Charts/RenderChart/Program.cs, samples/Charts/ActualLayout/Program.cs, samples/Charts/ChartSnapshot/Program.cs
- Done when: Three runnable samples render a chart to PNG, print its actual layout and axis scales, and write PNG, EMF and SVG snapshots.
- Tests: The samples build and run in CI with output files checked for existence and size.

#### T17.30.03 — Agent documentation

- Status: done
- Estimate: S
- Depends on: T17.30.01
- Spec: FR-CHR-175, FR-AIX-092
- Files: docs/agents/charts-rendering.md, docs/llms-full.txt
- Done when: Agent docs describe `chart.layout` fields, `MarkScope.ChartElements`, crop refs, PSA1701, PSA1702 and PSL1701 to PSL1713 with fixes, the readability score, the layout trace and the chart render options, and the generated `llms-full.txt` includes them.
- Tests: The llms generation check of FR-AIX-092 passes.

#### T17.30.04 — Record standards revisions

- Status: done
- Estimate: XS
- Depends on: none
- Spec: FR-CHR-190, FR-CHR-191
- Files: docs/standards/README.md
- Done when: Entries for ECMA-376-1:2016 §21.2 and the [MS-ODRAWXML] and [MS-OI29500] revisions (number and date) used by spec 17 exist in the index owned by FR-GEN-005, each marked with the chapter that relies on it.
- Tests: Manual review; the FR-GEN-005 index check lists no missing chapter 17 references.

#### T17.30.05 — Rendering defaults register and revision recheck

- Status: done
- Estimate: S
- Depends on: T17.30.04
- Spec: TR-CHR-038, FR-CHR-191
- Files: docs/standards/defaults/chart-rendering-defaults.json, tests/PowerSharp.Rendering.Tests/Charts/RenderingDefaultsRegisterTests.cs, docs/standards/review-checklists/charts.md
- Done when: A machine-readable register lists every rendering-relevant default and [MS-OI29500] deviation used by spec 17 sections 5 and 6 with its clause and revision, a test checks the register against the code's defaults and parameter values, and a checklist tells the quarterly ADR-0008 review what to recheck and rerun when a new revision appears.
- Tests: RenderingDefaultsRegisterTests.cs fails when a code default changes without a register update.

### S17.31 — Accessible chart output

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S17.02, S17.24, S16.27
- Spec: FR-CHR-195..198, IR-CHR-006, TR-CHR-040
- Story: As a compliance engineer, I want exported charts to carry a meaningful alternative text and a readable data table for assistive technology, so that PDF/UA and HTML output is accessible without manual work.
- Acceptance criteria:
  1. A chart without alt text exports with the `ChartSummary` alt-text candidate and the chart title on its `Figure` tag.
  2. PDF/UA-2 output contains a hidden data table right after the chart's `Figure` and passes the PDF/UA validator.
  3. Vision mark entries and crops of charts carry the summary text.

#### T17.31.01 — Chart render options and accessibility options

- Status: done
- Estimate: S
- Depends on: none
- Spec: IR-CHR-006, FR-CHR-195
- Files: src/PowerSharp.Rendering/Charts/ChartRenderOptions.cs, src/PowerSharp.Rendering/Charts/ChartAccessibilityOptions.cs, src/PowerSharp.Rendering/RenderOptions.Charts.cs
- Done when: `ChartRenderOptions` (`Accessibility`, `ColorVisionSafe`, `ResolveLabelCollisions`) and `ChartAccessibilityOptions` (`DataTable`, `UseSummaryAltText`, `MaxDataTableCells`) are sealed, validated records composed into the render and export options as one `Charts` property.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartRenderOptionsTests.cs asserts defaults, validation and `with` copies.

#### T17.31.02 — Generated alt text on the chart figure

- Status: done
- Estimate: S
- Depends on: T17.31.01
- Spec: FR-CHR-195
- Files: src/PowerSharp.Rendering/Charts/Scene/ChartTagging.cs
- Done when: Non-decorative charts without `descr` get `ChartSummary.AltText` (from `chart.CreateSummary()`) and the chart title on the `Figure` tag, and `ChartLayout.Notes` records the generation; frames with alt text or marked decorative are unchanged.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Scene/ChartAltTextTests.cs covers the three cases with the summary of the model.

#### T17.31.03 — Hidden data-table structure

- Status: done
- Estimate: M
- Depends on: T17.31.02
- Spec: FR-CHR-196, FR-CHR-197
- Files: src/PowerSharp.Rendering/Charts/Scene/ChartHiddenDataTable.cs
- Done when: With `Always`, or `Auto` on backends declaring `StructureTags`, `ChartSummary.Table` is emitted after the `Figure` as `Table`, `TR`, `TH` and `TD` tags with invisible glyph runs, its `Header` as column headers and each row's first cell as row header, the summary's cell texts, and truncation at `MaxDataTableCells`; other backends ignore it.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Scene/ChartHiddenDataTableTests.cs asserts the tag tree, header placement, invisible paints and the truncation row.

#### T17.31.04 — PDF/UA validation of chart output

- Status: done
- Estimate: S
- Depends on: T17.31.03, S27.01
- Spec: TR-CHR-040
- Files: tests/PowerSharp.Conformance/Charts/ChartPdfUaTests.cs
- Done when: Corpus charts exported to PDF/UA-2 with generated alt text and hidden data tables pass the PDF/UA validator used by E27, with the tag order Figure then Table.
- Tests: ChartPdfUaTests.cs in the nightly conformance run.

#### T17.31.05 — Summary text on chart marks and crops

- Status: done
- Estimate: S
- Depends on: T17.31.02
- Spec: FR-CHR-198
- Files: src/PowerSharp.Rendering/Agent/Vision/ChartMarkProvider.cs, src/PowerSharp.Rendering/Agent/Vision/ChartCropResolver.cs
- Done when: Chart mark entries and crops of charts carry the summary's alt-text candidate and data-table text, cut to the vision request's text budget.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Vision/ChartSummaryMarkTests.cs asserts the summary on chart marks and its truncation.

### S17.32 — Explainable layout trace and readability score

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S17.22, S17.25, S16.27
- Spec: FR-CHR-200..202, FR-CHR-210..212, IR-CHR-007, NFR-CHR-013, TR-CHR-041
- Story: As an AI agent, I want to know why chart labels were rotated, skipped or hidden and how readable a chart is, so that I can choose the edit that actually fixes it and compare chart types before committing.
- Acceptance criteria:
  1. The trace lists each automatic decision with refs, reasons and measured values, and enabling it changes no layout result.
  2. The readability score is deterministic, falls as each factor degrades, and appears in `chart.layout.readability` and PSL1713.
  3. The `ChartRecommender` of E16 can rank candidate chart types by rendered readability.

#### T17.32.01 — Trace records and recording points

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-CHR-210, FR-CHR-212, IR-CHR-007
- Files: src/PowerSharp.Rendering/Charts/Layout/ChartLayoutTrace.cs, src/PowerSharp.Rendering/Charts/Layout/ChartLayoutEngine.cs, src/PowerSharp.Rendering/Charts/Axes/LinearAxisScaler.cs, src/PowerSharp.Rendering/Charts/Axes/CategoryLabelFitter.cs
- Done when: `ChartLayoutDecision` records of every kind in spec 17 §6.17 are appended at their decision points when `IncludeTrace` is set, with ref steps, reason and measured values; nothing is recorded otherwise.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Layout/ChartLayoutTraceTests.cs asserts the decisions for a crowded category axis, a truncated legend and a zero-baseline scale, and identical layouts with and without the trace.

#### T17.32.02 — Trace in DeckView and lint findings

- Status: done
- Estimate: S
- Depends on: T17.32.01
- Spec: FR-CHR-211
- Files: src/PowerSharp.Rendering/Agent/View/ChartLayoutViewProvider.cs, src/PowerSharp.Rendering/Agent/Lint/Charts/ChartLintContext.cs
- Done when: `chart.layout.trace` appears at `Full` level and chart lint findings cite the decision behind them (for example PSL1702 cites its `LabelStrategy` decision).
- Tests: tests/PowerSharp.Rendering.Tests/Agent/View/ChartTraceFieldsTests.cs and a PSL1702 fixture asserting the cited decision.

#### T17.32.03 — Readability factors and score

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-CHR-200, IR-CHR-007
- Files: src/PowerSharp.Rendering/Charts/Readability/ChartReadability.cs, src/PowerSharp.Rendering/Charts/Readability/ChartReadabilityOptions.cs
- Done when: `ChartReadability.Evaluate` computes the factors and penalties of spec 17 §6.16 from the lint measurements and returns a deterministic integer score with its breakdown.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Readability/ChartReadabilityTests.cs degrades each factor on fixtures and asserts monotonic scores and exact penalties.

#### T17.32.04 — Readability in DeckView and PSL1713

- Status: done
- Estimate: S
- Depends on: T17.32.03
- Spec: FR-CHR-202
- Files: src/PowerSharp.Rendering/Agent/View/ChartLayoutViewProvider.cs, src/PowerSharp.Rendering/Agent/Lint/Charts/ChartReadabilityRule.cs
- Done when: `chart.layout.readability` appears at `Layout` level, and PSL1713 reports scores below `MinReadabilityScore` with the highest-penalty factor's fix and, when available, the recommender's better chart type.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/Charts/ChartReadabilityRuleTests.cs with positive and negative fixtures and suggested-op application.

#### T17.32.05 — Readability scorer for the chart recommender

- Status: done
- Estimate: M
- Depends on: T17.32.03
- Spec: FR-CHR-201
- Files: src/PowerSharp.Rendering/Charts/Readability/ChartReadabilityScorer.cs, src/PowerSharp.Rendering/RenderingLayoutServices.cs
- Done when: `ChartReadabilityScorer` implements E16's `IChartReadabilityScorer` (`double Score(ChartSpec candidate, Size bounds)`), lays out the candidate on a scratch render input at `bounds`, returns the readability score divided by 100, touches no model, and is exposed by `RenderingLayoutServices.Default` for use as `ChartRecommendationOptions.Readability`.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Readability/ChartReadabilityScorerTests.cs passes the scorer through `ChartRecommendationOptions.Readability`, ranks column and bar candidates for long category labels, checks results lie in [0, 1], and asserts the model version is unchanged.

#### T17.32.06 — Reviewer-ranked readability corpus and overhead benchmark

- Status: todo
- Estimate: S
- Depends on: T17.32.01, T17.32.03
- Spec: TR-CHR-041, NFR-CHR-013
- Files: corpus/charts/readability/pairs.json, tests/PowerSharp.Rendering.Tests/Charts/Readability/ReadabilityRankingTests.cs, benchmarks/PowerSharp.Benchmarks/Charts/ChartTraceBenchmarks.cs
- Done when: At least 100 chart pairs ranked by two team reviewers are scored and agree in at least 80% of cases; trace overhead is under 5% and scoring under 0.2 ms.
- Tests: ReadabilityRankingTests.cs and the benchmark in the nightly workflow.

### S17.33 — Optional rendering modes: color-vision-safe overlays and label collision resolution

- Status: todo
- Milestone: M4
- Priority: P2
- Depends on: S17.17, T17.09.03, S17.13, S24.02, S17.31
- Spec: FR-CHR-205..207, TR-CHR-042
- Story: As a report author, I want exports that stay readable for people with color-vision deficiencies and charts without overlapping labels, so that shared PDFs and images work for every reader even where PowerPoint's own rendering does not.
- Acceptance criteria:
  1. With `ColorVisionSafe`, every series differs by pattern, dash or marker as well as by color, in plot and keys alike.
  2. With `ResolveLabelCollisions`, corpus charts with overlapping labels export with no overlaps where free positions exist.
  3. Default output is byte-identical with the modes absent.

#### T17.33.01 — Pattern, dash and marker assignment

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-CHR-205
- Files: src/PowerSharp.Rendering/Charts/Modes/ColorVisionSafeOverlays.cs
- Done when: Series (or varied points) in legend order get the patterns, dash styles and markers of spec 17 §6.18, with foreground colors derived from the series color, without model changes.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Modes/ColorVisionSafeOverlaysTests.cs asserts the cyclic assignment and colors for 10 series.

#### T17.33.02 — Overlays in plot and keys

- Status: done
- Estimate: S
- Depends on: T17.33.01
- Spec: FR-CHR-205, FR-CHR-206
- Files: src/PowerSharp.Rendering/Charts/Scene/ChartElementPainter.cs, src/PowerSharp.Rendering/Charts/Legend/LegendEmitter.cs, src/PowerSharp.Rendering/Charts/Labels/DataLabelKey.cs
- Done when: Bars, areas, slices, tiles, lines and markers draw the overlays, and legend, data-table and data-label keys match them deterministically.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Modes/ColorVisionSafeRenderingTests.cs snapshot-tests a column, a line and a pie chart in the mode.

#### T17.33.03 — Opt-in label collision resolution

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-CHR-207
- Files: src/PowerSharp.Rendering/Charts/Labels/LabelCollisionResolver.cs
- Done when: The greedy search of spec 17 §6.19 moves overlapping non-pie labels to the first free valid position or offset inside the chart area, adds leader lines beyond `LeaderLineMinDistance`, records each move in the trace, and does nothing unless `ResolveLabelCollisions` is set.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/Labels/LabelCollisionResolverTests.cs asserts zero remaining overlaps on solvable fixtures, determinism and the unchanged default.

#### T17.33.04 — Mode visual tests and default-output guard

- Status: todo
- Estimate: S
- Depends on: T17.33.02, T17.33.03
- Spec: TR-CHR-042
- Files: tests/PowerSharp.Rendering.Tests/Visual/Charts/ChartModesVisualTests.cs, tests/PowerSharp.Rendering.Tests/Charts/Modes/DefaultOutputGuardTests.cs
- Done when: Visual baselines exist for both modes on the corpus, and the default rendering hash of every corpus chart is identical with the mode code present and disabled.
- Tests: The two test files.

#### T17.33.05 — Agent access to chart render modes

- Status: todo
- Estimate: S
- Depends on: T17.33.02, T17.33.03, S38.05
- Spec: FR-CHR-205, FR-CHR-207, FR-CHR-196
- Files: src/PowerSharp.Rendering/Agent/Vision/VisionChartOptions.cs, docs/agents/charts-rendering.md
- Done when: The optional `charts` object (`colorVisionSafe`, `resolveLabelCollisions`, `dataTable`) is accepted by vision renders and passed to export tools as spec 17 §12.3 proposes, with schema entries and agent docs.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Vision/VisionChartOptionsTests.cs asserts the options reach the chart renderer and validate.

### S17.34 — User shapes of a chart

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S17.02, T16.15.02
- Spec: FR-CHR-216
- Story: As a user, I want text boxes and arrows that somebody placed inside a chart to show in exports, so that the notes of a chart are not lost.
- Acceptance criteria:
  1. User shapes are drawn above all chart elements, at the place of their anchors, in every export.

#### T17.34.01 — Draw the user shapes

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-CHR-216
- Files: src/PowerSharp.Rendering/Charts/ChartUserShapeRenderer.cs
- Done when: Shapes, groups, connectors and pictures of `Chart.UserShapes` are drawn above the chart, placed by `ChartShapeAnchor.GetBounds`, with the theme of the chart; a chart without them gives the same display list as before.
- Tests: tests/PowerSharp.Rendering.Tests/Charts/ChartUserShapeRendererTests.cs with relative and absolute anchors and display-list snapshots.
