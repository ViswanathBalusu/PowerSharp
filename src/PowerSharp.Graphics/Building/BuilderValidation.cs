// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Graphics.Building;

/// <summary>
/// The argument checks of <see cref="DisplayListBuilder"/> (spec 03 section 10, FR-DLS-010, FR-DLS-013): finite numbers, an
/// opacity in [0, 1], and resource IDs that the builder issued.
/// </summary>
/// <remarks>
/// <para>
/// Every check throws <see cref="ArgumentOutOfRangeException"/> (an <see cref="ArgumentException"/>) whose
/// <see cref="ArgumentException.ParamName"/> is the parameter of the builder method, and whose message starts with the field that
/// is wrong, for example <c>transform.M31</c> or <c>parameters.ClipPathId</c>. A check runs before the builder records anything,
/// so a rejected call leaves the builder unchanged.
/// </para>
/// <para>
/// The values that are validated when they are created (<see cref="Paths.StrokeStyle"/>, the paints, <see cref="Layers.LayerParams"/>,
/// <see cref="Layers.SoftMask"/> and the effects) cannot reach the builder in an invalid state: a negative stroke width, an odd or
/// non-positive dash array, an opacity outside [0, 1], a NaN color and an empty gradient stop list are rejected by their
/// constructors with the field in the message. The builder checks what those types cannot know: the numbers that are passed
/// directly, the IDs they hold and the resources that the IDs refer to.
/// </para>
/// </remarks>
internal static class BuilderValidation
{
    /// <summary>Requires every entry of a matrix to be finite.</summary>
    /// <param name="matrix">The matrix.</param>
    /// <param name="paramName">The parameter that holds the matrix; the message names the entry as <c>paramName.M31</c>.</param>
    /// <exception cref="ArgumentOutOfRangeException">An entry is NaN or infinite.</exception>
    internal static void RequireFinite(Matrix3x2 matrix, string paramName)
    {
        RequireFiniteEntry(matrix.M11, paramName, "M11");
        RequireFiniteEntry(matrix.M12, paramName, "M12");
        RequireFiniteEntry(matrix.M21, paramName, "M21");
        RequireFiniteEntry(matrix.M22, paramName, "M22");
        RequireFiniteEntry(matrix.M31, paramName, "M31");
        RequireFiniteEntry(matrix.M32, paramName, "M32");
    }

    /// <summary>Requires the product of a new matrix and the current transform to be finite.</summary>
    /// <param name="composed">The product.</param>
    /// <param name="paramName">The parameter that holds the new matrix.</param>
    /// <exception cref="ArgumentOutOfRangeException">The product has a NaN or infinite entry, because the numbers are too large.</exception>
    internal static void RequireComposed(Matrix3x2 composed, string paramName)
    {
        bool finite = float.IsFinite(composed.M11) && float.IsFinite(composed.M12) && float.IsFinite(composed.M21)
            && float.IsFinite(composed.M22) && float.IsFinite(composed.M31) && float.IsFinite(composed.M32);
        if (!finite)
        {
            throw new ArgumentOutOfRangeException(paramName, "The product of the matrix and the current transform has a NaN or infinite entry.");
        }
    }

    /// <summary>Requires a rectangle with finite fields and a size that is not negative.</summary>
    /// <param name="rectangle">The rectangle.</param>
    /// <param name="paramName">The parameter that holds the rectangle; the message names the field as <c>paramName.Width</c>.</param>
    /// <exception cref="ArgumentOutOfRangeException">A field is NaN or infinite, or the width or height is negative.</exception>
    internal static void RequireRectangle(RectangleF rectangle, string paramName)
    {
        RequireFiniteEntry(rectangle.X, paramName, "X");
        RequireFiniteEntry(rectangle.Y, paramName, "Y");
        RequireFiniteEntry(rectangle.Width, paramName, "Width");
        RequireFiniteEntry(rectangle.Height, paramName, "Height");
        if (rectangle.Width < 0f)
        {
            throw new ArgumentOutOfRangeException(paramName, rectangle.Width, Message(paramName, "Width", "must not be negative"));
        }

        if (rectangle.Height < 0f)
        {
            throw new ArgumentOutOfRangeException(paramName, rectangle.Height, Message(paramName, "Height", "must not be negative"));
        }
    }

    /// <summary>Requires an opacity that is a number in [0, 1].</summary>
    /// <param name="opacity">The opacity.</param>
    /// <param name="paramName">The parameter that holds the opacity.</param>
    /// <exception cref="ArgumentOutOfRangeException">The opacity is NaN or outside [0, 1].</exception>
    internal static void RequireOpacity(float opacity, string paramName)
    {
        if (!(opacity >= 0f && opacity <= 1f))
        {
            throw new ArgumentOutOfRangeException(paramName, opacity, Message(paramName, null, "must be a number in [0, 1]"));
        }
    }

    internal static void RequirePath(BuilderResources resources, PathId id, string paramName, string? field = null)
    {
        RequireIssued(id.Index, resources.PathCount, "path", "AddPath", paramName, field);
    }

    internal static void RequirePaint(BuilderResources resources, PaintId id, string paramName, string? field = null)
    {
        RequireIssued(id.Index, resources.PaintCount, "paint", "AddPaint", paramName, field);
    }

