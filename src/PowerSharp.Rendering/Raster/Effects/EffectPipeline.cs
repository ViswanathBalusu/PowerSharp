// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Effects;

/// <summary>
/// The effects of a layer at <c>PopLayer</c> (spec 25 sections 6.6 and 6.7, FR-RAS-230, RR-RAS-010, T25.05.08): the effect stack runs in
/// the order of the S03.05 <see cref="EffectCompositionPlan"/>, whatever the order of the stack, and the output layers are composited
/// into one effect surface.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> The content filters change the content C in the order soft edge, blur, inner shadow, fill overlay (several effects of one
/// kind keep their order in the stack); then the output layers, reflection, outer shadow and glow, each computed from the filtered C, and
/// C itself are composited source-over from the bottom to the top into the effect surface (spec 03 section 4.5, spec 25 section 6.7). A
/// stack without output layers changes the content in place and keeps its bounds.
/// </para>
/// <para>
/// <b>Precision.</b> Soft edge and blur (T25.05.06, T25.05.07) work on the 8-bit layer content, with 16-bit passes inside. From the first
/// inner shadow, fill overlay or output layer on, the content is widened once to 16 bits (<see cref="Surface16.Widen"/>) and every
/// intermediate has 16 bits: the shifted and inverted alpha of an inner shadow and the blurred alpha of an outer shadow, which are
/// <see cref="AlphaPlane"/>s of one channel (<see cref="AlphaBlur"/>), the faded copy of a reflection, its resampled pixels and the rows of
/// the result, which are composited one at a time (<see cref="EffectLayer"/>) and narrowed to 8 bits once (<see cref="Surface16.Narrow"/>). The 16-bit arithmetic is integer only: a product of two samples is divided by
/// 65,535 rounded half up (<see cref="Divide65535"/>), and source-over is s + (d × (65,535 − α_s)) ÷ 65,535 on every channel. The glow
/// (T25.05.07) is rendered in 8 bits and widened when it is composited.
/// </para>
/// <para>
/// <b>Effect surface.</b> Its rectangle is the device image of <see cref="EffectBounds.Compute"/> of the layer's bounds hint (the box of the
/// four transformed corners, rounded outward), united with the content and with the area that each output layer actually rasterizes (a
/// small glow reaches up to a pixel beyond the radius that <see cref="EffectBounds"/> gives), and cut down to the
/// area that the composite can reach. A layer without a bounds hint is sized by the rasterized areas alone.
/// </para>
/// <para>
/// <b>Content bounds.</b> Scale, skew and the alignment point of shadows and reflections refer to the content bounds (spec 03 section 4.5):
/// the bounds hint of the layer, mapped to the device with the transform of the layer, or, without a hint, the smallest rectangle around
/// the pixels of the content whose alpha is not 0. Content that is fully transparent is returned as it is, because every effect of it is
/// transparent too.
/// </para>
/// </remarks>
internal static class EffectPipeline
{
    /// <summary>The 16-bit one: the largest sample of a <see cref="Surface16"/>.</summary>
    internal const uint One16 = 65_535;

    /// <summary>
    /// Applies the effects of a layer to its content in the order of the <see cref="EffectCompositionPlan"/> and composites the output
    /// layers into the effect surface.
    /// </summary>
    /// <param name="context">The context of the render; its current transform is the transform of the layer.</param>
    /// <param name="layer">The parameters of the layer, whose effects and bounds hint are used.</param>
    /// <param name="content">The content of the layer: its surface and its rectangle in the device space of the parent.</param>
    /// <param name="visible">The rectangle of the parent that the composite can reach; an effect surface is cut down to it.</param>
    /// <returns>
    /// The content after the effects: the given surface, changed in place, or a surface rented from the pool when an effect grew the bounds,
    /// which the caller disposes.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The surfaces do not fit in the memory budget.</exception>
    /// <param name="placement">The rectangle of the parent that the layer covers, whose corner the current transform maps to, or <see langword="null"/> for that of <paramref name="content"/>, which can be a part of it.</param>
    internal static LayerContent Apply(RenderContext context, in LayerParams layer, LayerContent content, LayerRect visible, LayerRect? placement = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (layer.Effects is not { IsEmpty: false } effects || content.Bounds.IsEmpty)
        {
            return content;
        }

        var plan = EffectCompositionPlan.Create(effects);
        if (plan.IsContentOnly || !EffectFrame.TryCreate(context, layer.Bounds, content, out EffectFrame frame, placement))
        {
            return content;
        }

        ReadOnlySpan<EffectPass> passes = plan.AsSpan();
        LayerContent current = content;
        try
        {
            // The 8-bit content filters, which come first in the plan.
            int index = 0;
            for (; index < passes.Length; index++)
            {
                LayerContent next;
                if (passes[index].Effect is SoftEdgeEffect softEdge)
                {
                    next = SoftEdge.Apply(context, softEdge, current);
                }
                else if (passes[index].Effect is BlurEffect blur)
                {
                    next = GaussianBlur.Apply(context, blur, current, visible);
                }
                else
                {
                    break;
                }

                if (!ReferenceEquals(next.Surface, current.Surface) && !ReferenceEquals(current.Surface, content.Surface))
                {
                    current.Surface.Dispose();
                }

                current = next;
            }

            if (passes[index].IsContent)
            {
                return current;
            }

            LayerContent result = Compose16(context, in layer, effects, passes[index..], current, frame, visible);
            if (!ReferenceEquals(result.Surface, current.Surface) && !ReferenceEquals(current.Surface, content.Surface))
            {
                current.Surface.Dispose();
            }

            return result;
        }
        catch
        {
            if (!ReferenceEquals(current.Surface, content.Surface))
            {
                current.Surface.Dispose();
            }

            throw;
        }
    }

