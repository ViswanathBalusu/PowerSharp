// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Text;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Text;

namespace PowerSharp.Export.Svg.Text;

/// <summary>
/// Writes the characters of a run that is drawn as outlines or as a picture as invisible text over it (FR-SVG-048, FR-SVG-068), so that the text can be
/// selected, searched and read aloud. The text uses the fonts of the viewer, stretched to the width of the run.
/// </summary>
internal static class SvgOverlayText
{
    /// <summary>Writes the text of a run.</summary>
    /// <param name="body">The buffer.</param>
    /// <param name="run">The run.</param>
    /// <param name="profile">The SVG profile.</param>
    /// <param name="language">The language of the run when it differs from that of the document, otherwise <see langword="null"/>.</param>
    /// <param name="transform">The matrix from the space of the run to the space of the buffer, or <see langword="null"/> when they are the same.</param>
    public static void Write(SvgPageBuffer body, GlyphRun run, SvgProfile profile, string? language, Matrix3x2? transform = null)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(run);
        var text = new StringBuilder(run.SourceText.Length);
        foreach (char c in run.SourceText)
        {
            _ = text.Append(SvgTextSegmenter.Clean(c));
        }

        double length = 0d;
        foreach (float advance in run.Positions.Advances)
        {
            length += advance;
        }

        string characters = text.ToString();
        if (string.IsNullOrWhiteSpace(characters) || SvgNumberFormat.Format(length, body.CoordinateDecimals).TrimStart('-') == "0" || !(length > 0d))
        {
            return;
        }

        // A vertical run reads downward: the line of the text is turned a quarter to the right about the origin, and its middle lies on the axis of the run.
        bool vertical = run.Orientation == GlyphOrientation.Vertical;
        Matrix3x2 matrix = vertical ? new Matrix3x2(0f, 1f, -1f, 0f, run.Origin.X, run.Origin.Y) : Matrix3x2.Identity;
        if (transform is { } outer)
        {
            matrix *= outer;
        }

        _ = body.StartElement("text");
        if (!matrix.IsIdentity)
        {
            _ = body.AttributeMatrix("transform", matrix.M11, matrix.M12, matrix.M21, matrix.M22, matrix.M31, matrix.M32);
        }

        _ = body.Attribute("x", vertical ? 0d : run.Origin.X)
            .Attribute("y", vertical ? run.EmSize * 0.35d : run.Origin.Y)
            .Attribute("font-family", "sans-serif")
            .Attribute("font-size", run.EmSize)
            .Attribute(SvgPaintWriter.FillOpacityAttribute, "0")
            .Attribute("textLength", length)
            .Attribute("lengthAdjust", "spacingAndGlyphs");
        SvgTextWriter.WriteSpaceAndLanguage(body, profile, style: null, language);
        _ = body.Text(characters).EndElement();
    }
}
