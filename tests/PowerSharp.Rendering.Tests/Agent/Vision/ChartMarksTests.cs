// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Vision;

/// <summary>Marks of chart titles, legend entries, axes, series and points (T38.13.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-177")]
public sealed class ChartMarksTests
{
    [TestMethod]
    public void ElementsOfAColumnChart_AreMarkedWithTheirRefs()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        var data = new NewChartData(["a", "b"], [new NewChartSeries("North", [1, 4]), new NewChartSeries("South", [3, 2])]);
        ChartFrame frame = slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, TestSceneEnvironment.Box(100, 50, 600, 400), data);
        _ = frame.Chart.SetTitle("Sales");

        MarkMap map = scene.Render(new VisionRenderOptions { MarkScope = MarkScope.ChartElements }).Marks;

        string chart = ElementRef.Of(frame.Chart).ToString();
        var bounds = map.Entries.ToDictionary(entry => entry.Ref.ToString()[chart.Length..], static entry => entry.Bounds);
        foreach (string part in new[] { "/title", "/legend/legendEntry:0", "/legend/legendEntry:1", "/axis:category", "/axis:value", "/series:0", "/series:1/point:1" })
        {
            Assert.IsTrue(bounds.ContainsKey(part), part + " is missing: " + string.Join(' ', bounds.Keys));
        }

        // The columns stand on the category axis, one group beside the other, and the taller value gives the taller column.
        Assert.IsTrue(bounds["/series:0/point:1"].Height > bounds["/series:0/point:0"].Height);
        Assert.IsTrue(bounds["/series:0/point:0"].X < bounds["/series:1/point:0"].X);
        Assert.IsTrue(bounds["/series:1/point:0"].X < bounds["/series:0/point:1"].X);
        Assert.IsTrue(bounds["/title"].Y < bounds["/legend/legendEntry:0"].Y);
        // A legend entry is a node of the model only when the file has an override for it.
        foreach (MarkMapEntry entry in map.Entries.Where(static entry => !entry.Ref.ToString().Contains("/legendEntry:", StringComparison.Ordinal)))
        {
            Assert.IsTrue(ElementRef.TryParse(entry.Ref.ToString(), out ElementRef? parsed));
            Assert.IsTrue(parsed.Resolve(scene.Presentation).Succeeded, entry.Ref.ToString());
        }
    }

    [TestMethod]
    public void PieSlices_HaveDifferentBounds()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        var data = new NewChartData(["a", "b"], [new NewChartSeries("s", [1, 1])]);
        _ = scene.Presentation.Slides[0].Shapes.Shapes.AddChart(ChartType.Pie, TestSceneEnvironment.Box(100, 50, 400, 400), data);

        MarkMap map = scene.Render(new VisionRenderOptions { MarkScope = MarkScope.ChartElements }).Marks;

        PixelBounds[] slices = [.. map.Entries.Where(static entry => entry.Ref.ToString().Contains("/point:", StringComparison.Ordinal)).Select(static entry => entry.Bounds)];
        Assert.HasCount(2, slices);
        Assert.AreNotEqual(slices[0], slices[1]);
    }
}
