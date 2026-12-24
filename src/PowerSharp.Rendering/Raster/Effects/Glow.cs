// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Effects;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Effects;

/// <summary>
/// The glow of the raster backend (spec 25 section 6.7, FR-RAS-233, T25.05.07): the content's alpha dilated by half the radius with the
/// exact distance transform, blurred with a Gaussian of σ = radius ÷ 6, colourized with the glow colour and composited beneath the content.
/// </summary>
/// <remarks>
/// <para>
/// <b>Formula.</b> With r the radius in device pixels (<see cref="EffectRadius"/>), D = 1 where the exact Euclidean distance from the pixel
/// centre to the nearest pixel with A > 0 is below 0.46 r and 0 elsewhere (<see cref="AlphaMorphology.Dilate"/>); D' = G_{r÷6}(D) with
/// <see cref="GaussianBlur.Blur"/>; the glow S has the channels div255(k × D') of the glow colour k, quantized with
/// <see cref="ColorFExtensions.ToRgba8"/> and premultiplied by its alpha as a solid paint is (div255(channel × alpha)); and the result is
/// the content composited source-over onto S, which is S beneath the content: C + div255(S × (255 − A)) on every channel. Semi-transparent
/// content therefore lets the glow show through it. The factors are the constants of <see cref="AlphaMorphology"/>.
/// </para>
/// <para>
/// <b>Bounds.</b> The glow reaches ⌈0.46 r⌉ − 1 pixels beyond the content by the dilation (<see cref="AlphaMorphology.DilationReach"/>) and
/// ⌈3σ⌉ more by the blur (<see cref="GaussianBlur.HalfWidth"/>), so the result is a new surface over the content rectangle grown by both,
/// cut down to the area the composite can reach but never smaller than the content rectangle. The dilation itself runs over the content
/// rectangle grown by its reach, so that every glow pixel that the composite can reach sees every seed. Only the content of the layer
/// surface is dilated: the allocator sizes that surface from the bounds hint and the clip (T25.05.08), so content outside it casts no
/// glow. A radius of 0 or a glow colour whose alpha quantizes to 0 is the identity.
/// </para>
/// <para>
/// <b>Output layer.</b> In a layer's effect stack the glow is one of the output layers of the composition order (spec 03 section 4.5):
/// <see cref="EffectPipeline"/> takes S alone from <see cref="TryRender"/> and composites it above the reflection and the outer shadow and
/// beneath the content (T25.05.08).
/// </para>
/// </remarks>
internal static class Glow
{
    /// <summary>Applies a <see cref="GlowEffect"/> to the content of a layer.</summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="effect">The glow.</param>
    /// <param name="content">The content of the layer.</param>
    /// <param name="visible">The rectangle, in the space of <see cref="LayerContent.Bounds"/>, that the composite can reach; the glow is cut down to it.</param>
    /// <returns>The content with its glow beneath it: a surface rented from the pool that the caller disposes, or the given content for the identity.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="effect"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The surfaces or the grid do not fit in the memory budget.</exception>
    internal static LayerContent Apply(RenderContext context, GlowEffect effect, LayerContent content, LayerRect visible)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(effect);
        double radius = EffectRadius.ToDevicePixels(context, effect.Radius, "glow");
        Rgba32 color = effect.Color.ToRgba8();
        if (!(radius > 0.0) || color.A == 0 || content.Bounds.IsEmpty)
        {
            return content;
        }

