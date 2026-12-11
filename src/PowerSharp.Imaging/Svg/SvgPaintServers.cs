// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// What the paint servers of one interpretation need from the interpreter that asks for them (spec 14 section 6.9.7): the document and
/// its cascade, the reporter and limits, and a way to render the content of a <c>pattern</c> into a sub-list.
/// </summary>
internal interface ISvgPaintServerHost
{
    /// <summary>Gets the document whose <c>href</c> and <c>url(#id)</c> references are resolved.</summary>
    SvgDocument Document { get; }

    /// <summary>Gets the cascade, which computes the style of a <c>stop</c> and of the elements that a pattern contains.</summary>
    Cascade Cascade { get; }

    /// <summary>Gets the reporter that receives PS1410, PS1411 and PS1416.</summary>
    DiagnosticsReporter Reporter { get; }

    /// <summary>Gets the limits of the interpretation (<c>MaxSvgDepth</c> bounds <c>href</c> chains and the nesting of patterns).</summary>
    SvgLimits Limits { get; }

    /// <summary>Renders the child elements of an element into a builder, as if they were the content of the root: they inherit from the container, and their transforms start at the identity.</summary>
    /// <param name="builder">The builder, usually of a sub-list, whose current transform is the space of the content.</param>
    /// <param name="container">The element whose children are rendered, for example a <c>pattern</c>.</param>
    /// <param name="viewportWidth">The width that percentages in the content refer to.</param>
    /// <param name="viewportHeight">The height that percentages in the content refer to.</param>
    void RenderContent(DisplayListBuilder builder, SvgElement container, double viewportWidth, double viewportHeight);
}

/// <summary>
/// The paint servers of SVG (spec 14 section 6.9.7, FR-IMG-511, FR-IMG-512, RR-IMG-011): <c>linearGradient</c> and <c>radialGradient</c>
/// become gradient paints (<see cref="SvgGradients"/>), <c>pattern</c> becomes a pattern paint with a tile sub-list
/// (<see cref="SvgPatterns"/>).
/// </summary>
/// <remarks>
/// A server that is in error or paints nothing (no stops, <c>objectBoundingBox</c> units on a shape without width or height, a
/// transform that cannot be inverted, a reference cycle) is handled and gives no paint, so that the fallback of the <c>url(…)</c> does not
/// apply; only a request without a host is declined. An instance belongs to one interpretation, is shared by the render trees that
/// render the content of its patterns, and is not safe for concurrent use.
/// </remarks>
internal sealed class SvgPaintServers : ISvgPaintServerSource
{
    private static readonly DiagnosticLocation s_location = new(PartName: nameof(ImageFormat.Svg));

    private readonly SvgPatterns _patterns = new();

    /// <inheritdoc/>
    public bool TryCreatePaint(in SvgPaintServerRequest request, out Paint? paint)
    {
        paint = null;
        if (request.Host is not { } host)
        {
            return false;
        }

        switch (request.Server.Name)
        {
            case "linearGradient" or "radialGradient":
                return SvgGradients.TryCreate(in request, host, out paint);
            case "pattern":
                return _patterns.TryCreate(in request, host, out paint);
            default:
                return false;
        }
    }

    /// <summary>Reports PS1410 once for a feature or value that is ignored.</summary>
    /// <param name="reporter">The reporter.</param>
    /// <param name="key">The deduplication key.</param>
    internal static void ReportIgnored(DiagnosticsReporter reporter, string key)
    {
        if (reporter.IsEnabled(DiagnosticDescriptors.SvgFeatureIgnored))
        {
            reporter.Report(DiagnosticDescriptors.SvgFeatureIgnored, s_location, deduplicationKey: key);
        }
    }

    /// <summary>Reports PS1411 once for a reference cycle.</summary>
    /// <param name="reporter">The reporter.</param>
    /// <param name="key">The deduplication key.</param>
    internal static void ReportCycle(DiagnosticsReporter reporter, string key)
    {
        if (reporter.IsEnabled(DiagnosticDescriptors.SvgReferenceCycle))
        {
            reporter.Report(DiagnosticDescriptors.SvgReferenceCycle, s_location, deduplicationKey: key);
        }
    }

    /// <summary>Gets the location of the diagnostics of the SVG interpretation.</summary>
    internal static DiagnosticLocation Location => s_location;

    /// <summary>
    /// Reads a length of a paint server attribute (spec 14 section 6.9.7): with <c>userSpaceOnUse</c> units a length in user units, a
    /// percentage referring to the viewport; with <c>objectBoundingBox</c> units a fraction of the bounding box, where a percentage is its
    /// hundredth part and a length with a unit is its value in user units.
    /// </summary>
    /// <param name="text">The attribute value, or <see langword="null"/> when there is none.</param>
    /// <param name="fallback">The value when the attribute is missing or not a length.</param>
    /// <param name="axis">The direction that a percentage of user space refers to.</param>
    /// <param name="boundingBoxUnits">Whether the units are <c>objectBoundingBox</c>.</param>
    /// <param name="context">The length context.</param>
    /// <returns>The value.</returns>
    internal static double ReadLength(string? text, SvgLength fallback, SvgLengthAxis axis, bool boundingBoxUnits, in SvgLengthContext context)
    {
        SvgLength length = text is not null && SvgLength.TryParse(text, out SvgLength parsed) ? parsed : fallback;
        if (boundingBoxUnits && length.Unit == SvgLengthUnit.Percent)
        {
            return length.Value / 100.0;
        }

        return context.Resolve(length, axis);
    }

    /// <summary>Tells whether a transform has an inverse that is finite, so that it does not collapse the paint.</summary>
    /// <param name="matrix">The matrix.</param>
    /// <returns><see langword="true"/> when the matrix is finite and its determinant is neither zero nor too small to invert in single precision.</returns>
    internal static bool IsInvertible(in System.Numerics.Matrix3x2 matrix)
    {
        if (!float.IsFinite(matrix.M11) || !float.IsFinite(matrix.M12) || !float.IsFinite(matrix.M21)
            || !float.IsFinite(matrix.M22) || !float.IsFinite(matrix.M31) || !float.IsFinite(matrix.M32))
        {
            return false;
        }

        double determinant = ((double)matrix.M11 * matrix.M22) - ((double)matrix.M12 * matrix.M21);
        return determinant != 0.0 && double.IsFinite(determinant) && float.IsFinite((float)(1.0 / determinant));
    }
}