    /// <summary>Divides a product of two 16-bit samples by 65,535, rounded half up (there is never a tie).</summary>
    /// <param name="product">The product, at most 65,535².</param>
    /// <returns>The quotient, at most 65,535.</returns>
    internal static uint Divide65535(uint product)
    {
        return (product + 32_767u) / One16;
    }

    /// <summary>Composites one premultiplied 16-bit pixel source-over onto another: d ← s + (d × (65,535 − α_s)) ÷ 65,535 on every channel.</summary>
    /// <param name="destination">The four samples of the backdrop, which receive the result.</param>
    /// <param name="red">The premultiplied red of the source.</param>
    /// <param name="green">The premultiplied green of the source.</param>
    /// <param name="blue">The premultiplied blue of the source.</param>
    /// <param name="alpha">The alpha of the source.</param>
    internal static void SourceOver(Span<ushort> destination, uint red, uint green, uint blue, uint alpha)
    {
        if (alpha == 0 && red == 0 && green == 0 && blue == 0)
        {
            return;
        }

        uint keep = One16 - alpha;
        destination[0] = (ushort)(red + Divide65535(destination[0] * keep));
        destination[1] = (ushort)(green + Divide65535(destination[1] * keep));
        destination[2] = (ushort)(blue + Divide65535(destination[2] * keep));
        destination[3] = (ushort)(alpha + Divide65535(destination[3] * keep));
    }

    // Applies the 16-bit content filters and composites the output layers and the content, row by row, into the result.
    private static LayerContent Compose16(
        RenderContext context,
        in LayerParams layer,
        EffectStack effects,
        ReadOnlySpan<EffectPass> passes,
        LayerContent current,
        EffectFrame frame,
        LayerRect visible)
    {
        // Content filters change 16-bit samples and a reflection blurs them. The other layers read the 8-bit content, widened, so that no copy of it is needed.
        bool wide = false;
        foreach (EffectPass pass in passes)
        {
            wide |= pass.Stage == EffectPassStage.ContentFilter || pass.Effect is ReflectionEffect;
        }

        LayerRect bounds = current.Bounds;
        using Surface16? content16 = wide ? context.Surfaces.Rent16(bounds.Width, bounds.Height) : null;
        content16?.CopyFrom(current.Surface);
        EffectSource source = content16 is null ? new EffectSource(current.Surface, bounds, frame) : new EffectSource(content16, bounds, frame);

        int index = 0;
        bool changed = false;
        for (; index < passes.Length && passes[index].Stage == EffectPassStage.ContentFilter; index++)
        {
            changed |= passes[index].Effect switch
            {
                InnerShadowEffect inner => ShadowEffects.ApplyInner(context, inner, in source),
                FillOverlayEffect overlay => FillOverlay.Apply(context, overlay, in source),
                _ => false,
            };
        }

        ReadOnlySpan<EffectPass> outputs = passes[index..];
        if (outputs.Length == 1)
        {
            // Only the content is left: the filters changed it in place, its alpha included, which stays exact.
            if (changed)
            {
                content16!.CopyTo(current.Surface);
            }

            return current;
        }

        LayerRect surfaceBounds = SurfaceBounds(context, in layer, effects, outputs, in source, current, visible);
        var layers = new EffectLayer?[outputs.Length];
        Surface? result = null;
        try
        {
            for (int i = 0; i < outputs.Length; i++)
            {
                layers[i] = outputs[i].Effect switch
                {
                    ReflectionEffect reflection => Reflection.Prepare(context, reflection, in source, surfaceBounds),
                    OuterShadowEffect shadow => ShadowEffects.PrepareOuter(context, shadow, in source, surfaceBounds),

                    // The inner shadow and the fill overlay keep the alpha, so the 8-bit content still has the alpha that the glow reads.
                    GlowEffect glow => Glow.TryRender(context, glow, current, surfaceBounds, out LayerContent rendered) ? new SurfaceEffectLayer(rendered, owned: true) : null,
                    null => content16 is null ? new SurfaceEffectLayer(current, owned: false) : new Surface16EffectLayer(content16, bounds),
                    _ => null,
                };
            }

            // A row of a tile of the content is read before that of the result is written, and nothing else reads the content now, so a result of the same size takes its place.
            result = surfaceBounds == bounds ? current.Surface : context.Surfaces.Rent(surfaceBounds.Width, surfaceBounds.Height);
            using RentedBuffer<ushort> buffer = context.Budget.Buffers.Rent<ushort>(checked(Math.Min(surfaceBounds.Width, context.EffectTileSize) * Surface16.SamplesPerPixel));
            foreach (LayerRect tile in EffectTiler.Cut(surfaceBounds, context.EffectTileSize))
            {
                Span<ushort> row = buffer.Span[..(tile.Width * Surface16.SamplesPerPixel)];
                for (int y = tile.Top; y < tile.Bottom; y++)
                {
                    GaussianBlur.CheckCancellation(context, y - tile.Top);
                    row.Clear();
                    foreach (EffectLayer? output in layers)
                    {
                        output?.CompositeRow(y, row, tile.Left);
                    }

                    BlurKernels.Narrow(context.Simd.Kernels, result.GetRow(y - surfaceBounds.Top).Slice((tile.Left - surfaceBounds.Left) * Surface.BytesPerPixel, row.Length), row);
                }
            }

            return new LayerContent(result, surfaceBounds);
        }
        catch
        {
            if (!ReferenceEquals(result, current.Surface))
            {
                result?.Dispose();
            }

            throw;
        }
        finally
        {
            foreach (EffectLayer? output in layers)
            {
                output?.Dispose();
            }
        }
    }

