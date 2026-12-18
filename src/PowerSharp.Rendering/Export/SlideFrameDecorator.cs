// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Export;

/// <summary>
/// Draws the frame around a slide page for the fixed-layout exporters (PDF, XPS, SVG) before backend rendering (spec 27 section 6.12,
/// FR-PDF-015, FR-PDF-016).
/// </summary>
/// <remarks>
/// <para>
/// The frame is the rectangle <c>[w/2, w/2, W - w, H - w]</c> for a page of size W by H and a frame of width w: a stroke centered on
/// that rectangle covers the outermost w points of the page and none of it falls outside. The stroke has flat caps and miter joins and
/// is drawn after all page content, inside a <see cref="ArtifactKind.Layout"/> artifact so that tagged PDF and accessibility output skip
/// it. A frame that is wider than half the page is not clamped: the rectangle then has its corners in the opposite order and the stroke
/// covers what the formula says.
/// </para>
/// <para>
/// The input list is immutable and is not changed. The result has the page size, background and description of the input and holds the
/// whole input as one sub-list that its first command draws (FR-DLS-102), so the elements, tags and links of the input are inside that
/// sub-list and not in the page-level <see cref="DisplayList.Elements"/> of the result.
/// </para>
/// </remarks>
public static class SlideFrameDecorator
{
    /// <summary>Returns a copy of a page with a frame drawn after its content, using the default limits.</summary>
    /// <param name="page">The page, usually a slide page; it is not changed.</param>
    /// <param name="style">The color and width of the frame.</param>
    /// <returns>A new display list with the content of <paramref name="page"/> as a sub-list, followed by the frame in a <see cref="ArtifactKind.Layout"/> artifact.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The page does not fit the default size limits of the display list builder.</exception>
    public static DisplayList AddFrame(DisplayList page, SlideFrameStyle style)
    {
        return AddFrame(page, style, diagnostics: null, limits: null);
    }

    /// <summary>Returns a copy of a page with a frame drawn after its content, under the limits of an export operation.</summary>
    /// <param name="page">The page, usually a slide page; it is not changed.</param>
    /// <param name="style">The color and width of the frame.</param>
    /// <param name="diagnostics">The reporter of the builder that records the copy, or <see langword="null"/> for none.</param>
    /// <param name="limits">The resource limits of the builder that records the copy, or <see langword="null"/> for <see cref="ResourceLimits.Server"/>.</param>
    /// <returns>A new display list with the content of <paramref name="page"/> as a sub-list, followed by the frame in a <see cref="ArtifactKind.Layout"/> artifact.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The copy exceeds a size limit of the builder.</exception>
    public static DisplayList AddFrame(DisplayList page, SlideFrameStyle style, DiagnosticsReporter? diagnostics, ResourceLimits? limits)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(style);

        var builder = new DisplayListBuilder(page.PageSize, page.Info, page.Background, diagnostics, limits);
        builder.DrawList(builder.ImportSubList(page));

        float width = style.WidthPoints;
        float inset = width / 2f;
        float right = page.PageSize.Width - inset;
        float bottom = page.PageSize.Height - inset;
        var path = new PathBuilder()
            .MoveTo(new Vector2(inset, inset))
            .LineTo(new Vector2(right, inset))
            .LineTo(new Vector2(right, bottom))
            .LineTo(new Vector2(inset, bottom))
            .Close()
            .ToPath();

        PathId frame = builder.AddPath(path);
        StrokeId stroke = builder.AddStroke(new StrokeStyle(width, StrokeCap.Flat, StrokeJoin.Miter));
        PaintId paint = builder.AddPaint(new SolidPaint(style.Color));
        using (builder.Artifact(ArtifactKind.Layout))
        {
            builder.StrokePath(frame, stroke, paint);
        }

        return builder.Build();
    }
}
