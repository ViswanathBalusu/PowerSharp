// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Charts;

/// <summary>Maps the titles, the legend, the plot area with its walls and the view of a 3D chart (FR-ODP-275, FR-ODP-276).</summary>
internal static class ChartLayoutMapper
{
    /// <summary>Maps a title of the chart or of an axis.</summary>
    /// <param name="node">The <c>chart:title</c>.</param>
    /// <param name="text">Its text.</param>
    /// <param name="target">The title.</param>
    /// <param name="size">The size of the chart, for the position, or <see langword="null"/> when a position does not count.</param>
    public static void MapTitle(OdfChartNode node, TextBody text, ChartTitle target, Size2D? size)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(target);
        OdfChartStyle style = node.GetStyle();
        if (style.GetDegrees(OdfNamespace.Style, "rotation-angle") is { } degrees)
        {
            text.Properties.Rotation = Angle.FromDegrees(AxisMapper.ToClockwise(degrees));
        }

        target.SetText(text);
        target.Overlay = node.Get(OdfNamespace.Loext, "overlay") == "true";
        ChartFormattingMapper.ApplyArea(style, target.Format);
        if (size is { } chart)
        {
            target.Layout = GetPosition(node, style, chart);
        }
    }

    /// <summary>Maps the legend.</summary>
    /// <param name="node">The <c>chart:legend</c>.</param>
    /// <param name="chart">The chart.</param>
    /// <param name="size">The size of the chart, or <see langword="null"/>.</param>
    public static void MapLegend(OdfChartNode node, Chart chart, Size2D? size)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(chart);
        string? wanted = node.Get("legend-position");
        (LegendPosition position, bool isExact) = wanted switch
        {
            "start" => (LegendPosition.Left, true),
            "top" => (LegendPosition.Top, true),
            "bottom" => (LegendPosition.Bottom, true),
            "top-end" => (LegendPosition.TopRight, true),
            "top-start" => (LegendPosition.Top, false),
            "bottom-start" or "bottom-end" => (LegendPosition.Bottom, false),
            _ => (LegendPosition.Right, true),
        };
        OdfChartStyle style = node.GetStyle();
        Legend legend = chart.ShowLegend(position);
        legend.Overlay = node.Get(OdfNamespace.Loext, "overlay") == "true";
        if (!isExact || node.Get("legend-align") is "start" or "end")
        {
            style.Part.Document.Losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, node.Location, deduplicationKey: "odf.chart.legendPosition");
        }

        if (size is { } area)
        {
            legend.Layout = GetPosition(node, style, area);
        }

        ChartFormattingMapper.ApplyArea(style, legend.Format);
        style.ApplyText(legend.TextFormat);
    }

    /// <summary>Maps the place and the look of the plot area.</summary>
    /// <param name="node">The <c>chart:plot-area</c>.</param>
    /// <param name="chart">The chart.</param>
    /// <param name="size">The size of the chart, or <see langword="null"/>.</param>
    public static void MapPlotArea(OdfChartNode node, Chart chart, Size2D? size)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(chart);
        OdfChartStyle style = node.GetStyle();
        if (size is { } area && style.GetFlag("auto-position") != true && style.GetFlag("auto-size") != true)
        {
            // Newer programs write the rectangle of the axes too, which does not depend on how the labels are measured.
            OdfChartNode? inner = node.Children.FirstOrDefault(static child => child.LocalName == "coordinate-region");
            chart.PlotArea.Layout = GetBox(inner ?? node, area, inner is null ? LayoutTarget.Outer : LayoutTarget.Inner);
        }

        bool is3D = style.GetFlag("three-dimensional") == true;
        if (node.Find("wall") is { } wall)
        {
            OdfChartStyle wallStyle = wall.GetStyle();
            if (is3D)
            {
                ChartFormattingMapper.ApplyArea(wallStyle, chart.BackWall.Format);
                ChartFormattingMapper.ApplyArea(wallStyle, chart.SideWall.Format);
            }
            else if (!chart.PlotArea.GroupList.All(static group => ChartKindCapabilities.IsPieFamily(group.Kind)))
            {
                // Without depth the wall is the background of the plot.
                ChartFormattingMapper.ApplyArea(wallStyle, chart.PlotArea.Format);
            }
        }

        if (is3D && node.Find("floor") is { } floor)
        {
            ChartFormattingMapper.ApplyArea(floor.GetStyle(), chart.Floor.Format);
        }

        if (is3D)
        {
            MapView(node, style, chart.View3D, chart.PlotArea.Groups.Any(static group => group is PieChartGroup));
        }

        chart.DisplayBlanksAs = style.Get("treat-empty-cells") switch
        {
            "use-zero" => BlanksDisplay.Zero,
            "ignore" => BlanksDisplay.Span,
            _ => BlanksDisplay.Gap,
        };
        chart.PlotVisibleOnly = style.GetFlag("include-hidden-cells") != true;
    }

    /// <summary>Finds the turns of a view. The matrix turns the chart, and the normal of the view plane is where the camera stands.</summary>
    /// <param name="transform">The value of <c>dr3d:transform</c>, or <see langword="null"/>.</param>
    /// <param name="normal">The value of <c>dr3d:vpn</c>, or <see langword="null"/>.</param>
    /// <param name="up">The value of <c>dr3d:vup</c>, or <see langword="null"/>.</param>
    /// <returns>The turns around the horizontal and the vertical axis in degrees, or <see langword="null"/> when the attributes are not there or damaged.</returns>
    public static (double X, double Y)? ReadRotation(string? transform, string? normal, string? up)
    {
        double[]? matrix = transform is null ? [1, 0, 0, 0, 1, 0, 0, 0, 1] : ReadNumbers(transform, 9);
        double[]? n = normal is null ? [0, 0, 1] : ReadNumbers(normal, 3);
        double[]? u = up is null ? [0, 1, 0] : ReadNumbers(up, 3);
        if ((transform is null && normal is null) || matrix is null || n is null || u is null || !TryNormalize(n) || !TryNormalize(u))
        {
            return null;
        }

        double[] right = [(u[1] * n[2]) - (u[2] * n[1]), (u[2] * n[0]) - (u[0] * n[2]), (u[0] * n[1]) - (u[1] * n[0])];
        if (!TryNormalize(right))
        {
            return null;
        }

        double[] upright = [(n[1] * right[2]) - (n[2] * right[1]), (n[2] * right[0]) - (n[0] * right[2]), (n[0] * right[1]) - (n[1] * right[0])];
        double y = DeterministicMath.Atan2(Row(0, n), Row(0, right));
        double x = DeterministicMath.Atan2(-Row(2, upright), Row(1, upright));
        return (x * 180 / Math.PI, y * 180 / Math.PI);

        double Row(int row, double[] vector)
        {
            return (matrix[row * 3] * vector[0]) + (matrix[(row * 3) + 1] * vector[1]) + (matrix[(row * 3) + 2] * vector[2]);
        }
    }

    private static void MapView(OdfChartNode node, OdfChartStyle style, View3D view, bool isPie)
    {
        if (ReadRotation(node.Get(OdfNamespace.Dr3d, "transform"), node.Get(OdfNamespace.Dr3d, "vpn"), node.Get(OdfNamespace.Dr3d, "vup")) is { } turn)
        {
            // A pie lies on its back in the scene.
            int x = (int)Math.Round(turn.X) + (isPie ? 90 : 0);
            int y = (int)Math.Round(turn.Y);
            view.RotationX = Math.Clamp(x, -90, 90);
            view.RotationY = y < 0 ? y + 360 : y;
        }

        view.RightAngleAxes = style.GetFlag("right-angled-axes") == true;
        view.Perspective = node.Get(OdfNamespace.Dr3d, "projection") == "parallel" ? 0 : 30;
    }

    private static ManualLayout? GetPosition(OdfChartNode node, OdfChartStyle style, Size2D size)
    {
        if (style.GetFlag("auto-position") == true || node.GetLength(OdfNamespace.Svg, "x") is not { } x || node.GetLength(OdfNamespace.Svg, "y") is not { } y)
        {
            return null;
        }

        return new ManualLayout(XMode: LayoutMode.Edge, YMode: LayoutMode.Edge, X: Share(x, size.Width), Y: Share(y, size.Height));
    }

    private static ManualLayout? GetBox(OdfChartNode node, Size2D size, LayoutTarget target)
    {
        return node.GetLength(OdfNamespace.Svg, "x") is { } x && node.GetLength(OdfNamespace.Svg, "y") is { } y
            && node.GetLength(OdfNamespace.Svg, "width") is { } width && node.GetLength(OdfNamespace.Svg, "height") is { } height && width > Length.Zero && height > Length.Zero
            ? new ManualLayout(target, LayoutMode.Edge, LayoutMode.Edge, LayoutMode.Factor, LayoutMode.Factor, Share(x, size.Width), Share(y, size.Height), Share(width, size.Width), Share(height, size.Height))
            : null;
    }

    // Two and a half centimeters of thirty are 0.083333; more digits are only the rounding of the lengths.
    private static double Share(Length part, Length whole)
    {
        return Math.Round(part.Emu / (double)whole.Emu, 6);
    }

    private static double[]? ReadNumbers(string text, int count)
    {
        int start = text.IndexOf('(', StringComparison.Ordinal) + 1;
        double[] numbers = new double[count];
        string[] words = text[start..].TrimEnd(')', ' ').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < count)
        {
            return null;
        }

        for (int i = 0; i < count; i++)
        {
            if (!double.TryParse(words[i], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i]) || !double.IsFinite(numbers[i]))
            {
                return null;
            }
        }

        return numbers;
    }

    private static bool TryNormalize(double[] vector)
    {
        double length = Math.Sqrt((vector[0] * vector[0]) + (vector[1] * vector[1]) + (vector[2] * vector[2]));
        if (!(length > 1e-9) || !double.IsFinite(length))
        {
            return false;
        }

        for (int i = 0; i < 3; i++)
        {
            vector[i] /= length;
        }

        return true;
    }
}