    // The rectangle of the effect surface: the device image of EffectBounds.Compute, the content and every rasterized output layer, cut
    // down to the visible rectangle; never smaller than the visible part of the content.
    private static LayerRect SurfaceBounds(
        RenderContext context,
        in LayerParams layer,
        EffectStack effects,
        ReadOnlySpan<EffectPass> outputs,
        in EffectSource source,
        LayerContent current,
        LayerRect visible)
    {
        LayerRect united = current.Bounds;
        if (layer.Bounds is { } hint)
        {
            united = Union(united, source.Frame.DeviceBox(EffectBounds.Compute(hint, effects), visible));
        }

        foreach (EffectPass pass in outputs)
        {
            LayerRect reach = pass.Effect switch
            {
                ReflectionEffect reflection => Reflection.OutputBounds(context, reflection, in source, visible),
                OuterShadowEffect shadow => ShadowEffects.OuterBounds(context, shadow, in source, visible),
                GlowEffect glow => Glow.OutputBounds(current.Bounds, visible, EffectRadius.ToDevicePixels(context, glow.Radius, "glow")),
                _ => default,
            };
            united = Union(united, reach);
        }

        LayerRect cut = GaussianBlur.Intersect(united, visible);
        return cut.IsEmpty ? current.Bounds : cut;
    }

    /// <summary>Unites two rectangles; an empty rectangle is the identity.</summary>
    internal static LayerRect Union(LayerRect a, LayerRect b)
    {
        if (a.IsEmpty)
        {
            return b;
        }

        if (b.IsEmpty)
        {
            return a;
        }

        return new LayerRect(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));
    }

    /// <summary>Rounds a rectangle of the device space outward to whole pixels within a clip; empty when it is not finite or misses the clip.</summary>
    /// <param name="left">The left edge.</param>
    /// <param name="top">The top edge.</param>
    /// <param name="right">The right edge.</param>
    /// <param name="bottom">The bottom edge.</param>
    /// <param name="clip">The rectangle that the result is cut down to.</param>
    /// <returns>The pixels that the rectangle touches within <paramref name="clip"/>.</returns>
    internal static LayerRect RoundOut(double left, double top, double right, double bottom, LayerRect clip)
    {
        if (clip.IsEmpty || !(left <= right) || !(top <= bottom))
        {
            return default;
        }

        double l = Math.Max(left, clip.Left);
        double t = Math.Max(top, clip.Top);
        double r = Math.Min(right, clip.Right);
        double b = Math.Min(bottom, clip.Bottom);
        if (!(l < r) || !(t < b))
        {
            return default;
        }

        return new LayerRect((int)Math.Floor(l), (int)Math.Floor(t), (int)Math.Ceiling(r), (int)Math.Ceiling(b));
    }
}

