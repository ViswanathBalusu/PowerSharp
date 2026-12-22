// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>Where the underline of a font lies.</summary>
/// <param name="PositionPt">The distance of the top of a single underline below the baseline.</param>
/// <param name="ThicknessPt">The thickness <c>t</c> of which all 18 styles are multiples.</param>
internal readonly record struct UnderlineMetrics(double PositionPt, double ThicknessPt)
{
    private const double MissingThickness = 0.05;
    private const double MissingPosition = 0.1;

    /// <summary>Gets the metrics of <c>post</c>, with the deltas of <c>MVAR</c> at a variation instance (FR-LYT-290).</summary>
    internal static UnderlineMetrics Get(FontFace? face, in VariationCoordinates coordinates, double size)
    {
        if (face is null)
        {
            return new UnderlineMetrics(MissingPosition * size, MissingThickness * size);
        }

        FontMetrics metrics = face.GetMetrics(coordinates);
        double unit = size / metrics.UnitsPerEm;
        return new UnderlineMetrics(
            -metrics.UnderlinePosition * unit,
            metrics.UnderlineThickness > 0 ? metrics.UnderlineThickness * unit : MissingThickness * size);
    }
}

/// <summary>
/// The outlines of the 18 underline styles (FR-LYT-291). The patterns are multiples of the thickness <c>t</c> as PowerPoint 16.0 build
/// 20625 writes them into PDF: dashes start where the stretch starts and are cut at its end; waves are triangles with sides at 45
/// degrees that always run a whole number of periods, and thin waves are hairlines: one pixel wide at every resolution.
/// </summary>
internal static class UnderlineGeometry
{
    private const float MinThickness = 0.01f;
    private const int MaxRepeats = 1 << 16;

    private static readonly float[] s_dot = [1, 1];
    private static readonly float[] s_dash = [3, 2];
    private static readonly float[] s_longDash = [7, 4];
    private static readonly float[] s_dotDash = [3, 2, 1, 2];
    private static readonly float[] s_dotDotDash = [3, 2, 1, 2, 1, 2];

    /// <summary>Tells whether a style is drawn as open lines to stroke with a hairline; the others are areas to fill.</summary>
    internal static bool IsHairline(UnderlineStyle style)
    {
        return style is UnderlineStyle.Wavy or UnderlineStyle.WavyDouble;
    }

    /// <summary>Adds the underline of a stretch of a line.</summary>
    /// <param name="path">The path that receives closed contours, or open ones when the style <see cref="IsHairline">is a hairline</see>.</param>
    /// <param name="style">The style.</param>
    /// <param name="left">Where the stretch starts.</param>
    /// <param name="right">Where it ends.</param>
    /// <param name="baseline">The baseline of the text.</param>
    /// <param name="metrics">The position and thickness.</param>
    internal static void Add(PathBuilder path, UnderlineStyle style, float left, float right, float baseline, UnderlineMetrics metrics)
    {
        float t = Math.Max((float)metrics.ThicknessPt, MinThickness);
        float top = baseline + (float)metrics.PositionPt;
        bool heavy = style is UnderlineStyle.Heavy or UnderlineStyle.DottedHeavy or UnderlineStyle.DashHeavy or UnderlineStyle.DashLongHeavy
            or UnderlineStyle.DotDashHeavy or UnderlineStyle.DotDotDashHeavy;

        // A heavy line is 1.5 t high and starts one thickness higher.
        float bandTop = heavy ? top - t : top;
        float bandBottom = heavy ? top + (t / 2) : top + t;
        if (!(right > left))
        {
            return;
        }

        switch (style)
        {
            case UnderlineStyle.None:
                return;
            case UnderlineStyle.Double:
                Box(path, left, right, top - t, top - (t / 2));
                Box(path, left, right, top + (t / 2), top + t);
                return;
            case UnderlineStyle.Dotted or UnderlineStyle.DottedHeavy:
                Dashes(path, s_dot, left, right, bandTop, bandBottom, t);
                return;
            case UnderlineStyle.Dash or UnderlineStyle.DashHeavy:
                Dashes(path, s_dash, left, right, bandTop, bandBottom, t);
                return;
            case UnderlineStyle.DashLong or UnderlineStyle.DashLongHeavy:
                Dashes(path, s_longDash, left, right, bandTop, bandBottom, t);
                return;
            case UnderlineStyle.DotDash or UnderlineStyle.DotDashHeavy:
                Dashes(path, s_dotDash, left, right, bandTop, bandBottom, t);
                return;
            case UnderlineStyle.DotDotDash or UnderlineStyle.DotDotDashHeavy:
                Dashes(path, s_dotDotDash, left, right, bandTop, bandBottom, t);
                return;
            case UnderlineStyle.Wavy:
                Wave(path, left, right, top - (t / 2), 2 * t, 4 * t, 0);
                return;
            case UnderlineStyle.WavyHeavy:
                Wave(path, left, right, top - (t / 2), 1.5f * t, 3 * t, t / 2);
                return;
            case UnderlineStyle.WavyDouble:
                Wave(path, left, right, top - t, t, 2 * t, 0);
                Wave(path, left, right, top, t, 2 * t, 0);
                return;
            default:
                Box(path, left, right, bandTop, bandBottom);
                return;
        }
    }

    /// <summary>Adds a rectangle, clockwise on the screen.</summary>
    internal static void Box(PathBuilder path, float left, float right, float top, float bottom)
    {
        _ = path.MoveTo(new Vector2(left, top)).LineTo(new Vector2(right, top)).LineTo(new Vector2(right, bottom)).LineTo(new Vector2(left, bottom)).Close();
    }

    private static void Dashes(PathBuilder path, float[] pattern, float left, float right, float top, float bottom, float t)
    {
        double pen = left;
        for (int i = 0; pen < right && i < MaxRepeats; i += 2)
        {
            double end = Math.Min(right, pen + (pattern[i % pattern.Length] * t));
            Box(path, (float)pen, (float)end, top, bottom);
            pen += (pattern[i % pattern.Length] + pattern[(i + 1) % pattern.Length]) * t;
        }
    }

    // A zigzag whose upper vertices are at "top" and whose lower vertices are "height" below, as a band "thickness" high or as a
    // line when that is 0.
    private static void Wave(PathBuilder path, float left, float right, float top, float height, float period, float thickness)
    {
        int periods = (int)Math.Min(MaxRepeats, Math.Ceiling(((double)right - left) / period));
        int last = 2 * periods;
        _ = path.MoveTo(Vertex(0));
        for (int i = 1; i <= last; i++)
        {
            _ = path.LineTo(Vertex(i));
        }

        if (thickness == 0)
        {
            return;
        }

        for (int i = last; i >= 0; i--)
        {
            _ = path.LineTo(Vertex(i) + new Vector2(0, thickness));
        }

        _ = path.Close();

        Vector2 Vertex(int index)
        {
            return new Vector2(left + (index * period / 2), top + ((index & 1) == 0 ? 0 : height));
        }
    }
}
#pragma warning restore PSR003
