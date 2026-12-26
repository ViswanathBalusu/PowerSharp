// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Paints;

/// <summary>
/// Creates the paint source of a fill or stroke (spec 25 section 4.7, FR-RAS-130, T25.03.01): a constant colour for a
/// <see cref="SolidPaint"/> and an <see cref="ISpanShader"/> for the paint kinds that the tasks of S25.03 add.
/// </summary>
/// <remarks>
/// <para>
/// <b>Paint space.</b> A paint that has geometry is evaluated in paint space, the paint transform times the current transform
/// (<see cref="PaintSpace.Compose"/>, S03.04), so a factory call gets the transform that maps the space of the command to the device and
/// builds the <see cref="PaintSpaceMapper"/> of the paint from it. A paint space that cannot be inverted draws nothing
/// (FR-DLS-037): <see cref="TryCreate(Paint, Matrix3x2, out SpanSource)"/> returns <see langword="false"/> and the command changes no pixel.
/// </para>
/// <para>
/// <b>Kinds.</b> A pattern, an image and a shape gradient draw only through the overload with a context, which has their resources. The linear,
/// radial, sweep and rect gradients (<see cref="LinearGradientShader"/>, <see cref="RadialGradientShader"/>, <see cref="SweepGradientShader"/>,
/// <see cref="RectGradientShader"/>)
/// build their <see cref="GradientLut"/> for the command: the factory is given the paint and not its ID, so the per-page
/// <see cref="GradientLutCache"/> is not consulted here.
/// </para>
/// </remarks>
internal static class ShaderFactory
{
    /// <summary>Creates the source that draws a paint.</summary>
    /// <param name="paint">The paint of the fill or stroke.</param>
    /// <param name="transform">The current transform of the render state: the matrix from the space of the command to the device.</param>
    /// <param name="source">Receives the source when the method returns <see langword="true"/>; the default source otherwise.</param>
    /// <returns>
    /// <see langword="true"/> when the paint draws pixels; <see langword="false"/> when the command must draw nothing because the paint
    /// space is singular or not finite (FR-DLS-037) or the shader of the paint kind is not implemented yet. The colour of a solid paint
    /// that is fully transparent is returned as a source, which the compositor skips (<see cref="SpanSource.IsTransparent"/>).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    internal static bool TryCreate(Paint paint, Matrix3x2 transform, out SpanSource source)
    {
        return TryCreate(paint, transform, RasterSimd.Automatic, out source);
    }

    /// <summary>Creates the source that draws a paint, with the kernels that evaluate the gradient parameter of a linear gradient.</summary>
    /// <param name="paint">The paint of the fill or stroke.</param>
    /// <param name="transform">The current transform of the render state: the matrix from the space of the command to the device.</param>
    /// <param name="simd">The kernels of the backend instance; every set gives the same bytes (RR-RAS-012).</param>
    /// <param name="source">Receives the source when the method returns <see langword="true"/>; the default source otherwise.</param>
    /// <returns>As <see cref="TryCreate(Paint, Matrix3x2, out SpanSource)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    internal static bool TryCreate(Paint paint, Matrix3x2 transform, RasterSimd simd, out SpanSource source)
    {
        ArgumentNullException.ThrowIfNull(paint);
        source = default;
        if (paint is SolidPaint solid)
        {
            source = SolidShader.Create(solid.Color);
            return true;
        }

        // The paint space is validated first, so that a singular one draws nothing for every kind, also for those without a shader yet.
        if (!PaintSpaceMapper.TryCreate(paint, transform, out PaintSpaceMapper mapper))
        {
            return false;
        }

        // The gradient table is built for the command (T25.03.03 to T25.03.05). Pattern, image and shape gradient paints need the page of the
        // render, so they are created by the overload that takes the context.
        switch (paint)
        {
            case LinearGradientPaint linear:
                source = LinearGradientShader.Create(linear, mapper, GradientLut.Create(linear.Stops, linear.Space, linear.AlphaInterpolation), simd.Kernels);
                return true;
            case RadialGradientPaint radial:
                return RadialGradientShader.TryCreate(radial, mapper, GradientLut.Create(radial.Stops, radial.Space, radial.AlphaInterpolation), simd.Kernels, out source);
            case SweepGradientPaint sweep:
                source = SweepGradientShader.Create(sweep, mapper, GradientLut.Create(sweep.Stops, sweep.Space, sweep.AlphaInterpolation), simd.Kernels);
                return true;
            case RectGradientPaint rect:
                source = RectGradientShader.Create(rect, mapper, GradientLut.Create(rect.Stops, rect.Space, rect.AlphaInterpolation), simd.Kernels);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Creates the source that draws a paint of the page that a context renders. A <see cref="PatternPaint"/> gets its tile surface from the
    /// tile cache of the context (<see cref="PatternShader"/>, FR-RAS-137, T25.03.07), an <see cref="ImagePaint"/> its pixels from the images of the context
    /// (<see cref="ImagePaintShader"/>, FR-RAS-138, T25.03.08) and a <see cref="ShapeGradientPaint"/> its distance map
    /// from the shape gradient cache of the context (<see cref="ShapeGradientShader"/>, FR-RAS-134, T25.03.06); every other kind is created as by
    /// <see cref="TryCreate(Paint, Matrix3x2, out SpanSource)"/>.
    /// </summary>
    /// <param name="context">The context of the render, whose page holds the resources of the paint.</param>
    /// <param name="paint">The paint of the fill or stroke.</param>
    /// <param name="transform">The current transform of the render state: the matrix from the space of the command to the device.</param>
    /// <param name="source">Receives the source when the method returns <see langword="true"/>; the default source otherwise.</param>
    /// <param name="area">The pixels that will be shaded, or <see langword="null"/> for those of the surface that is being drawn.</param>
    /// <param name="box">
    /// The bounds of the painted area in the space of the command, against which an <see cref="ImagePaint"/> places its first tile, or
    /// <see langword="null"/> for <paramref name="area"/>.
    /// </param>
    /// <returns><see langword="true"/> when the paint draws pixels; <see langword="false"/> when the command must draw nothing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The tile of a pattern does not fit in the memory budget.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled while the tile of a pattern was drawn.</exception>
    internal static bool TryCreate(RenderContext context, Paint paint, Matrix3x2 transform, out SpanSource source, LayerRect? area = null, RectangleF? box = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(paint);
        if (paint is PatternPaint pattern)
        {
            return PatternShader.TryCreate(context, pattern, transform, out source, area);
        }

        if (paint is ShapeGradientPaint shape)
        {
            return ShapeGradientShader.TryCreate(context, shape, transform, out source, area);
        }

        if (paint is ImagePaint image)
        {
            return ImagePaintShader.TryCreate(context, image, transform, box ?? GetBox(context, transform, area), out source);
        }

        return TryCreate(paint, transform, context.Simd, out source);
    }

    /// <summary>Gets the bounds of an area of the device in the space of the command; empty when the transform has no inverse.</summary>
    private static RectangleF GetBox(RenderContext context, Matrix3x2 transform, LayerRect? area)
    {
        LayerRect pixels = area ?? LayerRect.OfPage(context.State.Target);
        return Affine.TryInvert(transform, out Matrix3x2 inverse)
            ? Affine.TransformBounds(new RectangleF(pixels.Left, pixels.Top, pixels.Width, pixels.Height), inverse)
            : default;
    }
}