/// <summary>The content of a layer for the 16-bit effects: the premultiplied samples, their rectangle in the device space of the parent and the content bounds.</summary>
internal readonly struct EffectSource
{
    private readonly Surface16? _content;

    /// <summary>Creates the source of a stack that has 16-bit content, which the inner shadow and the fill overlay change in place.</summary>
    /// <param name="content">The content.</param>
    /// <param name="bounds">The rectangle of the parent that <paramref name="content"/> covers.</param>
    /// <param name="frame">The content bounds and the transform of the layer.</param>
    internal EffectSource(Surface16 content, LayerRect bounds, EffectFrame frame)
    {
        _content = content;
        Alpha = new AlphaRows(content);
        Bounds = bounds;
        Frame = frame;
    }

    /// <summary>Creates the source of a stack that reads the alpha of the 8-bit content only.</summary>
    /// <param name="content">The content.</param>
    /// <param name="bounds">The rectangle of the parent that <paramref name="content"/> covers.</param>
    /// <param name="frame">The content bounds and the transform of the layer.</param>
    internal EffectSource(Surface content, LayerRect bounds, EffectFrame frame)
    {
        _content = null;
        Alpha = new AlphaRows(content);
        Bounds = bounds;
        Frame = frame;
    }

    /// <summary>Gets the 16-bit content.</summary>
    /// <exception cref="InvalidOperationException">The source has 8-bit content.</exception>
    internal Surface16 Content => _content ?? throw new InvalidOperationException("The effect needs 16-bit content.");

    /// <summary>Gets the alpha of the content.</summary>
    internal AlphaRows Alpha { get; }

    /// <summary>Gets the rectangle of the parent that the content covers.</summary>
    internal LayerRect Bounds { get; }

    /// <summary>Gets the content bounds and the transform of the layer.</summary>
    internal EffectFrame Frame { get; }
}

/// <summary>A 2 × 2 matrix that maps column vectors: x' = A x + B y, y' = C x + D y.</summary>
/// <param name="A">The x part of x'.</param>
/// <param name="B">The y part of x'.</param>
/// <param name="C">The x part of y'.</param>
/// <param name="D">The y part of y'.</param>
internal readonly record struct Linear2(double A, double B, double C, double D)
{
    /// <summary>Gets the determinant.</summary>
    internal double Determinant => (A * D) - (B * C);

    /// <summary>Gives the product this × other: <paramref name="other"/> applies first.</summary>
    internal Linear2 Times(Linear2 other)
    {
        return new Linear2(
            (A * other.A) + (B * other.C),
            (A * other.B) + (B * other.D),
            (C * other.A) + (D * other.C),
            (C * other.B) + (D * other.D));
    }

    /// <summary>Gives the inverse; <see langword="false"/> when the determinant is 0 or not finite.</summary>
    internal bool TryInvert(out Linear2 inverse)
    {
        double determinant = Determinant;
        if (!double.IsFinite(determinant) || determinant == 0.0)
        {
            inverse = default;
            return false;
        }

        inverse = new Linear2(D / determinant, -B / determinant, -C / determinant, A / determinant);
        return double.IsFinite(inverse.A) && double.IsFinite(inverse.B) && double.IsFinite(inverse.C) && double.IsFinite(inverse.D);
    }

    /// <summary>Maps a vector.</summary>
    internal (double X, double Y) Apply(double x, double y)
    {
        return ((A * x) + (B * y), (C * x) + (D * y));
    }
}

