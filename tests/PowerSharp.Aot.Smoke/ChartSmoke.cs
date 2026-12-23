// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.Aot.Smoke;

/// <summary>The chart step of the NativeAOT smoke app (T17.28.03, NFR-CHR-009): charts of several families are laid out and drawn.</summary>
internal static class ChartSmoke
{
    public static bool Run(ISmokeHost host)
    {
        foreach (ChartType type in (ChartType[])[ChartType.ClusteredColumn, ChartType.Pie, ChartType.Column3D, ChartType.Waterfall])
        {
            using var presentation = Presentation.Create();
            Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
            var bounds = new Rect2D(Length.FromPoints(40), Length.FromPoints(40), Length.FromPoints(400), Length.FromPoints(240));
            ChartFrame frame = slide.Shapes.Shapes.AddChart(type, bounds, new NewChartData(["North", "South", "West"], [new NewChartSeries("Sales", [4, 7.5, 3])]));
            ChartLayout layout = frame.GetActualLayout();
            ChartSnapshot picture = new ChartSnapshotService().Render(frame, new ChartSnapshotRequest(Dpi: 96));
            host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"chart {type}: {layout.Series.Count} series, {picture.PixelWidth} x {picture.PixelHeight} pixels, {picture.Bytes.Length} bytes"));
            if (layout.Series.Count == 0 || layout.PlotAreaInner.Width <= Length.Zero || picture.Bytes.IsEmpty)
            {
                return false;
            }
        }

        return true;
    }
}
