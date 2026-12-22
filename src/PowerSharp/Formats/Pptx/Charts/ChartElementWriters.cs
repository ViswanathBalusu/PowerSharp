// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// The one place where each element is registered whose mapping is a task of its own: title, legend, layout, text, data, axes and what a series and a 3D chart have besides. The writers of the
/// elements around them call these methods.
/// </summary>
/// <remarks>
/// <para>
/// <b>To register a writer</b>, replace the body of its method with a call. An element that its reader leaves to the kept content is written from there without a call; as soon as the reader puts it
/// into the model, the method must write it. Until then <see cref="ChartChildren.Refuse"/> refuses a chart that has the element in the model, so that a save loses nothing.
/// </para>
/// <para><b>Order.</b> The order of the calls does not matter: <see cref="ChartChildren"/> writes the children in the order of the schema.</para>
/// </remarks>
internal static class ChartElementWriters
{
    /// <summary>Adds the <c>c:title</c> of a chart or an axis (T16.09.02).</summary>
    /// <param name="children">The children of the element that has the title.</param>
    /// <param name="title">The title, or <see langword="null"/>.</param>
    public static void Title(ChartChildren children, ChartTitle? title)
    {
        ChartTitleMapper.Add(children, "title", title);
    }

    /// <summary>Adds the <c>c:legend</c> (T16.09.03).</summary>
    /// <param name="children">The children of <c>c:chart</c>.</param>
    /// <param name="legend">The legend, or <see langword="null"/>.</param>
    public static void Legend(ChartChildren children, Legend? legend)
    {
        LegendMapper.Add(children, legend);
    }

    /// <summary>Adds the <c>c:layout</c> of the plot area, a title or the legend (T16.09.04).</summary>
    /// <param name="children">The children of the element that has the layout.</param>
    /// <param name="layout">The layout, or <see langword="null"/>.</param>
    public static void Layout(ChartChildren children, ManualLayout? layout)
    {
        ManualLayoutMapper.Add(children, layout);
    }

    /// <summary>Adds the <c>c:txPr</c> of an element (T16.09.01).</summary>
    /// <param name="children">The children of the element that has the text format.</param>
    /// <param name="format">The text format.</param>
    public static void TextFormat(ChartChildren children, ChartTextFormat format)
    {
        ChartTextMapper.AddFormat(children, format);
    }

    /// <summary>Adds the <c>c:tx</c> of a series (T16.07.05).</summary>
    /// <param name="children">The children of <c>c:ser</c>.</param>
    /// <param name="series">The series.</param>
    public static void SeriesName(ChartChildren children, ChartSeries series)
    {
        ChartTextMapper.AddText(children, series.Name);
    }

    /// <summary>Adds the <c>c:cat</c> or <c>c:xVal</c> of a series (T16.07.05).</summary>
    /// <param name="children">The children of <c>c:ser</c>.</param>
    /// <param name="series">The series.</param>
    public static void Categories(ChartChildren children, ChartSeries series)
    {
        DataSourceWriter.Add(children, series.Categories.Dimension == ChartDimension.XValues ? "xVal" : "cat", series.Categories);
    }

    /// <summary>Adds the <c>c:val</c> or <c>c:yVal</c> of a series (T16.07.05).</summary>
    /// <param name="children">The children of <c>c:ser</c>.</param>
    /// <param name="series">The series.</param>
    public static void Values(ChartChildren children, ChartSeries series)
    {
        DataSourceWriter.Add(children, series.Values.Dimension == ChartDimension.YValues ? "yVal" : "val", series.Values);
    }

    /// <summary>Adds the <c>c:bubbleSize</c> of a series (T16.07.05).</summary>
    /// <param name="children">The children of <c>c:ser</c>.</param>
    /// <param name="series">The series; one that is not in a bubble chart has no sizes.</param>
    public static void BubbleSizes(ChartChildren children, ChartSeries series)
    {
        DataSourceWriter.Add(children, "bubbleSize", series.BubbleSizes);
    }

    /// <summary>Adds an axis (T16.08.04).</summary>
    /// <param name="children">The children of <c>c:plotArea</c>.</param>
    /// <param name="axis">The axis.</param>
    public static void Axis(ChartChildren children, ChartAxis axis)
    {
        AxisWriter.Add(children, axis);
    }

    /// <summary>Adds the <c>c:dLbls</c> of a chart group or a series (T16.10.04).</summary>
    /// <param name="children">The children of the element that has the labels.</param>
    /// <param name="labels">The labels, or <see langword="null"/>.</param>
    public static void DataLabels(ChartChildren children, DataLabelSettings? labels)
    {
        children.Refuse("dLbls", labels is not null, "T16.10.04");
    }

    /// <summary>Adds the points, marker, labels, trendlines, error bars and picture options of a series (S16.10, S16.12).</summary>
    /// <param name="children">The children of <c>c:ser</c>.</param>
    /// <param name="series">The series.</param>
    public static void SeriesDetails(ChartChildren children, ChartSeries series)
    {
        children.Refuse("marker", series.Marker is not null, "T16.10.02");
        children.Refuse("pictureOptions", series.PictureOptions is not null, "T16.12.06");
        children.Refuse("dPt", series.PointFormats.Count > 0, "T16.10.01");
        DataLabels(children, series.DataLabels);
        children.Refuse("trendline", series.TrendlineList.Count > 0, "T16.12.01");
        children.Refuse("errBars", series.ErrorBarList.Count > 0, "T16.12.02");
        children.Refuse("extLst (the inverted fill color)", series.InvertedFillColor is not null, "T16.11.03");
    }

    /// <summary>Adds the <c>c:view3D</c> (T16.12.04).</summary>
    /// <param name="children">The children of <c>c:chart</c>.</param>
    /// <param name="view">The view.</param>
    public static void View3D(ChartChildren children, View3D view)
    {
        bool isSet = view.RotationX is not null || view.RotationY is not null || view.HeightPercent is not null || view.DepthPercent is not null || view.RightAngleAxes is not null || view.Perspective is not null;
        children.Refuse("view3D", isSet, "T16.12.04");
    }

    /// <summary>Adds the floor or a wall of a 3D chart (T16.12.04).</summary>
    /// <param name="children">The children of <c>c:chart</c>.</param>
    /// <param name="name">The local name.</param>
    /// <param name="surface">The surface.</param>
    public static void Surface(ChartChildren children, string name, ChartSurface surface)
    {
        children.Refuse(name, surface.Thickness is not null || surface.PictureOptions is not null || surface.Format.IsDeclared, "T16.12.04");
    }

    /// <summary>Refuses the options of <c>c16r3:dataDisplayOptions16</c> (T16.11.07).</summary>
    /// <param name="children">The children of <c>c:chart</c>.</param>
    /// <param name="chart">The chart.</param>
    public static void Refuse16R3(ChartChildren children, Chart chart)
    {
        children.Refuse("extLst (the display of #N/A)", chart.DisplayNotAvailableAsBlank is not null, "T16.11.07");
    }
}