/// <summary>
/// The content bounds of a layer in the device space of its parent and the linear part of the layer transform: the parallelogram
/// P0 + u Ex + v Ey (u, v in [0, 1]) that is the image of the content rectangle, and W, which maps the vectors of the space of the
/// <c>PushLayer</c> command to the device.
/// </summary>
internal readonly struct EffectFrame
{
    private readonly double _x0;
    private readonly double _y0;
    private readonly double _exX;
    private readonly double _exY;
    private readonly double _eyX;
    private readonly double _eyY;
    private readonly Matrix3x2 _transform;
    private readonly int _originX;
    private readonly int _originY;

    private EffectFrame(double x0, double y0, double exX, double exY, double eyX, double eyY, Matrix3x2 transform, int originX, int originY)
    {
        _x0 = x0;
        _y0 = y0;
        _exX = exX;
        _exY = exY;
        _eyX = eyX;
        _eyY = eyY;
        _transform = transform;
        _originX = originX;
        _originY = originY;
        Linear = new Linear2(transform.M11, transform.M21, transform.M12, transform.M22);
    }

    /// <summary>Gets W, the linear part of the layer transform as a column-vector matrix (the transforms of spec 03 map row vectors).</summary>
    internal Linear2 Linear { get; }

    /// <summary>Gets the column of the parent that is column 0 of the layer surface, which the current transform maps to.</summary>
    internal int OriginX => _originX;

    /// <summary>Gets the row of the parent that is row 0 of the layer surface, which the current transform maps to.</summary>
    internal int OriginY => _originY;

    /// <summary>
    /// Creates the frame of a layer: the content bounds are its bounds hint mapped with the current transform and moved to the device
    /// space of the parent by the origin of the layer surface, or, without a hint, the box of the content pixels whose alpha is not 0.
    /// </summary>
    /// <param name="context">The context of the render, whose current transform maps the space of the command to the layer surface.</param>
    /// <param name="hint">The bounds hint of the layer, or <see langword="null"/>.</param>
    /// <param name="content">The content of the layer before its effects; its rectangle is that of the layer surface.</param>
    /// <param name="frame">Receives the frame.</param>
    /// <returns><see langword="false"/> when every pixel of the content is transparent.</returns>
    /// <param name="placement">The rectangle of the layer in the parent, or <see langword="null"/> for that of <paramref name="content"/>.</param>
    internal static bool TryCreate(RenderContext context, RectangleF? hint, LayerContent content, out EffectFrame frame, LayerRect? placement = null)
    {
        frame = default;
        if (!TryFindAlpha(context, content, out LayerRect box))
        {
            return false;
        }

        Matrix3x2 transform = context.State.Transform;
        LayerRect origin = placement ?? content.Bounds;
        int originX = origin.Left;
        int originY = origin.Top;
        if (hint is { } rect)
        {
            double x = rect.X;
            double y = rect.Y;
            double x0 = (x * transform.M11) + (y * transform.M21) + transform.M31 + originX;
            double y0 = (x * transform.M12) + (y * transform.M22) + transform.M32 + originY;
            frame = new EffectFrame(
                x0,
                y0,
                rect.Width * (double)transform.M11,
                rect.Width * (double)transform.M12,
                rect.Height * (double)transform.M21,
                rect.Height * (double)transform.M22,
                transform,
                originX,
                originY);
        }
        else
        {
            frame = new EffectFrame(box.Left, box.Top, box.Width, 0.0, 0.0, box.Height, transform, originX, originY);
        }

        return true;
    }

    /// <summary>Gives the alignment point of the content bounds: a corner, the middle of an edge or the centre (spec 03 section 4.5).</summary>
    /// <param name="alignment">The alignment of the effect.</param>
    /// <returns>The point in the device space of the parent.</returns>
    internal (double X, double Y) Anchor(EffectAlignment alignment)
    {
        double u = alignment switch
        {
            EffectAlignment.TopLeft or EffectAlignment.Left or EffectAlignment.BottomLeft => 0.0,
            EffectAlignment.Top or EffectAlignment.Center or EffectAlignment.Bottom => 0.5,
            _ => 1.0,
        };
        double v = alignment switch
        {
            EffectAlignment.TopLeft or EffectAlignment.Top or EffectAlignment.TopRight => 0.0,
            EffectAlignment.Left or EffectAlignment.Center or EffectAlignment.Right => 0.5,
            _ => 1.0,
        };
        return Point(u, v);
    }

    /// <summary>Gives a corner of the content bounds: 0 top left, 1 top right, 2 bottom left, 3 bottom right.</summary>
    internal (double X, double Y) Corner(int corner)
    {
        return Point((corner & 1) == 0 ? 0.0 : 1.0, (corner & 2) == 0 ? 0.0 : 1.0);
    }

    /// <summary>Maps a vector of the space of the command to the device: W v.</summary>
    internal (double X, double Y) MapVector(double x, double y)
    {
        return Linear.Apply(x, y);
    }

    /// <summary>Maps a direction of the space of the command to a unit vector of the device; the direction itself when W collapses it.</summary>
    internal (double X, double Y) MapDirection(double radians)
    {
        (double sin, double cos) = DeterministicMath.SinCos(radians);
        (double x, double y) = MapVector(cos, sin);
        double length = Math.Sqrt((x * x) + (y * y));
        return length > 0.0 && double.IsFinite(length) ? (x / length, y / length) : (cos, sin);
    }

    /// <summary>
    /// Gives the device form W L W⁻¹ of the scale and skew of an effect, where L maps an offset (dx, dy) from the anchor to
    /// (s_x dx + tan(k_x) s_y dy, s_y dy + tan(k_y) s_x dx) as <see cref="EffectBounds"/> does.
    /// </summary>
    /// <param name="scaleX">The horizontal scale.</param>
    /// <param name="scaleY">The vertical scale; negative mirrors.</param>
    /// <param name="skewX">The horizontal skew in radians.</param>
    /// <param name="skewY">The vertical skew in radians.</param>
    /// <param name="forward">Receives the device matrix.</param>
    /// <param name="inverse">Receives its inverse.</param>
    /// <returns><see langword="false"/> when the layer transform or the effect transform is singular or not finite.</returns>
    internal bool TryDeviceLinear(double scaleX, double scaleY, double skewX, double skewY, out Linear2 forward, out Linear2 inverse)
    {
        forward = default;
        inverse = default;
        double tanX = DeterministicMath.Tan(skewX);
        double tanY = DeterministicMath.Tan(skewY);
        var effect = new Linear2(scaleX, tanX * scaleY, tanY * scaleX, scaleY);
        if (!Linear.TryInvert(out Linear2 linearInverse))
        {
            return false;
        }

        forward = Linear.Times(effect).Times(linearInverse);
        if (!forward.TryInvert(out inverse) || Math.Abs(effect.Determinant) < 1e-9)
        {
            forward = default;
            inverse = default;
            return false;
        }

        return true;
    }

    /// <summary>Maps a rectangle of the space of the command to the device space of the parent and rounds the box of its corners outward within a clip.</summary>
    /// <param name="rect">The rectangle.</param>
    /// <param name="clip">The rectangle that the result is cut down to.</param>
    /// <returns>The pixels the mapped rectangle touches within <paramref name="clip"/>; empty when it is not finite.</returns>
    internal LayerRect DeviceBox(RectangleF rect, LayerRect clip)
    {
        double minX = double.PositiveInfinity;
        double minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double maxY = double.NegativeInfinity;
        for (int corner = 0; corner < 4; corner++)
        {
            double x = (corner & 1) == 0 ? rect.X : (double)rect.X + rect.Width;
            double y = (corner & 2) == 0 ? rect.Y : (double)rect.Y + rect.Height;
            double dx = (x * _transform.M11) + (y * _transform.M21) + _transform.M31 + _originX;
            double dy = (x * _transform.M12) + (y * _transform.M22) + _transform.M32 + _originY;
            minX = Math.Min(minX, dx);
            minY = Math.Min(minY, dy);
            maxX = Math.Max(maxX, dx);
            maxY = Math.Max(maxY, dy);
        }

        return EffectPipeline.RoundOut(minX, minY, maxX, maxY, clip);
    }

    private (double X, double Y) Point(double u, double v)
    {
        return (_x0 + (u * _exX) + (v * _eyX), _y0 + (u * _exY) + (v * _eyY));
    }

    // The box of the content pixels whose alpha is not 0, in the device space of the parent.
    private static bool TryFindAlpha(RenderContext context, LayerContent content, out LayerRect box)
    {
        Surface surface = content.Surface;
        int left = int.MaxValue;
        int top = int.MaxValue;
        int right = int.MinValue;
        int bottom = int.MinValue;
        for (int y = 0; y < surface.Height; y++)
        {
            GaussianBlur.CheckCancellation(context, y);
            ReadOnlySpan<byte> row = surface.GetRow(y);
            for (int x = 0; x < surface.Width; x++)
            {
                if (row[(x * Surface.BytesPerPixel) + 3] != 0)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x + 1);
                    top = Math.Min(top, y);
                    bottom = y + 1;
                }
            }
        }

        if (left == int.MaxValue)
        {
            box = default;
            return false;
        }

        box = new LayerRect(left + content.Bounds.Left, top + content.Bounds.Top, right + content.Bounds.Left, bottom + content.Bounds.Top);
        return true;
    }
}

