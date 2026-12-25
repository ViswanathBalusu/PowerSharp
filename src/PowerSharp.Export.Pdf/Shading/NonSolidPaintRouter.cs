// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Shading;

/// <summary>
/// Sends fills, strokes and glyph fills with a gradient paint to the writer that draws them (spec 27 FR-PDF-110, FR-PDF-111, FR-PDF-117 to
/// FR-PDF-119, SR-PDF-044, section 6.5): linear and radial gradients to <see cref="GradientFillWriter"/>, rectangle gradients to
/// <see cref="RectGradientWriter"/>; shape and sweep gradients never reach it, because the shared planner draws them as fill-only raster
/// islands. One instance serves the whole document, so shadings and functions are interned across every content stream (FR-PDF-120).
/// </summary>
/// <remarks>
/// <para>
/// <b>Fills</b> (<see cref="TryFill"/>) clip to the path and paint the shading, as section 6.5 step 1 and section 6.6 describe.
/// </para>
/// <para>
/// <b>Strokes</b> (<see cref="TryStroke"/>, FR-PDF-119) are converted to their outline with the stroker of spec 03 section 6.3
/// (<see cref="PdfContentWriter.TryCreateStrokeOutline"/>, within the outline tolerance of the content writer in the space at the start of the
/// stream) and the outline is filled like a gradient fill with the nonzero rule. A hairline has no outline; its width is one device pixel,
/// which a fill cannot express, so a hairline with a gradient is refused with <see cref="NotSupportedException"/>, and so is an outline beyond
/// the single-precision range. The page emitter draws what <see cref="NeedsPixels"/> names as a raster island instead.
/// </para>
/// <para>
/// <b>Glyph fills</b> (<see cref="TryFillGlyphs{TState}"/>, FR-PDF-119, section 6.5 step 7): <c>q BT 7 Tr</c>, the glyphs that the caller
/// shows, <c>ET</c>, which adds the glyph outlines to the clip, then the gradient filled over a rectangle that covers the glyphs, <c>Q</c>; the
/// fill clips the rectangle again, so a linear or radial gradient is <c>q rect W n cm /Shn sh Q</c> inside the text clip. The text output of
/// S27.10 calls it; until then glyph runs reach the page as outlines (<see cref="Graphics.Backends.BackendCapabilities.TextAsGlyphs"/> is not
/// declared) and are filled through <see cref="TryFill"/>.
/// </para>
/// <para>
/// <b>Shape and sweep gradients</b> (FR-PDF-118, SR-PDF-044). PDF has no shading that follows a shape or sweeps around a center, so the backend
/// does not declare <see cref="Graphics.Backends.BackendCapabilities.ShapeGradients"/> or
/// <see cref="Graphics.Backends.BackendCapabilities.SweepGradients"/> (<see cref="PdfBackendCapabilities"/>): the shared planner replaces each
/// fill (or stroke, or glyph fill) with such a paint by a raster island of that fill alone, clipped to its path, with any outline kept vector
/// (FallbackRule.FillIsland), and <see cref="Transparency.RasterIslandWriter"/> draws it. A page that was not planned for the backend and
/// still has one is refused with <see cref="NotSupportedException"/>: the writer cannot make an island of one fill by itself, because the
/// display list has no way to name a single command of a sub-list or of a layer group for the island renderer.
/// </para>
/// <para>
/// <b>Opacity.</b> The opacity of a layer that is written in place around a single fill (FR-PDF-092) is folded into the alpha of the stops
/// (<see cref="WithOpacity"/>), so the gradient is then one with transparent stops (T27.06.03). <see cref="Transparency.LayerWriter"/> writes
/// such a layer in place only around a solid paint today, so a gradient always gets 1 from the page emitter. An instance is not thread-safe.
/// </para>
/// </remarks>
internal sealed class NonSolidPaintRouter
{
    private readonly GradientFillWriter _gradients;
    private readonly RectGradientWriter _rects;

    /// <summary>Creates a router.</summary>
    /// <param name="gradients">The writer of the axial and radial shadings of the document.</param>
    /// <exception cref="ArgumentNullException"><paramref name="gradients"/> is <see langword="null"/>.</exception>
    public NonSolidPaintRouter(GradientFillWriter gradients)
    {
        ArgumentNullException.ThrowIfNull(gradients);
        _gradients = gradients;
        _rects = new RectGradientWriter(gradients);
    }

    /// <summary>Gets the writer of the axial and radial shadings.</summary>
    public GradientFillWriter Gradients => _gradients;

    /// <summary>Gets the writer of the rectangle gradients.</summary>
    public RectGradientWriter Rects => _rects;

    /// <summary>Tells whether a paint goes through the router: every kind of gradient.</summary>
    /// <param name="paint">The paint.</param>
    /// <returns><see langword="true"/> for linear, radial, rectangle, shape and sweep gradients.</returns>
    public static bool Handles(Paint? paint)
    {
        return paint is LinearGradientPaint or RadialGradientPaint or RectGradientPaint or ShapeGradientPaint or SweepGradientPaint;
    }

