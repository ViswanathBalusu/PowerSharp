// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Charts;

/// <summary>Draws the legend (T17.09.03, FR-CHR-077, spec 17 section 6.4.3). A key looks like its series, point, trendline or band.</summary>
internal static class LegendEmitter
{
    internal static void Emit(ChartScene scene, ChartPlacedLegend legend)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(legend);
        scene.Paint(ChartAreaLayout.GetOutline(legend.Bounds), legend.Style);
        scene.DrawShapes(shapes =>
        {
            foreach (ChartPlacedLegendEntry entry in legend.Entries)
            {
                DrawKey(shapes, entry.Entry.Key, entry.Key, entry.Entry.Style, entry.Entry.Marker);
            }
        });
        foreach (ChartPlacedLegendEntry entry in legend.Entries)
        {
            scene.Draw(entry.Text);
        }
    }

    /// <summary>Draws a key; the data table has the same ones.</summary>
    /// <param name="scene">The drawing.</param>
    /// <param name="kind">The kind of the key.</param>
    /// <param name="box">Its place.</param>
    /// <param name="style">The formatting of the series or point.</param>
    /// <param name="marker">The symbol, or <see langword="null"/>.</param>
    internal static void DrawKey(ChartScene scene, ChartLegendKeyKind kind, ChartRect box, ChartElementStyle style, PlottedMarker? marker = null)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(style);
        switch (kind)
        {
            case ChartLegendKeyKind.Line or ChartLegendKeyKind.Marker:
                if (kind == ChartLegendKeyKind.Line)
                {
                    double length = Math.Min(scene.Parameters.Layout.LegendLineKeyLength, box.Width);
                    var line = new PathBuilder()
                        .MoveTo(new((float)(box.CenterX - (length / 2)), (float)box.CenterY))
                        .LineTo(new((float)(box.CenterX + (length / 2)), (float)box.CenterY))
                        .ToPath();
                    scene.Paint(line, style with { Fill = null, Effects = null });
                }

                // A symbol is as large as in the chart, but not larger than the key of a bar, as measured.
                if (marker is not null)
                {
                    MarkerGeometry.Draw(scene, marker with { Style = marker.Style with { Effects = null } }, new((float)box.CenterX, (float)box.CenterY), (float)Math.Min(marker.Size, box.Height));
                }

                break;
            case ChartLegendKeyKind.Circle:
                scene.Paint(ChartAreaLayout.GetOutline(box.CenterSquare(), (float)(Math.Min(box.Width, box.Height) / 2)), style with { Effects = null });
                break;
            default:
                scene.Paint(ChartAreaLayout.GetOutline(box), style with { Effects = null });
                break;
        }
    }
}