/// <summary>
/// The transform of an outer shadow or a reflection in the device space of the parent: q = a + L (p − a) + o, with a the alignment point,
/// L the device form of the scale and skew (<see cref="EffectFrame.TryDeviceLinear"/>) and o the offset by the distance along the
/// direction; and its inverse, which the resampling uses.
/// </summary>
internal readonly struct EffectTransform
{
    private EffectTransform(double anchorX, double anchorY, Linear2 forward, Linear2 inverse, double offsetX, double offsetY)
    {
        AnchorX = anchorX;
        AnchorY = anchorY;
        Forward = forward;
        Inverse = inverse;
        OffsetX = offsetX;
        OffsetY = offsetY;
    }

    /// <summary>Gets the x of the alignment point.</summary>
    internal double AnchorX { get; }

    /// <summary>Gets the y of the alignment point.</summary>
    internal double AnchorY { get; }

    /// <summary>Gets L.</summary>
    internal Linear2 Forward { get; }

    /// <summary>Gets L⁻¹.</summary>
    internal Linear2 Inverse { get; }

    /// <summary>Gets the x of the offset.</summary>
    internal double OffsetX { get; }

    /// <summary>Gets the y of the offset.</summary>
    internal double OffsetY { get; }

    /// <summary>Creates the transform of an effect; <see langword="false"/> when it is singular or not finite, and the effect draws nothing.</summary>
    internal static bool TryCreate(
        in EffectFrame frame,
        EffectAlignment alignment,
        double scaleX,
        double scaleY,
        double skewX,
        double skewY,
        double distance,
        double direction,
        out EffectTransform transform)
    {
        transform = default;
        if (!frame.TryDeviceLinear(scaleX, scaleY, skewX, skewY, out Linear2 forward, out Linear2 inverse))
        {
            return false;
        }

        (double anchorX, double anchorY) = frame.Anchor(alignment);
        (double sin, double cos) = DeterministicMath.SinCos(direction);
        (double offsetX, double offsetY) = frame.MapVector(distance * cos, distance * sin);
        if (!double.IsFinite(anchorX) || !double.IsFinite(anchorY) || !double.IsFinite(offsetX) || !double.IsFinite(offsetY))
        {
            return false;
        }

        transform = new EffectTransform(anchorX, anchorY, forward, inverse, offsetX, offsetY);
        return true;
    }

    /// <summary>Maps a point of the source to the output.</summary>
    internal (double X, double Y) Map(double x, double y)
    {
        (double dx, double dy) = Forward.Apply(x - AnchorX, y - AnchorY);
        return (AnchorX + dx + OffsetX, AnchorY + dy + OffsetY);
    }

    /// <summary>Maps a point of the output back to the source.</summary>
    internal (double X, double Y) MapBack(double x, double y)
    {
        (double dx, double dy) = Inverse.Apply(x - AnchorX - OffsetX, y - AnchorY - OffsetY);
        return (AnchorX + dx, AnchorY + dy);
    }

    /// <summary>
    /// Gives the pixels that the resampled image of a source rectangle can reach within a clip: the pixels whose centres lie in the box
    /// of the mapped corners of the rectangle grown by half a pixel, which is where the bilinear support of its pixel centres ends.
    /// </summary>
    internal LayerRect Bounds(LayerRect source, LayerRect clip)
    {
        double minX = double.PositiveInfinity;
        double minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double maxY = double.NegativeInfinity;
        for (int corner = 0; corner < 4; corner++)
        {
            double x = (corner & 1) == 0 ? source.Left - 0.5 : source.Right + 0.5;
            double y = (corner & 2) == 0 ? source.Top - 0.5 : source.Bottom + 0.5;
            (double mx, double my) = Map(x, y);
            minX = Math.Min(minX, mx);
            minY = Math.Min(minY, my);
            maxX = Math.Max(maxX, mx);
            maxY = Math.Max(maxY, my);
        }

        // Pixel q has its centre q + 0.5 inside (min, max) only when ⌊min + 0.5⌋ ≤ q < ⌈max − 0.5⌉; the box is cut to the clip first.
        if (clip.IsEmpty || !(minX <= maxX) || !(minY <= maxY))
        {
            return default;
        }

        double left = Math.Floor(Math.Max(minX, clip.Left - 1.0) + 0.5);
        double top = Math.Floor(Math.Max(minY, clip.Top - 1.0) + 0.5);
        double right = Math.Ceiling(Math.Min(maxX, clip.Right + 1.0) - 0.5);
        double bottom = Math.Ceiling(Math.Min(maxY, clip.Bottom + 1.0) - 0.5);
        var rect = new LayerRect((int)Math.Max(left, clip.Left), (int)Math.Max(top, clip.Top), (int)Math.Min(right, clip.Right), (int)Math.Min(bottom, clip.Bottom));
        return rect.IsEmpty ? default : rect;
    }

    /// <summary>
    /// Gives the pixels of a source rectangle that the taps of the pixels of an output rectangle can read. A blur of a large radius makes the source far larger than the output,
    /// so only this part of it is computed.
    /// </summary>
    /// <param name="output">The pixels that are resampled.</param>
    /// <param name="source">The rectangle of the source.</param>
    /// <returns>A part of <paramref name="source"/>, with a margin for the rounding; empty when no tap lies in it.</returns>
    internal LayerRect SourceBounds(LayerRect output, LayerRect source)
    {
        double minX = double.PositiveInfinity;
        double minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double maxY = double.NegativeInfinity;
        for (int corner = 0; corner < 4; corner++)
        {
            (double x, double y) = MapBack((corner & 1) == 0 ? output.Left : output.Right, (corner & 2) == 0 ? output.Top : output.Bottom);
            if (!double.IsFinite(x) || !double.IsFinite(y))
            {
                return source;
            }

            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        // Two pixels hold the taps on both sides of a point; the other term is far above the rounding of the coordinates.
        const double Taps = 2.0;
        const double Rounding = 1e-9;
        double marginX = Taps + (Rounding * Math.Max(Math.Abs(minX), Math.Abs(maxX)));
        double marginY = Taps + (Rounding * Math.Max(Math.Abs(minY), Math.Abs(maxY)));
        double left = Math.Max(source.Left, Math.Floor(minX - marginX));
        double top = Math.Max(source.Top, Math.Floor(minY - marginY));
        double right = Math.Min(source.Right, Math.Ceiling(maxX + marginX));
        double bottom = Math.Min(source.Bottom, Math.Ceiling(maxY + marginY));
        return right > left && bottom > top ? new LayerRect((int)left, (int)top, (int)right, (int)bottom) : default;
    }
}

/// <summary>
/// Bilinear sampling of a <see cref="Surface16"/> or an <see cref="AlphaPlane"/> at a point of the device space, transparent outside the surface: the weights of the
/// fractional position are quantized to 1/65,536 and the four taps are combined in integers, (top × (65,536 − w_y) + bottom × w_y +
/// 2^31) >> 32 with top and bottom the horizontal mixes, so the result is the same on every platform and a premultiplied pixel stays
/// premultiplied.
/// </summary>
internal readonly ref struct Sampler16
{
    private const uint WeightOne = 65_536;

    private readonly ReadOnlySpan<ushort> _samples;
    private readonly int _stride;
    private readonly int _step;
    private readonly int _width;
    private readonly int _height;
    private readonly int _left;
    private readonly int _top;

    // The rectangle that the points are located in, and the pixel of it that the surface starts with.
    private readonly int _wholeWidth;
    private readonly int _wholeHeight;
    private readonly int _shiftX;
    private readonly int _shiftY;

    /// <summary>Creates a sampler of a surface that covers a rectangle of the device space.</summary>
    internal Sampler16(Surface16 surface, LayerRect bounds)
        : this(surface, bounds, bounds)
    {
    }

    /// <summary>
    /// Creates a sampler of a surface that holds a part of a rectangle of the device space. The weights are those of the whole rectangle, to the last bit; the pixels outside
    /// the part must not be sampled.
    /// </summary>
    internal Sampler16(Surface16 surface, LayerRect part, LayerRect whole)
        : this(surface.Samples, surface.StrideSamples, Surface16.SamplesPerPixel, surface.Width, surface.Height, part, whole)
    {
    }

    /// <summary>Creates a sampler of a plane, whose alpha is channel 0, that holds a part of a rectangle of the device space.</summary>
    internal Sampler16(AlphaPlane plane, LayerRect part, LayerRect whole)
        : this(plane.Samples, plane.Width, 1, plane.Width, plane.Height, part, whole)
    {
    }

    private Sampler16(ReadOnlySpan<ushort> samples, int stride, int step, int width, int height, LayerRect part, LayerRect whole)
    {
        _samples = samples;
        _stride = stride;
        _step = step;
        _width = width;
        _height = height;
        _left = whole.Left;
        _top = whole.Top;
        _wholeWidth = whole.Width;
        _wholeHeight = whole.Height;
        _shiftX = part.Left - whole.Left;
        _shiftY = part.Top - whole.Top;
    }

    /// <summary>Finds the taps of a point: the pixel (x0, y0) whose centre is up and left of it and the weights of the next column and row.</summary>
    /// <returns><see langword="false"/> when the point is more than a pixel away from every pixel centre, and every sample there is 0.</returns>
    internal bool Locate(double x, double y, out int x0, out int y0, out uint weightX, out uint weightY)
    {
        double u = x - _left - 0.5;
        double v = y - _top - 0.5;
        if (!(u > -1.0 && u < _wholeWidth && v > -1.0 && v < _wholeHeight))
        {
            x0 = 0;
            y0 = 0;
            weightX = 0;
            weightY = 0;
            return false;
        }

        double fu = Math.Floor(u);
        double fv = Math.Floor(v);
        x0 = (int)fu - _shiftX;
        y0 = (int)fv - _shiftY;
        weightX = (uint)Math.Floor(((u - fu) * WeightOne) + 0.5);
        weightY = (uint)Math.Floor(((v - fv) * WeightOne) + 0.5);
        if (weightX == WeightOne)
        {
            x0++;
            weightX = 0;
        }

        if (weightY == WeightOne)
        {
            y0++;
            weightY = 0;
        }

        return true;
    }

    /// <summary>Interpolates one channel at the taps that <see cref="Locate"/> found.</summary>
    internal ushort Sample(int x0, int y0, uint weightX, uint weightY, int channel)
    {
        uint top = Mix(Tap(x0, y0, channel), Tap(x0 + 1, y0, channel), weightX);
        uint bottom = Mix(Tap(x0, y0 + 1, channel), Tap(x0 + 1, y0 + 1, channel), weightX);
        ulong value = ((ulong)top * (WeightOne - weightY)) + ((ulong)bottom * weightY) + (1UL << 31);
        return (ushort)(value >> 32);
    }

    private static uint Mix(uint first, uint second, uint weight)
    {
        return (first * (WeightOne - weight)) + (second * weight);
    }

    private uint Tap(int x, int y, int channel)
    {
        if ((uint)x >= (uint)_width || (uint)y >= (uint)_height)
        {
            return 0;
        }

        return _samples[(y * _stride) + (x * _step) + channel];
    }
}