    /// <summary>
    /// Tells whether a fill or stroke cannot be a shading and is drawn as a raster island: a gradient that repeats too often (FR-PDF-115), and a gradient on a hairline,
    /// which has no outline to fill (FR-PDF-119).
    /// </summary>
    /// <param name="paint">The paint.</param>
    /// <param name="cover">The bounds of what is painted, in the space of the command.</param>
    /// <param name="style">The stroke, or <see langword="null"/> for a fill.</param>
    /// <returns><see langword="true"/> when it needs pixels.</returns>
    public static bool NeedsPixels(Paint paint, RectangleF cover, StrokeStyle? style)
    {
        return Handles(paint) && (style is { IsHairline: true } || (paint is LinearGradientPaint or RadialGradientPaint && !GradientExtension.Evaluate(paint, cover).IsWithin));
    }

    /// <summary>Returns a gradient with the alpha of every stop multiplied by an opacity.</summary>
    /// <param name="paint">A linear, radial or rectangle gradient.</param>
    /// <param name="opacity">The opacity, 0 to 1.</param>
    /// <returns><paramref name="paint"/> itself when the opacity is 1 or more, otherwise an equal paint with scaled stop alphas.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The paint is not a linear, radial or rectangle gradient.</exception>
    public static Paint WithOpacity(Paint paint, float opacity)
    {
        ArgumentNullException.ThrowIfNull(paint);
        if (opacity >= 1f)
        {
            return paint;
        }

        return paint switch
        {
            LinearGradientPaint linear => new LinearGradientPaint(
                linear.Start, linear.End, Scale(linear.Stops, opacity), linear.Extend, linear.Space, linear.AlphaInterpolation, linear.Transform),
            RadialGradientPaint radial => new RadialGradientPaint(
                radial.FocalCenter,
                radial.FocalRadius,
                radial.Center,
                radial.Radius,
                Scale(radial.Stops, opacity),
                radial.Extend,
                radial.Space,
                radial.AlphaInterpolation,
                radial.Transform),
            RectGradientPaint rect => new RectGradientPaint(rect.Focus, rect.Bounds, Scale(rect.Stops, opacity), rect.Space, rect.AlphaInterpolation, rect.Transform),
            _ => throw new ArgumentException("A paint of kind " + paint.Kind.ToString() + " has no stops whose alpha can carry an opacity.", nameof(paint)),
        };
    }

    /// <summary>Returns the number of coordinates that the shadings clamped to the real limit since the last call, for <c>PS2706</c>.</summary>
    /// <returns>The count; it starts again at zero.</returns>
    public int TakeClampedValueCount()
    {
        return _gradients.TakeClampedValueCount();
    }

    /// <summary>Fills a path with a gradient (FR-PDF-110, FR-PDF-111, FR-PDF-117).</summary>
    /// <param name="content">The writer of the content stream.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <param name="path">The path in the current user space.</param>
    /// <param name="fillRule">The fill rule.</param>
    /// <param name="paint">A gradient paint (<see cref="Handles"/>).</param>
    /// <param name="opacity">The opacity of a layer written in place around the fill, folded into the stops; 1 for none.</param>
    /// <returns><see langword="false"/> when a <c>q</c> would exceed the depth limit.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The paint is not a gradient, or its stops are more than one stop function can hold.</exception>
    /// <exception cref="NotSupportedException">A shape or sweep gradient, which the planner draws as a raster island, or a gradient that needs a later story (see <see cref="GradientFillWriter"/>).</exception>
    /// <exception cref="InvalidOperationException">Another object is open.</exception>
    public bool TryFill(PdfContentWriter content, PdfResourceScope resources, Path path, FillRule fillRule, Paint paint, float opacity = 1f)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(paint);
        RequireRouted(paint);
        if (path.IsEmpty || !(opacity > 0f))
        {
            return true;
        }

