// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Rendering.Raster.Strokes;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Execution;

/// <summary>
/// The preconditions of the drawing handlers (spec 25 section 11, FR-RAS-381, FR-RAS-382): finite geometry, resources of the right kind,
/// device bounds that are not empty and sizes that fit. A guard that fails reports the matching <c>PS25xx</c> diagnostic (or draws nothing
/// silently when there is simply nothing to draw) and tells the executor to skip the command, so that a display list that the builder
/// accepted never makes the rasterizer throw.
/// </summary>
/// <remarks>
/// <para>
/// The executor calls the guard of a command before it calls the handler. The guards read the state and the resources of the context's
/// page; they allocate nothing and have no state. They rely on <see cref="DisplayListValidator"/> for the structure of the list and
/// check again only what the validator cannot: numbers that became non-finite while the transform was composed at run time, the clip,
/// and the pixels a command can reach.
/// </para>
/// <para>
/// The numbers of a display list are <see cref="float"/>, but a product of two finite floats can leave the range of a float, and a
/// page-space coordinate of 1e38 is far beyond any surface. Device bounds are therefore computed in <see cref="double"/>, intersected
/// with the device bounds of the clip while they are still <see cref="double"/>, and only then rounded outward to whole pixels with
/// checked conversions, so that a pixel box always lies inside the target surface and size and offset arithmetic cannot overflow
/// (FR-RAS-382). A handler that does its own size arithmetic uses <see langword="checked"/> contexts; the executor turns an
/// <see cref="OverflowException"/> that still escapes a handler into <c>PS2502</c> and skips that one command
/// (<see cref="ReportOverflow"/>), so that the render goes on. No other exception is caught.
/// </para>
/// </remarks>
internal static class HandlerGuards
{
    // Pads for strokes are capped so that the double arithmetic stays far from the range of a double; a surface never has a side this long.
    private const double MaxPad = 1e9;

    /// <summary>A rectangle of whole device pixels, inside the clip and the target surface: <c>[Left, Right) × [Top, Bottom)</c>.</summary>
    /// <param name="Left">The first column.</param>
    /// <param name="Top">The first row.</param>
    /// <param name="Right">The column after the last.</param>
    /// <param name="Bottom">The row after the last.</param>
    internal readonly record struct PixelBox(int Left, int Top, int Right, int Bottom)
    {
        /// <summary>Gets the width in pixels; at least 1 for a box that a guard returned.</summary>
        internal int Width => checked(Right - Left);

        /// <summary>Gets the height in pixels; at least 1 for a box that a guard returned.</summary>
        internal int Height => checked(Bottom - Top);

        /// <summary>Gets the number of pixels, computed in 64 bits.</summary>
        internal long Area => checked((long)Width * Height);
    }

    // ------------------------------------------------------------------ fills, strokes, images and glyph runs

    /// <summary>Tells whether a <c>FillPath</c> may draw, reporting <c>PS2503</c> when its geometry is not finite.</summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="command">The command.</param>
    /// <returns><see langword="true"/> when the handler should run.</returns>
    internal static bool CanFill(RenderContext context, FillPathView command)
    {
        return TryGetFillBox(context, command, out _);
    }

    /// <summary>Tells whether a <c>StrokePath</c> may draw, reporting <c>PS2503</c> when its geometry is not finite.</summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="command">The command.</param>
    /// <returns><see langword="true"/> when the handler should run.</returns>
    internal static bool CanStroke(RenderContext context, StrokePathView command)
    {
        return TryGetStrokeBox(context, command, out _);
    }

    /// <summary>Tells whether a <c>DrawImage</c> may draw, reporting <c>PS2503</c> when its geometry, source rectangle or opacity is not finite.</summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="command">The command.</param>
    /// <returns><see langword="true"/> when the handler should run.</returns>
    internal static bool CanDrawImage(RenderContext context, DrawImageView command)
    {
        return TryGetImageBox(context, command, out _);
    }

    /// <summary>Tells whether a <c>DrawGlyphRun</c> may draw: its resources exist and the transform and the clip allow any pixel.</summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="command">The command.</param>
    /// <returns><see langword="true"/> when the handler should run.</returns>
    internal static bool CanDrawGlyphRun(RenderContext context, DrawGlyphRunView command)
    {
        DisplayList? page = context.Page;
        if (page is null || !page.Resources.GlyphRuns.TryGet(command.GlyphRun, out _))
        {
            return false;
        }

        if (!HasPaint(page, command.FillPaint) || !HasPaint(page, command.StrokePaint) || !HasStroke(page, command.Stroke))
        {
            return false;
        }

        return CanReachPixels(context, Opcode.DrawGlyphRun);
    }

