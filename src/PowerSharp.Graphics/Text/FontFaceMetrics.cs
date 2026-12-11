// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Graphics.Text;

/// <summary>
/// The line metrics of a font face for horizontal and vertical text, in em units (spec 03 section 4.6, FR-DLS-061). One em
/// is 1.0; multiply by the em size in points of a glyph run to get points.
/// </summary>
/// <remarks>
/// <para>
/// The horizontal metrics follow OpenType: <see cref="Ascender"/> is the distance from the baseline up to the top of the
/// line and is normally positive, <see cref="Descender"/> is the signed distance from the baseline to the bottom of the line
/// and is normally negative (it is below the baseline), and <see cref="LineGap"/> is the extra space between lines.
/// </para>
/// <para>
/// The vertical metrics describe a column of vertical text: the vertical origin of a glyph lies on the center line of the
/// column. <see cref="VerticalAscender"/> is the signed distance from the center line to the right edge of the column
/// (normally positive, 0.5 em for a full-width design), <see cref="VerticalDescender"/> the signed distance to the left edge
/// (normally negative), and <see cref="VerticalLineGap"/> the extra space between columns. A face without vertical metrics
/// uses the three-argument constructor, which synthesizes +0.5, -0.5 and 0.
/// </para>
/// <para>The constructors check only that every value is finite and that both gaps are not negative; the face reports what its font file says.</para>
/// </remarks>
public readonly record struct FontFaceMetrics
{
    /// <summary>Creates metrics with the vertical metrics of a plain full-width column: +0.5, -0.5 and no gap.</summary>
    /// <param name="ascender">The distance from the baseline up to the top of a line, in em units.</param>
    /// <param name="descender">The signed distance from the baseline to the bottom of a line, in em units; negative below the baseline.</param>
    /// <param name="lineGap">The extra space between lines, in em units; not negative.</param>
    /// <exception cref="ArgumentOutOfRangeException">A value is NaN or infinite, or <paramref name="lineGap"/> is negative.</exception>
    public FontFaceMetrics(float ascender, float descender, float lineGap)
        : this(ascender, descender, lineGap, 0.5f, -0.5f, 0f)
    {
    }

    /// <summary>Creates metrics.</summary>
    /// <param name="ascender">The distance from the baseline up to the top of a line, in em units.</param>
    /// <param name="descender">The signed distance from the baseline to the bottom of a line, in em units; negative below the baseline.</param>
    /// <param name="lineGap">The extra space between lines, in em units; not negative.</param>
    /// <param name="verticalAscender">The signed distance from the center line of a column to its right edge, in em units.</param>
    /// <param name="verticalDescender">The signed distance from the center line of a column to its left edge, in em units; negative left of the center line.</param>
    /// <param name="verticalLineGap">The extra space between columns, in em units; not negative.</param>
    /// <exception cref="ArgumentOutOfRangeException">A value is NaN or infinite, or a line gap is negative.</exception>
    public FontFaceMetrics(float ascender, float descender, float lineGap, float verticalAscender, float verticalDescender, float verticalLineGap)
    {
        RequireFinite(ascender, nameof(ascender));
        RequireFinite(descender, nameof(descender));
        RequireGap(lineGap, nameof(lineGap));
        RequireFinite(verticalAscender, nameof(verticalAscender));
        RequireFinite(verticalDescender, nameof(verticalDescender));
        RequireGap(verticalLineGap, nameof(verticalLineGap));
        Ascender = ascender;
        Descender = descender;
        LineGap = lineGap;
        VerticalAscender = verticalAscender;
        VerticalDescender = verticalDescender;
        VerticalLineGap = verticalLineGap;
    }

    /// <summary>Gets the distance from the baseline up to the top of a line of horizontal text, in em units.</summary>
    public float Ascender { get; }

    /// <summary>Gets the signed distance from the baseline to the bottom of a line of horizontal text, in em units; negative below the baseline.</summary>
    public float Descender { get; }

    /// <summary>Gets the extra space between lines of horizontal text, in em units.</summary>
    public float LineGap { get; }

    /// <summary>Gets the signed distance from the center line of a column of vertical text to its right edge, in em units.</summary>
    public float VerticalAscender { get; }

    /// <summary>Gets the signed distance from the center line of a column of vertical text to its left edge, in em units; negative left of the center line.</summary>
    public float VerticalDescender { get; }

    /// <summary>Gets the extra space between columns of vertical text, in em units.</summary>
    public float VerticalLineGap { get; }

    /// <summary>Formats the metrics with the invariant culture, for diagnostics.</summary>
    /// <returns>Text such as <c>H 0.8/-0.2/+0.1 V 0.5/-0.5/+0</c>.</returns>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"H {Ascender}/{Descender}/+{LineGap} V {VerticalAscender}/{VerticalDescender}/+{VerticalLineGap}");
    }

    private static void RequireFinite(float value, string paramName)
    {
        if (!float.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The value must be a finite number.");
        }
    }

    private static void RequireGap(float value, string paramName)
    {
        if (!float.IsFinite(value) || value < 0f)
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The line gap must be a finite number that is not negative.");
        }
    }
}
