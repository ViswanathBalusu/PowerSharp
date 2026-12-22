// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Charts that share a part, and copies of charts (T16.04.07).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-CHM-007")]
[Requirement("FR-CHM-415")]
public sealed class ChartSharingCloneTests
{
    private static string Corners(byte[] saved)
    {
        Presentation presentation = PageRoundTrip.Load(saved);
        return string.Join(' ', presentation.Slides[0].Shapes.Descendants().OfType<ChartFrame>().Select(static frame => frame.Chart.RoundedCorners));
    }

    private static Presentation Shared(params int[] changed)
    {
        Presentation presentation = ChartSaveIntegrationTests.WithParts(ChartDeck.Frame() + ChartDeck.Frame(8) + ChartDeck.Frame(9)).Load();
        presentation.Slides[0].Name = "edited";
        foreach (int index in changed)
        {
            ChartDeck.FrameOf(presentation, index).Chart.RoundedCorners = false;
        }

        return presentation;
    }

    [TestMethod]
    [DataRow(new int[0], "True True True", 1)]
    [DataRow(new[] { 0 }, "False True True", 2)]
    [DataRow(new[] { 2 }, "True True False", 2)]
    [DataRow(new[] { 0, 1 }, "False False True", 3)]
    [DataRow(new[] { 0, 1, 2 }, "False False False", 3)]
    public void SharedPart_IsSplitForEachChangedChart(int[] changed, string corners, int parts)
    {
        byte[] saved = ChartDeck.Save(Shared(changed));

        Assert.AreEqual(corners, Corners(saved));
        string[] names = ChartDeck.Parts(saved, "ppt/charts/").Split(' ');
        Assert.AreEqual((parts, parts), (names.Count(static name => name.StartsWith("chart", System.StringComparison.Ordinal)), names.Count(static name => name.StartsWith("style", System.StringComparison.Ordinal))));

        // A chart of its own has a workbook of its own; the image has no owner.
        Assert.AreEqual((parts, 1), (ChartDeck.Parts(saved, "ppt/embeddings/").Split(' ').Length, ChartDeck.Parts(saved, "ppt/media/").Split(' ').Length));
    }

    [TestMethod]
    public void RemovedCharts_LeaveNoParts()
    {
        Presentation presentation = Shared(1);
        ShapeCollectionRemove(presentation, 1);
        Assert.AreEqual("chart1.xml other1.xml style1.xml", ChartDeck.Parts(ChartDeck.Save(presentation), "ppt/charts/"));

        ShapeCollectionRemove(presentation, 1);
        ShapeCollectionRemove(presentation, 0);
        byte[] saved = ChartDeck.Save(presentation);
        Assert.AreEqual((string.Empty, string.Empty, string.Empty), (ChartDeck.Parts(saved, "ppt/charts/"), ChartDeck.Parts(saved, "ppt/embeddings/"), ChartDeck.Parts(saved, "ppt/media/")));
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void ImportedChart_BringsItsParts_AndItsEdits(bool isChangedBefore, bool isChangedAfter)
    {
        Presentation source = ChartSaveIntegrationTests.WithParts().Load();
        ChartFrame original = ChartDeck.FrameOf(source);
        original.Chart.RoundedCorners = !isChangedBefore;
        Presentation target = PageRoundTrip.Load(new RepairDeck().Build().Build());
        for (int copy = 0; copy < 2; copy++)
        {
            _ = target.Slides[0].Shapes.Shapes.InsertClone(target.Slides[0].Shapes.Shapes.Count, original);
        }

        // Both frames were copied with their workbook, which is stored once.
        int blobs = target.Blobs.Count;
        _ = target.Slides[0].Shapes.Shapes.InsertClone(target.Slides[0].Shapes.Shapes.Count, original);
        Assert.HasCount(blobs, target.Blobs.GetIds());
        source.Dispose();
        if (isChangedAfter)
        {
            ChartDeck.FrameOf(target).Chart.PlotVisibleOnly = false;
        }

        byte[] saved = ChartDeck.Save(target);

        Presentation again = PageRoundTrip.Load(saved);
        Chart chart = ChartDeck.FrameOf(again).Chart;
        Assert.AreEqual((!isChangedBefore, !isChangedAfter, 1, ChartDataSourceKind.EmbeddedWorkbook), (chart.RoundedCorners, chart.PlotVisibleOnly, chart.Series.Count, chart.Data.SourceKind));
        Assert.IsInstanceOfType<PowerSharp.Formatting.PictureFill>(chart.Format.Fill);
        Assert.AreEqual(!isChangedBefore, ChartDeck.FrameOf(again, 1).Chart.RoundedCorners);
    }

    private static void ShapeCollectionRemove(Presentation presentation, int index)
    {
        _ = presentation.Slides[0].Shapes.Shapes.Remove(ChartDeck.FrameOf(presentation, index));
    }
}