    /// <summary>
    /// Tells whether a fill can change a pixel and gives the whole pixels it can reach: the device bounds of the path, intersected with
    /// the clip. Reports <c>PS2503</c> when the transform or the bounds are not finite. A path without area, an empty clip and a path
    /// outside the clip are not problems: nothing is drawn, silently.
    /// </summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="command">The command.</param>
    /// <param name="box">The pixels the fill can reach, when the result is <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the fill should be drawn.</returns>
    internal static bool TryGetFillBox(RenderContext context, FillPathView command, out PixelBox box)
    {
        box = default;
        DisplayList? page = context.Page;
        if (page is null || !page.Resources.Paths.TryGet(command.Path, out Path? path) || !page.Resources.Paints.TryGet(command.Paint, out _))
        {
            return false;
        }

        if (path.IsEmpty || !CanReachPixels(context, Opcode.FillPath))
        {
            return false;
        }

        return TryGetBox(context, Opcode.FillPath, path.Bounds, context.State.Transform, 0.0, out box);
    }

    /// <summary>
    /// Tells whether a stroke can change a pixel and gives the whole pixels it can reach: the device bounds of the path, widened by half
    /// the stroke width times the largest of the miter limit and 1.5 (the reach of a join, a square cap or the antialiased edge, plus one
    /// pixel), intersected with the clip. The width of a hairline is one device pixel, and that of a stroke thinner than one device pixel
    /// the user-space width of one pixel. See <see cref="TryGetFillBox"/> for the diagnostics.
    /// </summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="command">The command.</param>
    /// <param name="box">The pixels the stroke can reach, when the result is <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the stroke should be drawn.</returns>
    internal static bool TryGetStrokeBox(RenderContext context, StrokePathView command, out PixelBox box)
    {
        box = default;
        DisplayList? page = context.Page;
        if (page is null
            || !page.Resources.Paths.TryGet(command.Path, out Path? path)
            || !page.Resources.Strokes.TryGet(command.Stroke, out StrokeStyle? stroke)
            || !page.Resources.Paints.TryGet(command.Paint, out _))
        {
            return false;
        }

        if (path.IsEmpty || !CanReachPixels(context, Opcode.StrokePath))
        {
            return false;
        }

        Matrix3x2 transform = context.State.Transform;
        double pad = Math.Min(StrokeReach(stroke, transform) + 1.0, MaxPad);
        return TryGetBox(context, Opcode.StrokePath, path.Bounds, transform, double.IsNaN(pad) ? MaxPad : pad, out box);
    }

    // How far, in device pixels, the outline of a stroke reaches from its centreline: half its width times the larger of the miter limit
    // and 1.5, scaled by the largest stretch of the transform. A hairline is a band one device pixel wide built in device space
    // (T25.02.02); a stroke thinner than one device pixel is outlined with the user-space width of one pixel (T25.02.03).
    private static double StrokeReach(StrokeStyle stroke, Matrix3x2 transform)
    {
        double factor = Math.Max(stroke.MiterLimit, 1.5f);
        if (stroke.IsHairline)
        {
            return 0.5 * Hairline.DeviceWidth * factor;
        }

        float width = ThinStrokePolicy.IsThin(stroke.Width, transform, out float thinWidth, out _) ? thinWidth : stroke.Width;
        return 0.5 * width * factor * LargestStretch(transform);
    }

    /// <summary>
    /// Tells whether an image can change a pixel and gives the whole pixels it can reach: the unit square under the command's matrix and
    /// the current transform, intersected with the clip. Reports <c>PS2503</c> when the matrix, the source rectangle or the opacity is
    /// not finite. A fully transparent image draws nothing, silently.
    /// </summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="command">The command.</param>
    /// <param name="box">The pixels the image can reach, when the result is <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the image should be drawn.</returns>
    internal static bool TryGetImageBox(RenderContext context, DrawImageView command, out PixelBox box)
    {
        box = default;
        DisplayList? page = context.Page;
        if (page is null || !page.Resources.Images.TryGet(command.Image, out _))
        {
            return false;
        }

        if (!CanReachPixels(context, Opcode.DrawImage))
        {
            return false;
        }

        if (!(command.Opacity >= 0f && command.Opacity <= 1f))
        {
            ReportNonFinite(context, Opcode.DrawImage, "opacity");
            return false;
        }

        if (!command.SourceRect.IsFinite)
        {
            ReportNonFinite(context, Opcode.DrawImage, "source rectangle");
            return false;
        }

        Matrix3x2 composed = PaintSpace.Compose(command.Transform, context.State.Transform);
        if (command.Opacity == 0f)
        {
            return false;
        }

        return TryGetBox(context, Opcode.DrawImage, new RectangleF(0f, 0f, 1f, 1f), composed, 0.0, out box);
    }

