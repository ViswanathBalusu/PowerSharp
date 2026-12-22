// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Paths;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>Where the strikethrough of a font lies.</summary>
/// <param name="PositionPt">The distance of the top of a single line above the baseline.</param>
/// <param name="ThicknessPt">The thickness of one line.</param>
internal readonly record struct StrikeMetrics(double PositionPt, double ThicknessPt)
{
    /// <summary>
    /// Gets <c>yStrikeoutPosition</c> and <c>yStrikeoutSize</c> of <c>OS/2</c>; without them half the x-height and the underline thickness
    /// (FR-LYT-292).
    /// </summary>
    internal static StrikeMetrics Get(FontFace? face, in VariationCoordinates coordinates, double size)
    {
        double underline = UnderlineMetrics.Get(face, coordinates, size).ThicknessPt;
        if (face is null)
        {
            return new StrikeMetrics(0.25 * size, underline);
        }

        FontMetrics metrics = face.GetMetrics(coordinates);
        double unit = size / metrics.UnitsPerEm;
        return new StrikeMetrics(
            metrics.StrikeoutPosition != 0 ? metrics.StrikeoutPosition * unit : metrics.XHeight * unit / 2,
            metrics.StrikeoutSize > 0 ? metrics.StrikeoutSize * unit : underline);
    }
}

/// <summary>The outlines of single and double strikethrough (FR-LYT-292).</summary>
internal static class StrikeGeometry
{
    /// <summary>Adds the lines through a stretch of a line.</summary>
    internal static void Add(PathBuilder path, StrikeStyle style, float left, float right, float baseline, StrikeMetrics metrics)
    {
        if (style == StrikeStyle.None || !(right > left))
        {
            return;
        }

        float t = (float)metrics.ThicknessPt;
        float top = baseline - (float)metrics.PositionPt;
        if (style == StrikeStyle.Double)
        {
            // Two lines one thickness apart, around the place of the single line.
            UnderlineGeometry.Box(path, left, right, top - t, top);
            UnderlineGeometry.Box(path, left, right, top + t, top + (2 * t));
            return;
        }

        UnderlineGeometry.Box(path, left, right, top, top + t);
    }

    /// <summary>Adds the lines through a character that stands upright in a column; x runs down the page there and y to its left.</summary>
    internal static void AddAcross(PathBuilder path, StrikeStyle style, float from, float to, float baseline, StrikeMetrics metrics)
    {
        float t = (float)metrics.ThicknessPt;
        float top = baseline - (float)metrics.PositionPt;
        if (style == StrikeStyle.Double)
        {
            UnderlineGeometry.Box(path, top - t, top, from, to);
            UnderlineGeometry.Box(path, top + t, top + (2 * t), from, to);
            return;
        }

        UnderlineGeometry.Box(path, top, top + t, from, to);
    }
}
#pragma warning restore PSR003