        Paint effective = WithOpacity(paint, opacity);
        return effective is RectGradientPaint rect
            ? _rects.TryFill(content, resources, path, fillRule, rect)
            : _gradients.TryFill(content, resources, path, fillRule, effective);
    }

    /// <summary>Strokes a path with a gradient: its outline, filled with the gradient and the nonzero rule (FR-PDF-119).</summary>
    /// <param name="content">The writer of the content stream.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <param name="path">The stroked path in the current user space.</param>
    /// <param name="style">The stroke style.</param>
    /// <param name="paint">A gradient paint (<see cref="Handles"/>).</param>
    /// <param name="opacity">The opacity of a layer written in place around the stroke, folded into the stops; 1 for none.</param>
    /// <returns><see langword="false"/> when a <c>q</c> would exceed the depth limit.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The paint is not a gradient, or its stops are more than one stop function can hold.</exception>
    /// <exception cref="NotSupportedException">A hairline, an outline beyond the single-precision range, a shape or sweep gradient, or a gradient that needs a later story.</exception>
    /// <exception cref="InvalidOperationException">Another object is open.</exception>
    public bool TryStroke(PdfContentWriter content, PdfResourceScope resources, Path path, StrokeStyle style, Paint paint, float opacity = 1f)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(paint);
        RequireRouted(paint);
        if (path.IsEmpty || !(opacity > 0f))
        {
            return true;
        }

        if (style.IsHairline)
        {
            throw new NotSupportedException("A hairline stroke with a gradient paint cannot be written to PDF: a hairline is one device pixel wide and has no outline to fill with the shading (FR-PDF-119).");
        }

        if (!content.TryCreateStrokeOutline(path, style, out Path outline))
        {
            throw new NotSupportedException("The outline of a stroke with a gradient paint lies beyond the single-precision range and cannot be written to PDF (FR-PDF-119).");
        }

        return TryFill(content, resources, outline, FillRule.NonZero, paint, opacity);
    }

    /// <summary>
    /// Fills glyphs with a gradient (FR-PDF-119, section 6.5 step 7): <c>q BT 7 Tr</c>, the glyphs, <c>ET</c>, then the gradient filled over
    /// <paramref name="bounds"/>, <c>Q</c>. Call it outside any text object.
    /// </summary>
    /// <typeparam name="TState">The type of the state of the callback.</typeparam>
    /// <param name="content">The writer of the content stream.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <param name="paint">A gradient paint (<see cref="Handles"/>).</param>
    /// <param name="bounds">A rectangle in the current user space that covers the glyphs; an empty or infinite one draws nothing.</param>
    /// <param name="state">Passed to <paramref name="showGlyphs"/>.</param>
    /// <param name="showGlyphs">Writes the text operators between <c>BT</c> and <c>ET</c> (font, text matrix, <c>Tj</c> or <c>TJ</c>), and must not change the rendering mode.</param>
    /// <param name="opacity">The opacity of a layer written in place around the glyphs, folded into the stops; 1 for none.</param>
    /// <returns>
    /// <see langword="false"/> when a <c>q</c> would exceed the depth limit: nothing is written when the text clip cannot be opened, and the
    /// clip is closed again without a fill when the fill inside it cannot; the caller then fails the page (FR-PDF-066).
    /// </returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The paint is not a gradient, or its stops are more than one stop function can hold.</exception>
    /// <exception cref="NotSupportedException">A shape or sweep gradient, or a gradient that needs a later story.</exception>
    /// <exception cref="InvalidOperationException">Another object is open.</exception>
    public bool TryFillGlyphs<TState>(
        PdfContentWriter content,
        PdfResourceScope resources,
        Paint paint,
        RectangleF bounds,
        TState state,
        Action<PdfContentWriter, TState> showGlyphs,
        float opacity = 1f)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(showGlyphs);
        RequireRouted(paint);
        if (!bounds.IsFinite || bounds.IsEmpty || !(opacity > 0f))
        {
            return true;
        }

        if (!content.TrySaveState())
        {
            return false;
        }

        content.WriteOperator("BT"u8);
        content.WriteIntegerOperand(7);
        content.WriteOperator("Tr"u8);
        showGlyphs(content, state);
        content.WriteOperator("ET"u8);
        var cover = new PathBuilder()
            .MoveTo(new Vector2(bounds.Left, bounds.Top))
            .LineTo(new Vector2(bounds.Right, bounds.Top))
            .LineTo(new Vector2(bounds.Right, bounds.Bottom))
            .LineTo(new Vector2(bounds.Left, bounds.Bottom))
            .Close()
            .ToPath();
        bool written = TryFill(content, resources, cover, FillRule.NonZero, paint, opacity);
        content.RestoreState();
        return written;
    }

    private static void RequireRouted(Paint paint)
    {
        if (paint is ShapeGradientPaint or SweepGradientPaint)
        {
            throw new NotSupportedException(
                "A " + paint.Kind.ToString() + " paint has no PDF shading; the shared planner draws its fill as a raster island clipped to the path (FR-PDF-118, SR-PDF-044), so plan the page for PdfBackendCapabilities.");
        }

        if (!Handles(paint))
        {
            throw new ArgumentException("A paint of kind " + paint.Kind.ToString() + " is not a gradient.", nameof(paint));
        }
    }

    private static GradientStops Scale(GradientStops stops, float opacity)
    {
        float factor = Math.Clamp(opacity, 0f, 1f);
        ReadOnlySpan<GradientStop> source = stops.AsSpan();
        var scaled = new GradientStop[source.Length];
        for (int i = 0; i < source.Length; i++)
        {
            ColorF color = source[i].Color;
            scaled[i] = new GradientStop(source[i].Offset, new ColorF(color.R, color.G, color.B, color.A * factor));
        }

        return GradientStops.Create(scaled);
    }
}
