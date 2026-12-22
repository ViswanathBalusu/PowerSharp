// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Rendering.Raster.Blending;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Paints;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Effects;

/// <summary>
/// The fill overlay of the raster backend (spec 25 section 6.7, FR-RAS-237, T25.05.08): the paint of the effect blended over the content
/// with the effect's blend mode, inside the content alpha.
/// </summary>
/// <remarks>
/// <para>
/// <b>Paint.</b> The paint is a resource of the page (<see cref="FillOverlayEffect.Paint"/>) and is evaluated by its shader
/// (<see cref="ShaderFactory"/>) with the transform of the layer, so that it lies where a fill of the layer would; a paint that the page does
/// not have, or that draws nothing, leaves the content as it is.
/// </para>
/// <para>
/// <b>Formula.</b> With the paint P (8-bit premultiplied, α_s its alpha) as the source and the 16-bit content C (α_b its alpha) as the
/// backdrop, the colour is blended with the general formula of W3C Compositing and Blending Level 1 and composited source-atop, which keeps
/// the content alpha: C_s' = (1 − α_b) C_s + α_b B(C_b, C_s) and c_o = α_s α_b C_s' + (1 − α_s) c_b, α_o = α_b, with the unpremultiplied
/// colours C = c ÷ α (0 when α = 0, at most 1) and B the separable or non-separable blend function of <see cref="BlendCompositor"/>
/// (B(C_b, C_s) = C_s for <see cref="BlendMode.Normal"/>). The arithmetic is float32 in a fixed order without fused multiply-add, and the
/// colour is rounded half up to 16 bits and limited to α_b. A pixel whose content alpha is 0 does not change.
/// </para>
/// </remarks>
internal static class FillOverlay
{
    // The pixels of a stack-allocated segment of paint.
    private const int SegmentPixels = SpanCompositor.MaxShaderSegment;

    /// <summary>Applies a fill overlay to the 16-bit content in place.</summary>
    /// <param name="context">The context of the render, whose page holds the paint and whose current transform is that of the layer.</param>
    /// <param name="effect">The fill overlay.</param>
    /// <param name="source">The content, which is changed in place.</param>
    /// <returns><see langword="true"/> when the content may have changed; <see langword="false"/> when the paint draws nothing.</returns>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static bool Apply(RenderContext context, FillOverlayEffect effect, in EffectSource source)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(effect);
        LayerRect bounds = source.Bounds;
        if (bounds.IsEmpty || context.Page is not { } page || !page.Resources.Paints.TryGet(effect.Paint, out Paint? paint) || paint is null)
        {
            return false;
        }

        // The shader works in the device space of the parent, which the content rectangle is in.
        Matrix3x2 transform = PaintSpace.Compose(context.State.Transform, Matrix3x2.CreateTranslation(source.Frame.OriginX, source.Frame.OriginY));
        if (!ShaderFactory.TryCreate(context, paint, transform, out SpanSource paintSource, bounds) || paintSource.IsTransparent)
        {
            return false;
        }

        Span<byte> segment = stackalloc byte[SegmentPixels * Surface.BytesPerPixel];
        if (paintSource.IsConstant)
        {
            for (int i = 0; i < segment.Length; i += Surface.BytesPerPixel)
            {
                segment[i] = paintSource.Red;
                segment[i + 1] = paintSource.Green;
                segment[i + 2] = paintSource.Blue;
                segment[i + 3] = paintSource.Alpha;
            }
        }

        for (int y = 0; y < bounds.Height; y++)
        {
            GaussianBlur.CheckCancellation(context, y);
            Span<ushort> row = source.Content.GetRow(y);
            for (int x = 0; x < bounds.Width; x += SegmentPixels)
            {
                int count = Math.Min(SegmentPixels, bounds.Width - x);
                Span<byte> paintRow = segment[..(count * Surface.BytesPerPixel)];
                if (paintSource.Shader is { } shader)
                {
                    shader.Shade(bounds.Left + x, bounds.Top + y, paintRow);
                }

                for (int i = 0; i < count; i++)
                {
                    int p = (x + i) * Surface16.SamplesPerPixel;
                    int s = i * Surface.BytesPerPixel;
                    BlendAtop(effect.Blend, row.Slice(p, Surface16.SamplesPerPixel), paintRow[s], paintRow[s + 1], paintRow[s + 2], paintRow[s + 3]);
                }
            }
        }

        return true;
    }

    /// <summary>Blends one premultiplied 8-bit paint pixel over a premultiplied 16-bit content pixel, source-atop, keeping the content alpha.</summary>
    /// <param name="mode">The blend mode.</param>
    /// <param name="content">The four samples of the content pixel, which receive the result.</param>
    /// <param name="red">The premultiplied red of the paint.</param>
    /// <param name="green">The premultiplied green of the paint.</param>
    /// <param name="blue">The premultiplied blue of the paint.</param>
    /// <param name="alpha">The alpha of the paint.</param>
    internal static void BlendAtop(BlendMode mode, Span<ushort> content, byte red, byte green, byte blue, byte alpha)
    {
        ushort inside = content[3];
        if (alpha == 0 || inside == 0)
        {
            return;
        }

        float alphaS = alpha / 255f;
        float alphaB = inside / 65535f;
        float keepS = 1f - alphaB;
        float both = alphaS * alphaB;
        float keepB = 1f - alphaS;
        var cs = new BlendColor(Unpremultiply(red, alpha), Unpremultiply(green, alpha), Unpremultiply(blue, alpha));
        var cb = new BlendColor(Unpremultiply16(content[0], inside), Unpremultiply16(content[1], inside), Unpremultiply16(content[2], inside));
        BlendColor blended = mode == BlendMode.Normal
            ? cs
            : NonSeparableBlend.IsNonSeparable(mode)
                ? NonSeparableBlend.Evaluate(mode, cb, cs)
                : new BlendColor(SeparableBlend.Evaluate(mode, cb.R, cs.R), SeparableBlend.Evaluate(mode, cb.G, cs.G), SeparableBlend.Evaluate(mode, cb.B, cs.B));

        content[0] = Combine(cs.R, blended.R, content[0], keepS, alphaB, both, keepB, inside);
        content[1] = Combine(cs.G, blended.G, content[1], keepS, alphaB, both, keepB, inside);
        content[2] = Combine(cs.B, blended.B, content[2], keepS, alphaB, both, keepB, inside);
    }

    // c_o = α_s α_b ((1 − α_b) C_s + α_b B) + (1 − α_s) c_b, rounded half up to 16 bits and limited to α_b.
    private static ushort Combine(float source, float blended, ushort backdrop, float keepS, float alphaB, float both, float keepB, ushort inside)
    {
        float mixed = (keepS * source) + (alphaB * blended);
        float first = both * mixed;
        float second = keepB * (backdrop / 65535f);
        float scaled = MathF.Floor(((first + second) * 65535f) + 0.5f);
        int value = scaled <= 0f ? 0 : scaled >= 65535f ? 65535 : (int)scaled;
        return value > inside ? inside : (ushort)value;
    }

    private static float Unpremultiply(byte value, byte alpha)
    {
        return Math.Min(1f, value / (float)alpha);
    }

    private static float Unpremultiply16(ushort value, ushort alpha)
    {
        return Math.Min(1f, value / (float)alpha);
    }
}
