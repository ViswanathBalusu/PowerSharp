// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Text.Warp;

#pragma warning disable PSR003 // Lengths are float points, the unit of layout (spec 12 section 3.4).

/// <summary>
/// The envelope paths of the preset text warps (FR-LYT-280, T12.11.01). The definitions are the ECMA-376 attachment
/// <c>presetTextWarpDefinitions.xml</c> as tools/GeometryGen compiled it into the <c>PowerSharp</c> assembly; they are evaluated by
/// the guide engine of spec 09 (<see cref="GeometryEvaluator.EvaluateWarp"/>).
/// </summary>
internal static class WarpPresets
{
    private const double EmuPerPoint = 12_700;

    /// <summary>Evaluates the envelope of a warp for a text rectangle.</summary>
    /// <param name="token">The <c>ST_TextShapeType</c> token, such as <c>textArchUp</c>.</param>
    /// <param name="adjustments">The adjust values as names and guide formulas; a formula that cannot be read is ignored.</param>
    /// <param name="textRectangle">The size of the text rectangle in points, finite and not negative.</param>
    /// <param name="paths">The paths in points relative to the text rectangle, in definition order; empty for <c>textNoShape</c>.</param>
    /// <param name="diagnostics">Where the evaluation reports, or <see langword="null"/>.</param>
    /// <param name="limits">The limits, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel.</param>
    /// <returns><see langword="false"/> when the token is not a preset; the text is then laid out unwarped.</returns>
    internal static bool TryEvaluate(
        string token,
        IReadOnlyList<KeyValuePair<string, string>> adjustments,
        SizeF textRectangle,
        out IReadOnlyList<Path> paths,
        DiagnosticsReporter? diagnostics = null,
        ResourceLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(adjustments);
        if (!(float.IsFinite(textRectangle.Width) && textRectangle.Width >= 0 && float.IsFinite(textRectangle.Height) && textRectangle.Height >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(textRectangle), textRectangle, "The text rectangle must be finite and not negative.");
        }

        if (!PresetTextWarpTokens.TryParse(token, out PresetTextWarp warp))
        {
            paths = [];
            return false;
        }

        var declared = new List<GeometryGuide>(adjustments.Count);
        foreach (KeyValuePair<string, string> adjustment in adjustments)
        {
            if (GuideFormula.TryParse(adjustment.Value, out GuideFormula? formula))
            {
                declared.Add(new GeometryGuide(adjustment.Key, formula));
            }
        }

        EvaluatedTextWarp evaluated = GeometryEvaluator.EvaluateWarp(
            warp,
            declared,
            new Length((long)Math.Round(textRectangle.Width * EmuPerPoint)),
            new Length((long)Math.Round(textRectangle.Height * EmuPerPoint)),
            diagnostics,
            limits,
            cancellationToken);

        var result = new Path[evaluated.Paths.Count];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = ToPath(evaluated.Paths[i]);
        }

        paths = result;
        return true;
    }

    private static Path ToPath(EvaluatedPath path)
    {
        var builder = new PathBuilder();
        foreach (EvaluatedSegment segment in path.Segments)
        {
            Vector2 first = Point(segment.X1, segment.Y1);
            switch (segment.Kind)
            {
                case SegmentKind.MoveTo:
                    _ = builder.MoveTo(first);
                    break;
                case SegmentKind.LineTo:
                    _ = builder.LineTo(first);
                    break;
                case SegmentKind.QuadTo:
                    _ = builder.QuadTo(first, Point(segment.X2, segment.Y2));
                    break;
                case SegmentKind.CubicTo:
                    _ = builder.CubicTo(first, Point(segment.X2, segment.Y2), Point(segment.X3, segment.Y3));
                    break;
                default:
                    _ = builder.Close();
                    break;
            }
        }

        return builder.ToPath();
    }

    private static Vector2 Point(double x, double y)
    {
        return new Vector2((float)(x / EmuPerPoint), (float)(y / EmuPerPoint));
    }
}