    /// <summary>
    /// Gives the whole pixels that a rectangle in the current space can reach: its device bounds under a transform, widened by a pad in
    /// device pixels, intersected with the clip and rounded outward (the floor of the minimum, the ceiling of the maximum). Reports
    /// <c>PS2503</c> when the transform or the bounds are not finite.
    /// </summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="opcode">The command that draws, named in the diagnostic.</param>
    /// <param name="bounds">The rectangle in the space of the command.</param>
    /// <param name="transform">The matrix from that space to device space.</param>
    /// <param name="pad">The pixels to widen the device bounds by on every side, at least 0.</param>
    /// <param name="box">The pixels, when the result is <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the box has at least one pixel.</returns>
    internal static bool TryGetBox(RenderContext context, Opcode opcode, RectangleF bounds, Matrix3x2 transform, double pad, out PixelBox box)
    {
        box = default;
        if (!IsFinite(transform))
        {
            ReportNonFinite(context, opcode, "transform");
            return false;
        }

        if (!bounds.IsFinite)
        {
            ReportNonFinite(context, opcode, "bounds");
            return false;
        }

        // Double precision from here on: a float rectangle that is far outside the range of a float would be infinite, but a double
        // is not, and it is cut down by the clip before it becomes an int.
        (double minX, double minY, double maxX, double maxY) = TransformedEdges(bounds, transform);
        if (!double.IsFinite(minX) || !double.IsFinite(minY) || !double.IsFinite(maxX) || !double.IsFinite(maxY))
        {
            ReportNonFinite(context, opcode, "device bounds");
            return false;
        }

        // The clip bounds are float rectangles inside the page surface, but the sum of an origin and a size can round to a little more than
        // the surface; the surface itself is the last word.
        RectangleF clip = context.State.ClipBounds;
        Surface page = context.State.Target;
        double left = Math.Max(Math.Max(minX - pad, clip.X), 0.0);
        double top = Math.Max(Math.Max(minY - pad, clip.Y), 0.0);
        double right = Math.Min(Math.Min(maxX + pad, (double)clip.X + clip.Width), page.Width);
        double bottom = Math.Min(Math.Min(maxY + pad, (double)clip.Y + clip.Height), page.Height);
        if (!(right > left) || !(bottom > top))
        {
            return false;
        }

        // The clip lies inside the surface, so these are small numbers; the conversions are checked all the same (FR-RAS-382).
        int pixelLeft = checked((int)Math.Floor(left));
        int pixelTop = checked((int)Math.Floor(top));
        int pixelRight = checked((int)Math.Ceiling(right));
        int pixelBottom = checked((int)Math.Ceiling(bottom));
        if (pixelRight <= pixelLeft || pixelBottom <= pixelTop)
        {
            return false;
        }

        box = new PixelBox(pixelLeft, pixelTop, pixelRight, pixelBottom);
        return true;
    }

    // ------------------------------------------------------------------ clips

    /// <summary>
    /// Gives the device bounds of a clip path for <see cref="RasterState.PushClip"/>, or reports <c>PS2503</c> and returns an empty
    /// rectangle when they are not finite: a clip whose shape cannot be placed on the surface excludes everything, like the commands that
    /// would draw inside it.
    /// </summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="path">The clip path.</param>
    /// <param name="opcode">The clip command that is reported when the bounds are not finite: <c>PushClip</c> or <c>PushClipGlyphs</c>.</param>
    /// <returns>The device bounds of the clip shape; an empty rectangle when they are not finite.</returns>
    internal static RectangleF ClipDeviceBounds(RenderContext context, Path path, Opcode opcode = Opcode.PushClip)
    {
        Matrix3x2 transform = context.State.Transform;
        if (!IsFinite(transform))
        {
            ReportNonFinite(context, opcode, "transform");
            return default;
        }

        RectangleF bounds = Affine.TransformBounds(path.Bounds, transform);
        if (!bounds.IsFinite)
        {
            ReportNonFinite(context, opcode, "device bounds");
            return default;
        }

        return bounds;
    }

    // ------------------------------------------------------------------ diagnostics

    /// <summary>Reports <c>PS2503</c> for a command that is skipped because a number in its geometry is NaN or infinite.</summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="opcode">The command that is skipped.</param>
    /// <param name="what">What is not finite, for example <c>transform</c> or <c>device bounds</c>.</param>
    internal static void ReportNonFinite(RenderContext context, Opcode opcode, string what)
    {
        Report(context, DiagnosticDescriptors.NonFiniteGeometrySkipped, opcode, what, "command skipped");
    }

