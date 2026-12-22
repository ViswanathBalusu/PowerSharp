// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>Writes the metrics of a page as text that is the same on every machine (FR-SCN-454), for golden files and comparisons.</summary>
/// <remarks>One line for each element, in drawing order. Lengths are in points, rounded to 1/4096.</remarks>
internal static class MetricsSerializer
{
    internal static string ToText(SceneMetrics metrics)
    {
        var text = new StringBuilder();
        foreach (ElementMetrics element in metrics.Elements)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{element.ZIndex} {element.Ref} {element.Kind}");
            Append(text, "geometry", element.GeometryBounds);
            Append(text, "visual", element.VisualBounds);
            _ = text.Append(element.IsOpaque ? " opaque" : "").Append(" off ").Append(Format(element.OffPageFraction));
            if (element.Text is { } own)
            {
                Append(text, "content", own.ContentBounds);
                Append(text, "available", own.AvailableBounds);
                _ = text.Append(CultureInfo.InvariantCulture, $" overflow {Format(own.OverflowPoints)} {own.OverflowLines}/{own.LineCount} size {Format(own.MinFontSize)} scale {Format(own.FontScaleApplied)}");
            }

            if (element.Outline is { } outline)
            {
                _ = text.Append(" outline");
                foreach (Subpath subpath in outline.EnumerateSubpaths())
                {
                    int point = 0;
                    foreach (PathVerb verb in subpath.Verbs)
                    {
                        (char letter, int count) = verb switch
                        {
                            PathVerb.MoveTo => ('M', 1),
                            PathVerb.LineTo => ('L', 1),
                            PathVerb.QuadTo => ('Q', 2),
                            PathVerb.CubicTo => ('C', 3),
                            _ => ('Z', 0),
                        };
                        _ = text.Append(' ').Append(letter);
                        for (int i = 0; i < count; i++, point++)
                        {
                            _ = text.Append(i == 0 ? "" : " ").Append(Format(subpath.Points[point].X)).Append(',').Append(Format(subpath.Points[point].Y));
                        }
                    }
                }
            }

            _ = text.Append('\n');
        }

        return text.ToString();
    }

    private static void Append(StringBuilder text, string name, RectangleF box)
    {
        _ = text.Append(' ').Append(name).Append(" (").Append(Format(box.X)).Append(' ').Append(Format(box.Y)).Append(' ').Append(Format(box.Width)).Append(' ').Append(Format(box.Height)).Append(')');
    }

    private static string Format(float value)
    {
        // Adding 0 makes a negative zero a positive one.
        double rounded = Math.Round(value * 4096.0, MidpointRounding.AwayFromZero) / 4096 + 0.0;
        return rounded.ToString("0.############", CultureInfo.InvariantCulture);
    }
}
