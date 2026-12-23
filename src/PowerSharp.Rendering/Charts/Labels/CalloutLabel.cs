// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Charts;

/// <summary>Labels in the form of a callout, whose pointer ends at the point (T17.17.05, FR-CHR-091).</summary>
internal static class CalloutLabel
{
    private const double Unit = 100_000;

    /// <summary>Gets the geometry of a callout with a pointer to a place.</summary>
    /// <param name="shape">The shape; one without a pointer keeps its form.</param>
    /// <param name="box">The box of the label.</param>
    /// <param name="tip">The end of the pointer.</param>
    internal static PresetGeometry Create(PresetShape shape, ChartRect box, ChartPlace tip)
    {
        var geometry = PresetGeometry.Create(shape);
        if (box.IsEmpty)
        {
            return geometry;
        }

        string name = shape.ToString();
        if (shape is PresetShape.WedgeRectangleCallout or PresetShape.WedgeRoundRectangleCallout or PresetShape.WedgeEllipseCallout or PresetShape.CloudCallout)
        {
            return geometry.WithAdjustment("adj1", Share(tip.X - box.CenterX, box.Width)).WithAdjustment("adj2", Share(tip.Y - box.CenterY, box.Height));
        }

        // The last two values of a callout with a line of one to three parts are the end of the line.
        int last = name.EndsWith("Callout1", StringComparison.Ordinal) ? 4 : name.EndsWith("Callout2", StringComparison.Ordinal) ? 6 : name.EndsWith("Callout3", StringComparison.Ordinal) ? 8 : 0;
        return last == 0 ? geometry
            : geometry.WithAdjustment(Adjustment(last - 1), Share(tip.Y - box.Y, box.Height)).WithAdjustment(Adjustment(last), Share(tip.X - box.X, box.Width));

        static string Adjustment(int index)
        {
            return "adj" + (char)('0' + index);
        }
    }

    /// <summary>Gets the size of a shape whose text rectangle has a size.</summary>
    internal static (double Width, double Height) Enlarge(PresetShape shape, double width, double height, CancellationToken ct)
    {
        const int Steps = 24;
        var geometry = PresetGeometry.Create(shape);
        (double fullWidth, double fullHeight) = (width, height);
        for (int i = 0; i < Steps; i++)
        {
            RectangleF text = ShapeOutline.Of(geometry, new((float)fullWidth, (float)fullHeight), ct).TextRectangle;
            (double nextWidth, double nextHeight) = (width + fullWidth - text.Width, height + fullHeight - text.Height);
            if (!(nextWidth <= 4 * width) || !(nextHeight <= 4 * height))
            {
                break;
            }

            bool isDone = Math.Abs(nextWidth - fullWidth) < 0.01 && Math.Abs(nextHeight - fullHeight) < 0.01;
            (fullWidth, fullHeight) = (nextWidth, nextHeight);
            if (isDone)
            {
                break;
            }
        }

        return (fullWidth, fullHeight);
    }

    /// <summary>Draws the box of a label as a callout.</summary>
    internal static void Draw(ChartScene scene, PresetGeometry geometry, ChartRect box, ChartElementStyle style, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var outline = ShapeOutline.Of(geometry, new((float)box.Width, (float)box.Height), ct);
        foreach (ShapePath path in outline.Paths)
        {
            scene.PaintAt(path.Path, new Vector2((float)box.X, (float)box.Y), style with { Fill = path.Fill == PathFillMode.None ? null : style.Fill, Line = path.IsStroked ? style.Line : null });
        }
    }

    private static long Share(double distance, double size)
    {
        return (long)Math.Clamp(Math.Round(distance / size * Unit), int.MinValue, int.MaxValue);
    }
}
