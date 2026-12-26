// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Builder;

namespace PowerSharp.Tests.Pictures;

/// <summary>Tests of the images that a chart uses (T34.12.07, FR-IMG-047 to FR-IMG-049): of its elements, its text and the shapes drawn on it.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-047")]
[Requirement("FR-IMG-048")]
[Requirement("FR-IMG-049")]
public sealed class ChartImageUsageTests
{
    private static readonly Rect2D s_box = new(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(4));

    /// <summary>Gets the types that a chart can be made with.</summary>
    public static IEnumerable<ChartType> Types => ChartTypes.All.Where(static type => type is not (ChartType.Combination or ChartType.Unknown));

    [TestMethod]
    public void AnImageOfAChart_IsUsed_AndStaysInTheFile()
    {
        using var presentation = Presentation.Create();
        (ChartFrame frame, PresentationImage[] images) = Fill(presentation);
        PresentationImage unused = presentation.Images.Add(TestPng.Create(50, 1));

        foreach (PresentationImage image in images)
        {
            ImageUsage usage = Assert.ContainsSingle(image.Usages);
            Assert.AreSame(frame, usage.Node);
            Assert.AreEqual(ImageUsageKind.ShapeFill, usage.Kind);
            Assert.IsFalse(presentation.Images.Remove(image));
        }

        Assert.AreEqual(1, presentation.Images.RemoveUnused());
        CollectionAssert.DoesNotContain(presentation.Images.ToArray(), unused);
        CollectionAssert.IsSubsetOf(images, presentation.Images.ToArray());

        using var saved = new MemoryStream();
        presentation.Save(saved, DocumentFormat.Pptx);
        saved.Position = 0;
        using var again = Presentation.Load(saved);
        Assert.AreEqual(0, again.Images.RemoveUnused());
        Assert.HasCount(images.Length, again.Images);
        Assert.IsTrue(again.Images.All(static image => image.Usages.Count == 1), "What the chart part shows is counted once, as the content that the frame keeps.");
    }

    [TestMethod]
    public void ReplaceEverywhere_ChangesTheImagesOfAChart()
    {
        using var presentation = Presentation.Create();
        (ChartFrame frame, PresentationImage[] images) = Fill(presentation);
        PresentationImage next = presentation.Images.Add(TestPng.Create(60, 1));
        long version = presentation.Version;

        presentation.Images.ReplaceEverywhere(images[0], next);

        Assert.AreEqual(version + 1, presentation.Version);
        foreach (PresentationImage image in images.Skip(1))
        {
            presentation.Images.ReplaceEverywhere(image, next);
        }

        Assert.IsTrue(images.All(static image => image.Usages.Count == 0));
        Assert.HasCount(images.Length, next.Usages);
        Assert.AreEqual(next.Reference, ((PictureFill)frame.Chart.Series[0].Format.Fill!).Blip.Image);
        Assert.AreEqual(images.Length, presentation.Images.RemoveUnused());
    }

    /// <summary>A copy of a chart reaches every element, so that an element that it reaches and the list of images does not is one that was forgotten.</summary>
    [TestMethod]
    [DynamicData(nameof(Types))]
    public void EveryFormatAndTextOfAChart_IsListed(ChartType type)
    {
        using var presentation = Presentation.Create();
        Chart chart = presentation.Slides.Add(presentation.Layouts[0]).Shapes.Shapes.AddChart(type, s_box).Chart;
        ShowEverything(chart);

        // The first read makes the parts that nobody asked for yet.
        _ = ChartImages.TextsOf(chart).Count();
        int formats = ChartImages.FormatsOf(chart).Distinct().Count();
        int texts = ChartImages.TextsOf(chart).Distinct().Count();
        int copiedFormats = 0;
        int copiedTexts = 0;
        _ = new ChartCloner(mapImages: _ => copiedFormats++, onTextCloned: (_, _) => copiedTexts++).Clone(chart);

        Assert.AreEqual(copiedFormats, formats, "formats");
        Assert.AreEqual(copiedTexts, texts, "texts");
    }

    private static PictureFill FillOf(PresentationImage image)
    {
        return new PictureFill(new Blip(image.Reference), mode: new StretchMode(RelativeRect.None));
    }

    private static (ChartFrame Frame, PresentationImage[] Images) Fill(Presentation presentation)
    {
        ChartFrame frame = presentation.Slides.Add(presentation.Layouts[0]).Shapes.Shapes.AddChart(ChartType.ClusteredColumn, s_box);
        Chart chart = frame.Chart;
        PresentationImage[] images = [.. Enumerable.Range(0, 5).Select(index => presentation.Images.Add(TestPng.Create(10 + index, 4)))];
        chart.Series[0].Format.Fill = FillOf(images[0]);
        chart.Series[0].GetOrCreatePointFormat(1).Format.Fill = FillOf(images[1]);
        chart.PlotArea.Format.Fill = FillOf(images[2]);
        chart.SetTitle("Title").Text!.Rich!.Paragraphs[0].Items.OfType<Run>().First().Properties.Fill = FillOf(images[3]);
        AutoShape drawn = chart.GetOrCreateUserShapes().Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(1), Length.FromInches(1)));
        drawn.Format.Fill = FillOf(images[4]);
        return (frame, images);
    }

    private static void ShowEverything(Chart chart)
    {
        Try(() => chart.SetTitle("Title"));
        Try(() => chart.ShowLegend().GetOrCreateEntry(0).GetOrCreateTextFormat());
        Try(() => chart.PlotArea.ShowDataTable());
        foreach (ChartAxis axis in chart.PlotArea.Axes)
        {
            Try(() => axis.SetGridlines(true, true));
            Try(() => axis.SetTitle("Axis"));
            Try(() => axis.DisplayUnits = new DisplayUnits(BuiltInDisplayUnit.Thousands, showLabel: true));
        }

        foreach (ChartGroup group in chart.PlotArea.Groups)
        {
            Try(() => group.GetOrCreateDataLabels().GetOrCreateLeaderLines());
            Try(() => (group as BarChartGroup)?.ShowSeriesLines());
            Try(() => (group as OfPieChartGroup)?.ShowSeriesLines());
            Try(() => (group as LineChartGroup)?.ShowDropLines());
            Try(() => (group as LineChartGroup)?.ShowHighLowLines());
            Try(() => (group as LineChartGroup)?.ShowUpDownBars());
            Try(() => (group as AreaChartGroup)?.ShowDropLines());
            Try(() => (group as StockChartGroup)?.ShowDropLines());
            Try(() => (group as StockChartGroup)?.ShowHighLowLines());
            Try(() => (group as StockChartGroup)?.ShowUpDownBars());
            Try(() => (group as SurfaceChartGroup)?.GetOrCreateBandFormat(0));
            foreach (ChartSeries series in group.Series)
            {
                Try(() => series.GetOrCreateMarker());
                Try(() => series.GetOrCreatePointFormat(0).GetOrCreateMarker());
                Try(() => series.GetOrCreateDataLabels().GetOrCreateLeaderLines());
                Try(() => series.GetOrCreateDataLabels().GetOrCreateLabel(0).SetText(chart.Title!.Text!.Rich!.Clone()));
                Try(() => series.AddTrendline(TrendlineType.Linear).GetOrCreateLabel());
                Try(() => series.SetErrorBars(ErrorBarDirection.Y, ErrorBarValueType.Fixed, 1));
            }
        }
    }

    // Which elements a type has is what other tests check.
    private static void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or NotSupportedException or ChartException)
        {
        }
    }
}