    /// <summary>
    /// Reports <c>PS2502</c> for a command that is skipped because the size or offset arithmetic of its handler left the range of its
    /// integer type (FR-RAS-382). Spec 25 has no code of its own for this; the limit that was reached is the range of the arithmetic.
    /// </summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="opcode">The command whose handler overflowed.</param>
    /// <param name="exception">The overflow; its type is not shown, so that no culture-dependent text reaches the diagnostic.</param>
    internal static void ReportOverflow(RenderContext context, Opcode opcode, OverflowException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        Report(
            context, DiagnosticDescriptors.RasterLayerLimitReached, opcode, "arithmetic overflow", "command skipped",
            new("limit", "IntegerRange"), new("configured", "the integer type"), new("observed", "overflow"));
    }

    private static void Report(RenderContext context, DiagnosticDescriptor descriptor, Opcode opcode, string reason, string action, params ReadOnlySpan<KeyValuePair<string, string>> facts)
    {
        DiagnosticsReporter reporter = context.Diagnostics;
        if (!reporter.IsEnabled(descriptor))
        {
            return;
        }

        int pageIndex = context.Page?.Info.Index ?? -1;
        string opcodeText = opcode.ToString();
        reporter.Report(
            descriptor,
            context.Location,
            [
                new KeyValuePair<string, string>("opcode", opcodeText),
                new KeyValuePair<string, string>("reason", reason),
                new KeyValuePair<string, string>("command", MessageText.Invariant(context.CommandIndex)),
                new KeyValuePair<string, string>("action", action),
                .. facts,
            ],
            deduplicationKey: string.Concat(MessageText.Invariant(pageIndex), "|", opcodeText, "|", reason),
            elementRef: context.State.ElementRef);
    }

    // ------------------------------------------------------------------ helpers

    // A command can only change pixels when the clip leaves some and the transform places the command on the surface.
    private static bool CanReachPixels(RenderContext context, Opcode opcode)
    {
        if (context.State.IsClipEmpty)
        {
            return false;
        }

        if (!IsFinite(context.State.Transform))
        {
            ReportNonFinite(context, opcode, "transform");
            return false;
        }

        return true;
    }

    private static bool HasPaint(DisplayList page, PaintId? id)
    {
        return id is not { } paint || page.Resources.Paints.TryGet(paint, out _);
    }

    private static bool HasStroke(DisplayList page, StrokeId? id)
    {
        return id is not { } stroke || page.Resources.Strokes.TryGet(stroke, out _);
    }

    // The largest factor by which the linear part of a matrix lengthens a vector: its largest singular value. With S the sum of the
    // squares of the four entries and D the determinant, the square of that value is (S + sqrt(S^2 - 4 D^2)) / 2.
    private static double LargestStretch(Matrix3x2 m)
    {
        double a = m.M11;
        double b = m.M12;
        double c = m.M21;
        double d = m.M22;
        double sum = (a * a) + (b * b) + (c * c) + (d * d);
        double determinant = (a * d) - (b * c);
        double root = Math.Sqrt(Math.Max((sum * sum) - (4.0 * determinant * determinant), 0.0));
        return Math.Sqrt((sum + root) / 2.0);
    }

    private static bool IsFinite(Matrix3x2 m)
    {
        return float.IsFinite(m.M11) && float.IsFinite(m.M12) && float.IsFinite(m.M21)
            && float.IsFinite(m.M22) && float.IsFinite(m.M31) && float.IsFinite(m.M32);
    }

    // The bounding box of a rectangle under a matrix, in the row-vector convention, computed in double precision.
    private static (double MinX, double MinY, double MaxX, double MaxY) TransformedEdges(RectangleF rect, Matrix3x2 m)
    {
        double left = rect.X;
        double top = rect.Y;
        double right = left + rect.Width;
        double bottom = top + rect.Height;
        double a = m.M11;
        double b = m.M12;
        double c = m.M21;
        double d = m.M22;
        double e = m.M31;
        double f = m.M32;

        double x0 = (left * a) + (top * c) + e;
        double y0 = (left * b) + (top * d) + f;
        double x1 = (right * a) + (top * c) + e;
        double y1 = (right * b) + (top * d) + f;
        double x2 = (right * a) + (bottom * c) + e;
        double y2 = (right * b) + (bottom * d) + f;
        double x3 = (left * a) + (bottom * c) + e;
        double y3 = (left * b) + (bottom * d) + f;
        return (
            Math.Min(Math.Min(x0, x1), Math.Min(x2, x3)),
            Math.Min(Math.Min(y0, y1), Math.Min(y2, y3)),
            Math.Max(Math.Max(x0, x1), Math.Max(x2, x3)),
            Math.Max(Math.Max(y0, y1), Math.Max(y2, y3)));
    }
}
