// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Docs;

/// <summary>Compiles and runs the code of <c>docs/guide/charts/rendering.md</c> and <c>axis-scaling.md</c> (T17.30.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-150")]
[Requirement("FR-CHR-030")]
public sealed class ChartRenderingGuideSnippets
{
    private const string Folder = "docs/guide/charts";

    [TestMethod]
    [DataRow("rendering.md")]
    [DataRow("axis-scaling.md")]
    public void TheCodeOfTheGuide_IsTheCodeThatRunsHere(string guide)
    {
        GuideDocument.AssertCompiled(guide, "ChartRenderingGuideSnippets.cs", Folder);
        GuideDocument.AssertLinks(guide, Folder);
    }

    [TestMethod]
    public void TheCodeOfTheGuide_Runs()
    {
        using var presentation = Presentation.Create();
        var bounds = new Rect2D(Length.FromPoints(50), Length.FromPoints(50), Length.FromPoints(500), Length.FromPoints(300));
        Chart chart = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddChart(ChartType.ClusteredColumn, bounds, new NewChartData(["a", "b", "c"], [new NewChartSeries("Sales", [12, 47, 31])])).Chart;

        Places(chart);
        Parameters(chart);
        Modes(chart);
        Scale(chart);
    }

    private static void Places(Chart chart)
    {
        ChartLayout layout = chart.Frame.GetActualLayout();
        ChartBox plot = layout.PlotAreaInner;
        Console.WriteLine($"The bars are drawn in {plot.Width.ToPoints():0} by {plot.Height.ToPoints():0} pt.");
        foreach (DataPointLayout point in layout.Series[0].Points)
        {
            Console.WriteLine($"Point {point.PointIndex}: {point.Kind} from {point.Bounds.X.ToPoints():0.0} to {point.Bounds.Right.ToPoints():0.0} pt");
        }

        ChartBox bar = layout.Series[0].Points[1].Bounds;
        ChartHit? hit = layout.HitTest(bar.X + (bar.Width / 2), bar.Y + (bar.Height / 2));
        Console.WriteLine(hit?.Steps.Count);

        Assert.IsNotNull(hit);
        Assert.AreEqual(bar, hit.Bounds);

        // The formula of the guide: one series, so the bar is slot / (1 + gap) wide and in the middle of its slot.
        double slot = plot.Width.ToPoints() / 3;
        double gap = chart.PlotArea.Groups.OfType<BarChartGroup>().Single().GapWidth / 100d;
        Assert.AreEqual(slot / (1 + gap), bar.Width.ToPoints(), 0.01);
        Assert.AreEqual(plot.X.ToPoints() + (1.5 * slot), bar.X.ToPoints() + (bar.Width.ToPoints() / 2), 0.01);
    }

    private static void Parameters(Chart chart)
    {
        ChartRenderParameters defaults = ChartRenderParameters.Default;
        ChartRenderParameters airy = defaults with { Layout = defaults.Layout with { ChartAreaPadding = 20 } };
        ChartLayout wide = chart.Frame.GetActualLayout(new ChartLayoutOptions { Parameters = airy });

        Assert.IsLessThan(chart.Frame.GetActualLayout().PlotAreaInner.Width.ToPoints(), wide.PlotAreaInner.Width.ToPoints());
    }

    private static void Modes(Chart chart)
    {
        var modes = new ChartRenderOptions { ColorVisionSafe = true, ResolveLabelCollisions = true };
        ChartLayout clear = chart.Frame.GetActualLayout(new ChartLayoutOptions { Charts = modes });

        Assert.AreEqual(chart.Frame.GetActualLayout().PlotAreaInner, clear.PlotAreaInner);
    }

    private static void Scale(Chart chart)
    {
        AxisScale scale = chart.Frame.GetActualLayout().Axes.Single(static axis => axis.Role == AxisRole.PrimaryValue).Scale;
        Console.WriteLine($"{scale.Minimum} to {scale.Maximum} in steps of {scale.MajorUnit}");
        Console.WriteLine(scale.MaximumIsAuto);
        Assert.AreEqual("0 50 5 True", Text(scale));

        ChartAxis axis = chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!;
        axis.Scaling = axis.Scaling with { Minimum = 10 };
        axis.MajorUnit = 20;

        Assert.AreEqual("10 50 20 True", Text(chart.Frame.GetActualLayout().Axes.Single(static axis => axis.Role == AxisRole.PrimaryValue).Scale));
    }

    private static string Text(AxisScale scale)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{scale.Minimum} {scale.Maximum} {scale.MajorUnit} {scale.MaximumIsAuto}");
    }
}
