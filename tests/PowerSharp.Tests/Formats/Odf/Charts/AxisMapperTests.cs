// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formats.Odf.Charts;
using PowerSharp.Formatting;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Charts;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class AxisMapperTests
{
    private const string XAxis = "<chart:axis chart:dimension=\"x\" chart:name=\"primary-x\"/>";

    [TestMethod]
    [Requirement("FR-ODP-274")]
    public void Axis_LogarithmicAndReversed_HasTheScaling()
    {
        using OdfChartRun run = ReadAxis("chart:logarithmic=\"true\" chart:reverse-direction=\"true\" chart:minimum=\"1\" chart:maximum=\"1000\"");

        AxisScaling scaling = Value(run).Scaling;
        Assert.AreEqual((AxisOrientation.MaxMin, (double?)1, (double?)1000, (double?)10), (scaling.Orientation, scaling.Minimum, scaling.Maximum, scaling.LogBase));
    }

    [TestMethod]
    [Requirement("FR-ODP-274")]
    public void Axis_WithIntervals_HasTheUnits()
    {
        using OdfChartRun run = ReadAxis("chart:interval-major=\"5\" chart:interval-minor-divisor=\"4\"");

        Assert.AreEqual((5d, 1.25), (Value(run).MajorUnit!.Value, Value(run).MinorUnit!.Value));
    }

    [TestMethod]
    [Requirement("FR-ODP-274")]
    public void Axis_WithDamagedBounds_KeepsTheMinimum()
    {
        using OdfChartRun run = ReadAxis("chart:minimum=\"10\" chart:maximum=\"5\"");

        Assert.AreEqual(((double?)10, (double?)null), (Value(run).Scaling.Minimum, Value(run).Scaling.Maximum));
    }

    [TestMethod]
    [DataRow("true", "false", TickMark.Inside)]
    [DataRow("false", "true", TickMark.Outside)]
    [DataRow("true", "true", TickMark.Cross)]
    [DataRow("false", "false", TickMark.None)]
    [Requirement("FR-ODP-274")]
    public void Axis_TickMarks_ArePlaced(string inner, string outer, TickMark expected)
    {
        using OdfChartRun run = ReadAxis("chart:tick-marks-major-inner=\"" + inner + "\" chart:tick-marks-major-outer=\"" + outer + "\"");

        Assert.AreEqual(expected, Value(run).MajorTickMark);
    }

    [TestMethod]
    [DataRow("chart:display-label=\"false\"", TickLabelPosition.None)]
    [DataRow("chart:display-label=\"true\"", TickLabelPosition.NextTo)]
    [DataRow("chart:axis-label-position=\"outside-start\"", TickLabelPosition.Low)]
    [DataRow("chart:axis-label-position=\"outside-end\"", TickLabelPosition.High)]
    [Requirement("FR-ODP-274")]
    public void Axis_Labels_ArePlaced(string properties, TickLabelPosition expected)
    {
        using OdfChartRun run = ReadAxis(properties);

        Assert.AreEqual(expected, Value(run).TickLabelPosition);
    }

    [TestMethod]
    [Requirement("FR-ODP-274")]
    [Requirement("FR-ODP-278")]
    public void Axis_WithTitleGridsAndNumberFormat_HasThem()
    {
        using var run = OdfChartRun.Plot(
            "bar",
            axes: XAxis + "<chart:axis chart:dimension=\"y\" chart:name=\"primary-y\" chart:style-name=\"y\"><chart:title><text:p>Sales</text:p></chart:title><chart:grid chart:class=\"major\"/><chart:grid chart:class=\"minor\" chart:style-name=\"g\"/></chart:axis>",
            styles: "<number:percentage-style style:name=\"N1\"><number:number number:decimal-places=\"1\" number:min-integer-digits=\"1\"/><number:text>%</number:text></number:percentage-style>"
                + OdfChartRun.Style("y", "style:rotation-angle=\"45\"", attributes: "style:data-style-name=\"N1\"") + OdfChartRun.Style("g", "", "draw:stroke=\"solid\" svg:stroke-color=\"#ff0000\""));

        ChartAxis axis = Value(run);
        Assert.AreEqual("Sales", axis.Title!.GetEffectiveText());
        Assert.IsNotNull(axis.MajorGridlines);
        Assert.IsNotNull(axis.MinorGridlines!.Format.Line);
        Assert.AreEqual("0.0%", axis.NumberFormat!.Value.FormatCode);
        Assert.AreEqual(-45d, axis.TickLabelRotation!.Value.Degrees, 1e-9);
        Assert.IsNull(run.Chart.PlotArea.GetAxis(AxisRole.PrimaryCategory)!.MajorGridlines);
    }

    [TestMethod]
    [DataRow("start", AxisCrosses.Minimum, null)]
    [DataRow("end", AxisCrosses.Maximum, null)]
    [DataRow("0", AxisCrosses.AutoZero, null)]
    [DataRow("3.5", AxisCrosses.Value, 3.5)]
    [Requirement("FR-ODP-274")]
    public void Axis_Position_IsWhereItCrosses(string position, AxisCrosses expected, double? at)
    {
        using OdfChartRun run = ReadAxis("chart:axis-position=\"" + position + "\"");

        Assert.AreEqual((expected, at), (Value(run).Crosses, Value(run).CrossesAt));
    }

    [TestMethod]
    [Requirement("FR-ODP-274")]
    public void Axis_ThatIsMissingOrInvisible_IsNotShown()
    {
        using var run = OdfChartRun.Plot("bar", axes: "<chart:axis chart:dimension=\"y\" chart:name=\"primary-y\" chart:style-name=\"y\"/>", styles: OdfChartRun.Style("y", "chart:visible=\"false\""));

        Assert.IsTrue(run.Chart.PlotArea.Axes.All(static axis => axis.IsDeleted));
    }

    [TestMethod]
    [DataRow("start", LegendPosition.Left, false)]
    [DataRow("end", LegendPosition.Right, false)]
    [DataRow("top", LegendPosition.Top, false)]
    [DataRow("bottom", LegendPosition.Bottom, false)]
    [DataRow("top-end", LegendPosition.TopRight, false)]
    [DataRow("top-start", LegendPosition.Top, true)]
    [DataRow("bottom-start", LegendPosition.Bottom, true)]
    [DataRow("bottom-end", LegendPosition.Bottom, true)]
    [Requirement("FR-ODP-275")]
    public void Legend_OfEachPosition_IsPlaced(string position, LegendPosition expected, bool isReported)
    {
        using var run = OdfChartRun.Plot("bar", before: "<chart:legend chart:legend-position=\"" + position + "\"/>");

        Assert.AreEqual(expected, run.Chart.Legend!.Position);
        Assert.AreEqual(isReported ? 1 : 0, run.Read.Count("PS2325"));
    }

    [TestMethod]
    [Requirement("FR-ODP-275")]
    public void Chart_WithTitleAndSubtitle_HasTwoParagraphs()
    {
        using var run = OdfChartRun.Plot("bar", before: "<chart:title><text:p>Results</text:p></chart:title><chart:subtitle><text:p>of the year</text:p></chart:subtitle>");

        CollectionAssert.AreEqual((string[])["Results", "of the year"], run.Chart.Title!.Text!.Rich!.Paragraphs.Select(static paragraph => string.Concat(paragraph.Runs.Select(static item => item.Text))).ToArray());
        Assert.AreEqual(1, run.Read.Count("PS2325"));
    }

    [TestMethod]
    [Requirement("FR-ODP-275")]
    public void Chart_WithoutTitleAndLegend_HasNone()
    {
        using var run = OdfChartRun.Plot("bar", series: ["|"]);

        Assert.IsNull(run.Chart.GetEffectiveTitle());
        Assert.IsNull(run.Chart.Legend);
    }

    [TestMethod]
    [Requirement("FR-ODP-276")]
    public void PlotArea_WithABoxAndWalls_HasLayoutAndFormat()
    {
        using var run = OdfChartRun.Open(
            "chart:class=\"chart:bar\"",
            "<chart:plot-area svg:x=\"2cm\" svg:y=\"1cm\" svg:width=\"16cm\" svg:height=\"8cm\" chart:style-name=\"plot\"><chart:series chart:values-cell-range-address=\"local-table.$B$2:.$B$4\"/><chart:wall chart:style-name=\"w\"/></chart:plot-area>" + OdfChartRun.Table(1),
            OdfChartRun.Style("plot", "chart:treat-empty-cells=\"use-zero\" chart:include-hidden-cells=\"true\"") + OdfChartRun.Style("w", "", "draw:fill=\"solid\" draw:fill-color=\"#eeeeee\""));

        ManualLayout layout = run.Chart.PlotArea.Layout!;
        Assert.AreEqual((0.1, 0.1, 0.8, 0.8), (layout.X!.Value, layout.Y!.Value, layout.Width!.Value, layout.Height!.Value));
        Assert.IsInstanceOfType<SolidFill>(run.Chart.PlotArea.Format.Fill);
        Assert.AreEqual((BlanksDisplay.Zero, false), (run.Chart.DisplayBlanksAs, run.Chart.PlotVisibleOnly));
    }

    [TestMethod]
    [Requirement("FR-ODP-276")]
    public void PlotArea_In3D_HasTheViewWallsAndFloor()
    {
        using var run = OdfChartRun.Open(
            "chart:class=\"chart:bar\"",
            "<chart:plot-area chart:style-name=\"plot\" dr3d:projection=\"parallel\" dr3d:transform=\"matrix (0.993998507596972 0.0593914715688805 -0.0918674044472499 -0.0498903881867185 0.993484339362921 0.102468612790452 0.0973545893195091 -0.0972703477196616 0.990485014219259 0cm 0cm 0cm)\" dr3d:vpn=\"(0.416199821709347 0.173649045905254 0.892537795986984)\" dr3d:vup=\"(-0.0733876362771618 0.984807599917971 -0.157379306090273)\">"
            + "<chart:series chart:values-cell-range-address=\"local-table.$B$2:.$B$4\"/><chart:wall chart:style-name=\"w\"/><chart:floor chart:style-name=\"w\"/></chart:plot-area>" + OdfChartRun.Table(1),
            OdfChartRun.Style("plot", "chart:three-dimensional=\"true\" chart:right-angled-axes=\"true\"") + OdfChartRun.Style("w", "", "draw:fill=\"solid\" draw:fill-color=\"#eeeeee\""));

        View3D view = run.Chart.View3D;
        Assert.AreEqual((15, 20, true), (view.RotationX, view.RotationY, view.RightAngleAxes));
        Assert.IsInstanceOfType<SolidFill>(run.Chart.BackWall.Format.Fill);
        Assert.IsInstanceOfType<SolidFill>(run.Chart.Floor.Format.Fill);
    }

    [TestMethod]
    [Requirement("FR-ODP-276")]
    public void Pie_In3D_LiesOnItsBackInTheScene()
    {
        using var run = OdfChartRun.Open(
            "chart:class=\"chart:circle\"",
            "<chart:plot-area chart:style-name=\"plot\" dr3d:projection=\"perspective\" dr3d:transform=\"matrix (0.906306771049824 0 -0.422620440524641 -0.42101227462955 0.0871548644701334 -0.902858069804133 0.0368334272162331 0.996194774930682 0.0789890437992116 0cm 0cm 0cm)\" dr3d:vpn=\"(0.416199821709347 0.173649045905254 0.892537795986984)\" dr3d:vup=\"(-0.0733876362771618 0.984807599917971 -0.157379306090273)\">"
            + "<chart:series chart:values-cell-range-address=\"local-table.$B$2:.$B$4\"/></chart:plot-area>" + OdfChartRun.Table(1),
            OdfChartRun.Style("plot", "chart:three-dimensional=\"true\""));

        Assert.AreEqual((15, 0, false), (run.Chart.View3D.RotationX, run.Chart.View3D.RotationY, run.Chart.View3D.RightAngleAxes));
    }

    [TestMethod]
    [DataRow("line", "", CrossBetween.MidpointOfCategory)]
    [DataRow("line", "loext:major-origin=\"0.5\"", CrossBetween.Between)]
    [DataRow("area", "loext:major-origin=\"0.5\"", CrossBetween.Between)]
    [Requirement("FR-ODP-274")]
    public void Categories_OfLines_BeginWhereTheOriginSays(string chartClass, string origin, CrossBetween expected)
    {
        using var run = OdfChartRun.Plot(chartClass, axes: "<chart:axis chart:dimension=\"x\" chart:name=\"primary-x\" chart:style-name=\"x\"/><chart:axis chart:dimension=\"y\" chart:name=\"primary-y\"/>", styles: OdfChartRun.Style("x", origin));

        Assert.AreEqual(expected, Value(run).CrossBetween);
    }

    [TestMethod]
    [DataRow("true", AxisOrientation.MinMax, 0)]
    [DataRow("false", AxisOrientation.MaxMin, 1)]
    [Requirement("FR-ODP-274")]
    public void Categories_OfARadar_RunAgainstTheClockUnlessReversed(string isReversed, AxisOrientation expected, int reports)
    {
        using var run = OdfChartRun.Plot("radar", axes: "<chart:axis chart:dimension=\"x\" chart:name=\"primary-x\" chart:style-name=\"x\"/><chart:axis chart:dimension=\"y\" chart:name=\"primary-y\"/>", styles: OdfChartRun.Style("x", "chart:reverse-direction=\"" + isReversed + "\""));

        Assert.AreEqual(expected, run.Chart.PlotArea.GetAxis(AxisRole.PrimaryCategory)!.Scaling.Orientation);
        Assert.AreEqual(reports, run.Read.Count("PS2325"));
    }

    [TestMethod]
    [DataRow(null, null, null)]
    [DataRow("matrix (1 0 0)", "(0 0 1)", "(0 1 0)")]
    [DataRow("matrix (1 0 0 0 1 0 0 0 1 0cm 0cm 0cm)", "(0 0 0)", "(0 1 0)")]
    [DataRow("matrix (1 0 0 0 1 0 0 0 1 0cm 0cm 0cm)", "(0 0 1)", "(0 0 1)")]
    [Requirement("FR-ODP-276")]
    public void ReadRotation_WithoutOrWithDamagedAttributes_GivesNull(string? transform, string? normal, string? up)
    {
        Assert.IsNull(ChartLayoutMapper.ReadRotation(transform, normal, up));
    }

    [TestMethod]
    [DataRow("90", 0)]
    [DataRow("0", 90)]
    [DataRow("180", 270)]
    [Requirement("FR-ODP-271")]
    public void Pie_AngleOffset_IsTheFirstSlice(string offset, int expected)
    {
        using var run = OdfChartRun.Plot("circle", "chart:angle-offset=\"" + offset + "\"", ["|"]);

        Assert.AreEqual(expected, ((PieChartGroup)run.Chart.PlotArea.Groups[0]).FirstSliceAngle);
    }

    [TestMethod]
    [Requirement("FR-ODP-276")]
    public void Bars_HaveTheGapsOfTheValueAxis()
    {
        using OdfChartRun run = ReadAxis("chart:gap-width=\"80\" chart:overlap=\"-20\"");

        var bars = (BarChartGroup)run.Chart.PlotArea.Groups[0];
        Assert.AreEqual((80, -20), (bars.GapWidth, bars.Overlap));
    }

    private static OdfChartRun ReadAxis(string properties)
    {
        return OdfChartRun.Plot("bar", axes: XAxis + "<chart:axis chart:dimension=\"y\" chart:name=\"primary-y\" chart:style-name=\"y\"/>", styles: OdfChartRun.Style("y", properties));
    }

    private static ChartAxis Value(OdfChartRun run)
    {
        return run.Chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!;
    }
}