    internal static void RequireStroke(BuilderResources resources, StrokeId id, string paramName, string? field = null)
    {
        RequireIssued(id.Index, resources.StrokeCount, "stroke style", "AddStroke", paramName, field);
    }

    internal static void RequireImage(BuilderResources resources, ImageId id, string paramName, string? field = null)
    {
        RequireIssued(id.Index, resources.ImageCount, "image", "AddImage", paramName, field);
    }

    internal static void RequireGlyphRun(BuilderResources resources, GlyphRunId id, string paramName, string? field = null)
    {
        RequireIssued(id.Index, resources.GlyphRunCount, "glyph run", "AddGlyphRun", paramName, field);
    }

    internal static void RequireLink(BuilderResources resources, LinkId id, string paramName, string? field = null)
    {
        RequireIssued(id.Index, resources.LinkCount, "link target", "AddLink", paramName, field);
    }

    internal static void RequireTag(BuilderResources resources, TagId id, string paramName, string? field = null)
    {
        RequireIssued(id.Index, resources.TagCount, "structure tag", "AddTag", paramName, field);
    }

    /// <summary>
    /// Requires a sub-list that was finished by <see cref="DisplayListBuilder.EndSubList"/> and that may be referred to without
    /// exceeding the nesting limit.
    /// </summary>
    /// <returns>The nesting depth of the sub-list, which the referring builder adds to its own depth.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The ID was not issued: no such sub-list was finished (a sub-list that is still being recorded has no ID yet).</exception>
    /// <exception cref="ResourceLimitExceededException">The sub-list is nested deeper than the limit (FR-DLS-015, FR-DLS-017).</exception>
    internal static int RequireSubList(BuilderResources resources, SubListId id, string paramName, string? field = null)
    {
        RequireIssued(id.Index, resources.SubListCount, "sub-list", "EndSubList", paramName, field, "a sub-list that is still being recorded cannot be drawn");
        int depth = resources.DepthOf(id);
        if (depth > resources.MaxSubListDepth)
        {
            throw new ResourceLimitExceededException(new LimitId("MaxSubListDepth"), resources.MaxSubListDepth, depth);
        }

        return depth;
    }

    /// <summary>
    /// Tells whether a command may draw with a paint under the current transform, and reports <c>PS0304</c> when it may not
    /// (FR-DLS-037).
    /// </summary>
    /// <param name="reporter">The reporter of the builder, or <see langword="null"/> when the builder has none; the answer does not depend on it.</param>
    /// <param name="page">The page that the builder records; its index is the page index of the diagnostic.</param>
    /// <param name="paint">The paint of the command.</param>
    /// <param name="currentTransform">The transform that is current where the command is recorded.</param>
    /// <param name="command">The command that wants to draw, named in the diagnostic.</param>
    /// <returns>
    /// <see langword="true"/> when the paint space (<see cref="PaintSpace"/>) can be inverted; <see langword="false"/> when the builder
    /// must drop the command, after the diagnostic was reported.
    /// </returns>
    /// <exception cref="DiagnosticAbortedException">The diagnostic aborted the operation (<c>abortAt</c> or a sink that answers abort).</exception>
    internal static bool RequireInvertiblePaintSpace(DiagnosticsReporter? reporter, PageInfo page, Paint paint, Matrix3x2 currentTransform, string command)
    {
        if (PaintSpace.TryCompute(paint, currentTransform, out _))
        {
            return true;
        }

        if (reporter is not null)
        {
            DiagnosticDescriptor descriptor = Graphics.Diagnostics.DiagnosticDescriptors.NonInvertiblePaintTransform;
            if (reporter.IsEnabled(descriptor))
            {
                string kind = paint.Kind.ToString();
                string pageIndex = MessageText.Invariant(page.Index);
                reporter.Report(
                    descriptor,
                    new DiagnosticLocation(PageIndex: page.Index),
                    [
                        new KeyValuePair<string, string>("paintKind", kind),
                        new KeyValuePair<string, string>("command", command),
                        new KeyValuePair<string, string>("pageIndex", pageIndex),
                    ],
                    deduplicationKey: string.Concat(pageIndex, "|", kind, "|", command),
                    elementRef: page.SourceElementRef);
            }

            reporter.ThrowIfAborted();
        }

        return false;
    }

    private static void RequireFiniteEntry(float value, string paramName, string entry)
    {
        if (!float.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(paramName, value, Message(paramName, entry, "must be a finite number"));
        }
    }

    private static void RequireIssued(int index, int count, string kind, string issuer, string paramName, string? field, string? hint = null)
    {
        if ((uint)index >= (uint)count)
        {
            string text = string.Create(
                CultureInfo.InvariantCulture,
                $"{field ?? paramName}: {kind} {index} was not issued by this builder, which has {count} {kind}s; get the ID from {issuer}.");
            if (hint is not null)
            {
                text += " " + char.ToUpperInvariant(hint[0]) + hint[1..] + ".";
            }

            throw new ArgumentOutOfRangeException(paramName, index, text);
        }
    }

    private static string Message(string paramName, string? field, string requirement)
    {
        return field is null ? paramName + " " + requirement + "." : paramName + "." + field + " " + requirement + ".";
    }
}