        return Apply(context, content, visible, radius, color);
    }

    /// <summary>Applies a glow of a device radius and an 8-bit straight colour to the content of a layer.</summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="content">The content of the layer.</param>
    /// <param name="visible">The rectangle, in the space of <see cref="LayerContent.Bounds"/>, that the composite can reach.</param>
    /// <param name="radius">The radius in device pixels; more than 0.</param>
    /// <param name="color">The glow colour with straight alpha.</param>
    /// <returns>The content with its glow beneath it, in a surface rented from the pool that the caller disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The surfaces or the grid do not fit in the memory budget.</exception>
    internal static LayerContent Apply(RenderContext context, LayerContent content, LayerRect visible, double radius, Rgba32 color)
    {
        LayerContent glow = Render(context, content, visible, radius, color);
        try
        {
            Underlay(context, content, glow.Surface, glow.Bounds);
        }
        catch
        {
            glow.Surface.Dispose();
            throw;
        }

        return glow;
    }

    /// <summary>
    /// Renders the glow S of a <see cref="GlowEffect"/> alone, without the content over it: the output layer that the effect pipeline
    /// composites beneath the content (spec 03 section 4.5, T25.05.08).
    /// </summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="effect">The glow.</param>
    /// <param name="content">The content of the layer; only its alpha is read.</param>
    /// <param name="visible">The rectangle, in the space of <see cref="LayerContent.Bounds"/>, that the glow is cut down to.</param>
    /// <param name="glow">Receives the premultiplied glow in a surface rented from the pool that the caller disposes, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> for the identity: a radius of 0, a glow colour whose alpha quantizes to 0 or empty content.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="effect"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The surfaces or the grid do not fit in the memory budget.</exception>
    internal static bool TryRender(RenderContext context, GlowEffect effect, LayerContent content, LayerRect visible, out LayerContent glow)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(effect);
        double radius = EffectRadius.ToDevicePixels(context, effect.Radius, "glow");
        Rgba32 color = effect.Color.ToRgba8();
        if (!(radius > 0.0) || color.A == 0 || content.Bounds.IsEmpty)
        {
            glow = default;
            return false;
        }

        glow = Render(context, content, visible, radius, color);
        return true;
    }

    /// <summary>Gives the rectangle that the glow of a device radius covers: the content grown by the reach of the dilation and of the blur, cut down to the visible rectangle but never smaller than the content.</summary>
    /// <param name="bounds">The rectangle of the content.</param>
    /// <param name="visible">The rectangle that the composite can reach.</param>
    /// <param name="radius">The radius in device pixels; more than 0.</param>
    /// <returns>The rectangle of the surface of <see cref="Render"/>.</returns>
    internal static LayerRect OutputBounds(LayerRect bounds, LayerRect visible, double radius)
    {
        int reach = AlphaMorphology.DilationReach(radius * AlphaMorphology.GlowDilationFactor);
        int halfWidth = GaussianBlur.HalfWidth(radius * AlphaMorphology.GlowSigmaFactor);
        return Union(GaussianBlur.Intersect(GaussianBlur.Grow(bounds, checked(reach + halfWidth)), visible), bounds);
    }

    // The glow S alone, colourized, over its output rectangle.
    private static LayerContent Render(RenderContext context, LayerContent content, LayerRect visible, double radius, Rgba32 color)
    {
        ArgumentNullException.ThrowIfNull(context);
        double distance = radius * AlphaMorphology.GlowDilationFactor;
        double sigma = radius * AlphaMorphology.GlowSigmaFactor;
        int reach = AlphaMorphology.DilationReach(distance);
        LayerRect bounds = content.Bounds;
        LayerRect output = OutputBounds(bounds, visible, radius);

        // The mask holds the content and what the blur of the output reads, however far the dilation reaches.
        LayerRect maskBounds = GaussianBlur.Intersect(GaussianBlur.Grow(bounds, reach), GaussianBlur.Grow(output, GaussianBlur.HalfWidth(sigma) + 1));

        Surface result = context.Surfaces.Rent(output.Width, output.Height);
        try
        {
            using (Surface mask = context.Surfaces.Rent(maskBounds.Width, maskBounds.Height))
            {
                AlphaMorphology.Dilate(context, content.Surface, bounds, mask, maskBounds, distance);
                GaussianBlur.Blur(context, mask, maskBounds, result, output, sigma);
            }

            Colorize(context, result, color);
        }
        catch
        {
            result.Dispose();
            throw;
        }

        return new LayerContent(result, output);
    }

    // S = colourize(D'): every channel of the premultiplied glow colour times the blurred mask in the alpha, divided by 255.
    private static void Colorize(RenderContext context, Surface surface, Rgba32 color)
    {
        byte red = Div255.Multiply(color.R, color.A);
        byte green = Div255.Multiply(color.G, color.A);
        byte blue = Div255.Multiply(color.B, color.A);
        byte alpha = color.A;
        int width = surface.Width;
        for (int y = 0; y < surface.Height; y++)
        {
            GaussianBlur.CheckCancellation(context, y);
            Span<byte> row = surface.GetRow(y);
            for (int x = 0; x < width; x++)
            {
                int p = x * Surface.BytesPerPixel;
                byte d = row[p + 3];
                row[p] = Div255.Multiply(red, d);
                row[p + 1] = Div255.Multiply(green, d);
                row[p + 2] = Div255.Multiply(blue, d);
                row[p + 3] = Div255.Multiply(alpha, d);
            }
        }
    }

    // The content composited source-over onto the glow, with the kernels of the compositor: C + div255(S × (255 − A)).
    private static void Underlay(RenderContext context, LayerContent content, Surface glow, LayerRect output)
    {
        bool vector = context.Simd.Kernels == SimdKernelSet.Vector128;
        LayerRect bounds = content.Bounds;
        int left = (bounds.Left - output.Left) * Surface.BytesPerPixel;
        int length = bounds.Width * Surface.BytesPerPixel;
        for (int y = 0; y < bounds.Height; y++)
        {
            GaussianBlur.CheckCancellation(context, y);
            Span<byte> destination = glow.GetRow(y + bounds.Top - output.Top).Slice(left, length);
            ReadOnlySpan<byte> source = content.Surface.GetRow(y)[..length];
            if (vector)
            {
                SpanKernels.SourceOverRowVector128(destination, source, 255);
            }
            else
            {
                SpanKernels.SourceOverRowScalar(destination, source, 255);
            }
        }
    }

    private static LayerRect Union(LayerRect a, LayerRect b)
    {
        if (a.IsEmpty)
        {
            return b;
        }

        return new LayerRect(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));
    }
}
