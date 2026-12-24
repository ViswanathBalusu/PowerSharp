// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Odf;
using PowerSharp.Tests.Formats.Odf.Charts;

namespace PowerSharp.Tests.Formats.Odf.Writer;

/// <summary>Charts are written as chart documents and read back (FR-ODP-383, FR-ODP-406).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-406")]
public sealed class OdfChartWriterTests
{
    private static readonly Rect2D s_bounds = new(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(20), Length.FromCentimeters(12));

    [TestMethod]
    [DataRow(ChartType.ClusteredColumn)]
    [DataRow(ChartType.StackedColumn)]
    [DataRow(ChartType.PercentStackedColumn)]
    [DataRow(ChartType.ClusteredColumn3D)]
    [DataRow(ChartType.StackedColumn3D)]
    [DataRow(ChartType.Column3D)]
    [DataRow(ChartType.ClusteredCylinder)]
    [DataRow(ChartType.StackedCone)]
    [DataRow(ChartType.Pyramid3D)]
    [DataRow(ChartType.ClusteredBar)]
    [DataRow(ChartType.StackedBar)]
    [DataRow(ChartType.PercentStackedBar)]
    [DataRow(ChartType.ClusteredBar3D)]
    [DataRow(ChartType.Line)]
    [DataRow(ChartType.StackedLine)]
    [DataRow(ChartType.PercentStackedLine)]
    [DataRow(ChartType.LineWithMarkers)]
    [DataRow(ChartType.StackedLineWithMarkers)]
    [DataRow(ChartType.Line3D)]
    [DataRow(ChartType.Pie)]
    [DataRow(ChartType.Pie3D)]
    [DataRow(ChartType.ExplodedPie)]
    [DataRow(ChartType.Doughnut)]
    [DataRow(ChartType.Area)]
    [DataRow(ChartType.StackedArea)]
    [DataRow(ChartType.PercentStackedArea)]
    [DataRow(ChartType.Area3D)]
    [DataRow(ChartType.ScatterWithMarkers)]
    [DataRow(ChartType.ScatterWithStraightLines)]
    [DataRow(ChartType.ScatterWithStraightLinesAndMarkers)]
    [DataRow(ChartType.ScatterWithSmoothLines)]
    [DataRow(ChartType.ScatterWithSmoothLinesAndMarkers)]
    [DataRow(ChartType.Bubble)]
    [DataRow(ChartType.HighLowClose)]
    [DataRow(ChartType.OpenHighLowClose)]
    [DataRow(ChartType.VolumeHighLowClose)]
    [DataRow(ChartType.VolumeOpenHighLowClose)]
    [DataRow(ChartType.Radar)]
    [DataRow(ChartType.RadarWithMarkers)]
    [DataRow(ChartType.FilledRadar)]
    [Requirement("FR-ODP-383")]
    public void Save_EachType_ComesBackWithItsValues(ChartType type)
    {
        using var presentation = Presentation.Create();
        Chart source = Add(presentation, type).Chart;

        (Presentation loaded, ConversionReport report, byte[] file) = Save(presentation);
        using (loaded)
        {
            Assert.IsEmpty(OdfPackageValidator.Validate(file), string.Join("; ", OdfPackageValidator.Validate(file)));
            OdfSchemaValidation.AssertValidWhenCached(file);
            Chart chart = Find(loaded).Chart;
            Assert.AreEqual(type, chart.Type);
            Assert.HasCount(source.Series.Count, chart.Series);
            for (int i = 0; i < source.Series.Count; i++)
            {
                AssertSameSeries(source.Series[i], chart.Series[i]);
            }

            for (int i = 0; i < source.PlotArea.Axes.Count; i++)
            {
                ChartAxis axis = source.PlotArea.Axes[i];
                ChartAxis read = chart.PlotArea.GetAxis(axis.Role)!;
                Assert.AreEqual((axis.Kind, axis.IsDeleted, axis.Scaling.Orientation, axis.MajorGridlines is null), (read.Kind, read.IsDeleted, read.Scaling.Orientation, read.MajorGridlines is null), axis.Role.ToString());
            }

            if (source.PlotArea.Groups[0] is PieChartGroup { Is3D: true })
            {
                Assert.AreEqual(15, chart.View3D.RotationX);
            }

            Assert.IsFalse(chart.RoundedCorners);
            Assert.AreEqual(source.GetEffectiveTitle(), chart.GetEffectiveTitle());
            Assert.AreEqual(source.Legend?.Position, chart.Legend?.Position);
            Assert.IsTrue(chart.Data.HasWorkbook);
            Assert.IsFalse(report.Losses.Any(static loss => loss.Code == "PS2348"));
            Assert.AreEqual(ConversionLossKind.Dropped, report.Losses.Single(static loss => loss.Code == "PS2365").Kind);
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-383")]
    public void Save_FlatFile_HasTheChartInline()
    {
        using var presentation = Presentation.Create();
        ChartSeries source = Add(presentation, ChartType.ClusteredColumn).Chart.Series[0];

        (Presentation loaded, _, byte[] file) = Save(presentation, DocumentFormat.Fodp);
        using (loaded)
        {
            Assert.IsEmpty(OdfPackageValidator.ValidateFlat(file));
            OdfSchemaValidation.AssertValidWhenCached(file);
            AssertSameSeries(source, Find(loaded).Chart.Series[0]);
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-383")]
    [Requirement("FR-ODP-394")]
    public void Save_Twice_GivesTheSameBytes()
    {
        using var presentation = Presentation.Create();
        _ = Add(presentation, ChartType.LineWithMarkers);

        (Presentation first, _, byte[] one) = Save(presentation);
        (Presentation second, _, byte[] two) = Save(presentation);
        first.Dispose();
        second.Dispose();

        CollectionAssert.AreEqual(one, two);
    }

    [TestMethod]
    [Requirement("FR-ODP-383")]
    public void Save_WithAService_HasThePictureOfTheChart()
    {
        using var presentation = Presentation.Create();
        _ = Add(presentation, ChartType.Pie);

        (Presentation loaded, ConversionReport report, byte[] file) = Save(presentation, layout: new LayoutServices { ChartSnapshot = new Snapshot() });
        using (loaded)
        {
            CollectionAssert.AreEqual(OdfChartRun.ImageFixturesPng, Entries(file).Single(static entry => entry.Key.StartsWith("ObjectReplacements/", StringComparison.Ordinal)).Value);
            Assert.IsNotNull(((IPreviewImageOwner)Find(loaded)).PreviewImage);
            Assert.IsFalse(report.Losses.Any(static loss => loss.Feature == "chart.replacement"));
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-383")]
    public void Save_WithoutAService_ReportsTheMissingPicture()
    {
        using var presentation = Presentation.Create();
        _ = Add(presentation, ChartType.Pie);

        (Presentation loaded, ConversionReport report, _) = Save(presentation);
        loaded.Dispose();

        Assert.IsTrue(report.Losses.Any(static loss => loss.Feature == "chart.replacement"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Save_TypeWithoutAClass_BecomesAPictureAndIsReported(bool hasService)
    {
        using var presentation = Presentation.Create();
        _ = Add(presentation, ChartType.Waterfall);

        (Presentation loaded, ConversionReport report, _) = Save(presentation, layout: hasService ? new LayoutServices { ChartSnapshot = new Snapshot() } : null);
        using (loaded)
        {
            ConversionLoss loss = report.Losses.Single(static loss => loss.Code == "PS2348");
            Assert.AreEqual(hasService ? ConversionLossKind.Rasterized : ConversionLossKind.Dropped, loss.Kind);
            Assert.AreEqual(hasService, loaded.Slides[0].Shapes.Shapes.Any(static shape => shape is PictureFrame));
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-383")]
    public void Save_Formats_ComeBack()
    {
        using var presentation = Presentation.Create();
        Chart source = Add(presentation, ChartType.ClusteredColumn).Chart;
        source.Series[0].Format.Fill = new SolidFill(ColorSpec.FromSrgb(0x12, 0x34, 0x56));
        source.Series[0].GetOrCreatePointFormat(1).Format.Fill = new SolidFill(ColorSpec.FromSrgb(0xFF, 0x00, 0x00));
        ChartAxis value = source.PlotArea.GetAxis(AxisRole.PrimaryValue)!;
        value.Scaling = value.Scaling with { Minimum = 1, Maximum = 9 };
        value.MajorUnit = 2;
        value.MinorUnit = 0.5;
        value.NumberFormat = new AxisNumberFormat("0.00%", SourceLinked: false);
        value.MajorTickMark = TickMark.Cross;
        value.MinorTickMark = TickMark.Inside;
        var bars = (BarChartGroup)source.PlotArea.Groups[0];
        bars.GapWidth = 77;
        bars.Overlap = -13;
        source.DisplayBlanksAs = BlanksDisplay.Zero;

        (Presentation loaded, _, _) = Save(presentation);
        using (loaded)
        {
            Chart chart = Find(loaded).Chart;
            Assert.AreEqual(ColorSpec.FromSrgb(0x12, 0x34, 0x56), ((SolidFill)chart.Series[0].Format.Fill!).Color);
            DataPointFormat point = chart.Series[0].PointFormats.Single();
            Assert.AreEqual(1, point.Index);
            Assert.AreEqual(ColorSpec.FromSrgb(0xFF, 0x00, 0x00), ((SolidFill)point.Format.Fill!).Color);
            ChartAxis axis = chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!;
            Assert.AreEqual((1d, 9d, 2d, 0.5), (axis.Scaling.Minimum!.Value, axis.Scaling.Maximum!.Value, axis.MajorUnit!.Value, axis.MinorUnit!.Value));
            Assert.AreEqual("0.00%", axis.NumberFormat!.Value.FormatCode);
            Assert.AreEqual((TickMark.Cross, TickMark.Inside), (axis.MajorTickMark, axis.MinorTickMark));
            var group = (BarChartGroup)chart.PlotArea.Groups[0];
            Assert.AreEqual((77, -13), (group.GapWidth, group.Overlap));
            Assert.AreEqual(BlanksDisplay.Zero, chart.DisplayBlanksAs);
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-383")]
    public void Save_LabelsTrendlinesAndErrorBars_ComeBack()
    {
        using var presentation = Presentation.Create();
        Chart source = Add(presentation, ChartType.LineWithMarkers).Chart;
        ChartSeries series = source.Series[0];
        DataLabelSettings labels = series.GetOrCreateDataLabels();
        labels.ShowValue = true;
        labels.ShowSeriesName = true;
        labels.Separator = "; ";
        labels.Position = DataLabelPosition.Top;
        Trendline line = series.AddTrendline(TrendlineType.Polynomial);
        line.Order = 3;
        line.DisplayEquation = true;
        line.Name = "Trend";
        ErrorBars bars = series.SetErrorBars(ErrorBarDirection.Y, ErrorBarValueType.Percentage, 5);
        bars.Type = ErrorBarType.Plus;

        (Presentation loaded, _, _) = Save(presentation);
        using (loaded)
        {
            ChartSeries read = Find(loaded).Chart.Series[0];
            Assert.AreEqual((true, true, false, "; ", (DataLabelPosition?)DataLabelPosition.Top), (read.DataLabels!.ShowValue, read.DataLabels.ShowSeriesName, read.DataLabels.ShowCategoryName, read.DataLabels.Separator, read.DataLabels.Position));
            Trendline curve = read.Trendlines.Single();
            Assert.AreEqual((TrendlineType.Polynomial, 3, true, false, "Trend"), (curve.Type, curve.Order, curve.DisplayEquation, curve.DisplayRSquared, curve.Name));
            ErrorBars errors = read.ErrorBars.Single();
            Assert.AreEqual((ErrorBarValueType.Percentage, 5d, ErrorBarType.Plus), (errors.ValueType, errors.Value, errors.Type));
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-383")]
    public void Save_Combination_KeepsBothClassesAndAxes()
    {
        using var presentation = Presentation.Create();
        Chart source = Add(presentation, ChartType.ClusteredColumn).Chart;
        source.Series[1].SetType(ChartType.LineWithMarkers, AxisGroup.Secondary);

        (Presentation loaded, _, _) = Save(presentation);
        using (loaded)
        {
            Chart chart = Find(loaded).Chart;
            Assert.AreEqual(ChartType.Combination, chart.Type);
            ChartSeries line = chart.Series.Single(static series => series.Group is LineChartGroup);
            Assert.AreEqual((ChartType.LineWithMarkers, AxisGroup.Secondary), (line.Type, line.Group.AxisGroup));
            AssertSameSeries(source.Series.Single(static series => series.Group is LineChartGroup), line);
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-383")]
    public void Save_WhatOdfCannotHold_IsReportedEach()
    {
        using var presentation = Presentation.Create();
        Chart source = Add(presentation, ChartType.Doughnut).Chart;
        ((DoughnutChartGroup)source.PlotArea.Groups[0]).HoleSize = 80;
        source.RoundedCorners = true;

        (Presentation loaded, ConversionReport report, _) = Save(presentation);
        loaded.Dispose();

        string[] features = [.. report.Losses.Select(static loss => loss.Feature)];
        CollectionAssert.IsSubsetOf((string[])["chart.holeSize", "chart.roundedCorners", "chart.workbook"], features);
    }

    [TestMethod]
    [Requirement("FR-ODP-383")]
    public void Save_UnchangedChartOfAnOdfFile_CopiesItsDocument()
    {
        using var presentation = Presentation.Create();
        _ = Add(presentation, ChartType.StackedBar);
        (Presentation loaded, _, byte[] first) = Save(presentation);
        using (loaded)
        {
            string marked = Text(first, "/content.xml").Replace("<office:body>", "<!-- by hand --><office:body>", StringComparison.Ordinal);
            byte[] edited = Replace(first, "/content.xml", marked);
            using var source = Presentation.Load(new MemoryStream(edited));

            (Presentation copy, ConversionReport report, byte[] second) = Save(source);
            copy.Dispose();
            Assert.AreEqual(marked, Text(second, "/content.xml"));
            Assert.IsFalse(report.Losses.Any(static loss => loss.Code == "PS2365"), "the chart came without a workbook");

            // A change makes a new document.
            Find(source).Chart.Data.GetWorkbook().Worksheets[0][1, 1].SetValue(77);
            _ = Find(source).Chart.Data.Refresh();
            (Presentation changed, _, byte[] third) = Save(source);
            using (changed)
            {
                Assert.DoesNotContain("by hand", Text(third, "/content.xml"));
                Assert.AreEqual(77d, Find(changed).Chart.Series[0].Values[0].Number);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-383")]
    public void Save_ForAnOlderOdf_HasNoLaterProperties()
    {
        using var presentation = Presentation.Create();
        ChartSeries series = Add(presentation, ChartType.Line).Chart.Series[0];
        series.GetOrCreateDataLabels().ShowSeriesName = true;
        _ = series.AddTrendline(TrendlineType.MovingAverage);

        (Presentation loaded, ConversionReport report, byte[] file) = Save(presentation, options: new OdpSaveOptions { Version = OdfVersion.Odf12, Extensions = OdfExtensions.None });
        loaded.Dispose();

        string content = Text(file, "/content.xml");
        Assert.DoesNotContain("loext:", content);
        Assert.DoesNotContain("data-label-series", content);
        Assert.DoesNotContain("moving-average", content);
        Assert.IsTrue(report.Losses.Any(static loss => loss.Feature == "chart.regression"));
        Assert.IsTrue(report.Losses.Any(static loss => loss.Feature == "chart.categoryPosition"));
    }

    // Other programs read these forms; without them they draw boxes for cones, an empty ring or lines without candles.
    [TestMethod]
    [DataRow(ChartType.ClusteredCone, "chart:solid-type=\"cone\"", 2)]
    [DataRow(ChartType.ClusteredColumn3D, "<dr3d:light ", 8)]
    [DataRow(ChartType.Doughnut, "chart:class=\"chart:circle\"", 1)]
    [DataRow(ChartType.HighLowClose, "chart:class=\"chart:", 1)]
    [DataRow(ChartType.HighLowClose, "<chart:stock-range-line ", 1)]
    [DataRow(ChartType.Radar, "chart:reverse-direction=\"true\"", 1)]
    [DataRow(ChartType.Line, "loext:major-origin=\"0.5\"", 1)]
    [DataRow(ChartType.Surface3D, "chart:deep=\"true\"", 1)]
    [Requirement("FR-ODP-383")]
    public void Save_Type_HasTheFormsThatOtherProgramsRead(ChartType type, string form, int atLeast)
    {
        using var presentation = Presentation.Create();
        _ = Add(presentation, type);

        (Presentation loaded, _, byte[] file) = Save(presentation);
        loaded.Dispose();

        int count = Text(file, "Object 1/content.xml").Split(form).Length - 1;
        Assert.IsGreaterThanOrEqualTo(atLeast, count, form);
        Assert.IsTrue(type != ChartType.HighLowClose || !form.EndsWith("chart:", StringComparison.Ordinal) || count == 1, "the series of a stock chart have no class");
    }

    private static ChartFrame Add(Presentation presentation, ChartType type)
    {
        ChartFrame frame = presentation.Slides.Add(presentation.Masters[0].Layouts[^1]).Shapes.Shapes.AddChart(type, s_bounds);
        frame.Name = "Chart";
        return frame;
    }

    private static ChartFrame Find(Presentation presentation)
    {
        return (ChartFrame)presentation.Slides[0].Shapes.FindByName("Chart").Single();
    }

    private static void AssertSameSeries(ChartSeries expected, ChartSeries actual)
    {
        Assert.AreEqual(expected.GetEffectiveName(), actual.GetEffectiveName());
        CollectionAssert.AreEqual(OdfChartRun.Numbers(expected.Values), OdfChartRun.Numbers(actual.Values));
        if (expected.Group.Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble)
        {
            CollectionAssert.AreEqual(OdfChartRun.Numbers(expected.XValues), OdfChartRun.Numbers(actual.XValues));
            return;
        }

        CollectionAssert.AreEqual(OdfChartRun.Texts(expected.Categories), OdfChartRun.Texts(actual.Categories));
    }

    private static (Presentation Loaded, ConversionReport Report, byte[] File) Save(Presentation presentation, DocumentFormat format = DocumentFormat.Odp, LayoutServices? layout = null, OdpSaveOptions? options = null)
    {
        var collector = new ConversionReportCollector();
        using var stream = new MemoryStream();
        presentation.Save(stream, format, new SaveOptions { Layout = layout ?? LayoutServices.None, Odp = (options ?? new OdpSaveOptions()) with { ReportCollector = collector } });
        byte[] file = stream.ToArray();
        return (Presentation.Load(new MemoryStream(file)), collector.Report!, file);
    }

    private static Dictionary<string, byte[]> Entries(byte[] file)
    {
        using var zip = new ZipArchive(new MemoryStream(file));
        var entries = new Dictionary<string, byte[]>();
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using var content = new MemoryStream();
            using Stream stream = entry.Open();
            stream.CopyTo(content);
            entries.Add(entry.FullName, content.ToArray());
        }

        return entries;
    }

    private static string Text(byte[] file, string end)
    {
        return System.Text.Encoding.UTF8.GetString(Entries(file).Single(entry => entry.Key.EndsWith(end, StringComparison.Ordinal)).Value);
    }

    private static byte[] Replace(byte[] file, string end, string text)
    {
        using var output = new MemoryStream();
        output.Write(file);
        using (var zip = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry old = zip.Entries.Single(entry => entry.FullName.EndsWith(end, StringComparison.Ordinal));
            string name = old.FullName;
            old.Delete();
            using Stream stream = zip.CreateEntry(name).Open();
            stream.Write(System.Text.Encoding.UTF8.GetBytes(text));
        }

        return output.ToArray();
    }

    /// <summary>Draws every chart as a picture of one pixel.</summary>
    private sealed class Snapshot : IChartSnapshotService
    {
        public ReadOnlyMemory<byte> RenderPicture(ChartFrame frame, int dotsPerInch, CancellationToken cancellationToken)
        {
            return OdfChartRun.ImageFixturesPng;
        }
    }
}
