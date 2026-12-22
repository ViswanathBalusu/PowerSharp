// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

#pragma warning disable PSR003 // Lengths and angles are float points and radians of the display list (spec 03 section 4.5, IR-DLS-008), not Length values.
namespace PowerSharp.Graphics.Effects;

/// <summary>
/// The output bounds of effects and the effect bounds of a layer (spec 03 section 4.5, FR-DLS-044): how far an effect draws beyond
/// its content, so that backends can size raster islands and callers can bound a layer.
/// </summary>
/// <remarks>
/// <para>
/// All rectangles are in page space and all lengths are page-space points (FR-DLS-046). The bounds of an effect are computed from
/// the content bounds alone, not from the output of another effect of the stack: <see cref="Compute"/> is the union of the content
/// bounds and the output bounds of every effect. Blur kernels are Gaussian with σ = radius / 2 evaluated to 3σ (spec 03 section 4.5),
/// so a blur radius <c>r</c> grows a rectangle by <c>1.5·r</c> on every side.
/// </para>
/// <list type="bullet">
/// <item><description><see cref="OuterShadowEffect"/> and <see cref="ReflectionEffect"/>: the content bounds are scaled by the scale
/// factors and then skewed by the skew angles about the anchor the alignment names (a negative scale mirrors, so a reflection mirrors
/// about its alignment edge through <c>ScaleY</c>); the skew moves a point by <c>tan(skewX)·dy</c> horizontally and
/// <c>tan(skewY)·dx</c> vertically, where <c>dx</c> and <c>dy</c> are the scaled offsets from the anchor. The box of the four
/// transformed corners is moved by <c>distance</c> along the direction and grown by 3σ of the blur.</description></item>
/// <item><description><see cref="GlowEffect"/>: the content bounds grown by the radius, which the glow of PowerPoint just reaches: 0.46 of the
/// radius at full strength and three times a σ of a sixth of it.</description></item>
/// <item><description><see cref="BlurEffect"/>: the content bounds grown by 3σ when <see cref="BlurEffect.GrowBounds"/> is set,
/// otherwise the content bounds.</description></item>
/// <item><description><see cref="SoftEdgeEffect"/>, <see cref="InnerShadowEffect"/> and <see cref="FillOverlayEffect"/>: the content
/// bounds; they draw only inside the alpha of the content.</description></item>
/// </list>
/// <para>
/// A content rectangle with a negative width or height is normalized first. A rectangle with zero width or height (a hairline) is a
/// valid extent and gets its effect bounds like any other. A content rectangle that is not finite is returned unchanged, because
/// no bounds can be computed from it. A skew angle near a quarter turn gives very large or infinite bounds, which callers treat as
/// unbounded. The computation runs in <see cref="double"/> with <see cref="DeterministicMath"/> and rounds to <see cref="float"/> once at the end, so
/// the results are the same on every platform.
/// </para>
/// </remarks>
public static class EffectBounds
{
    // Blur kernels reach 3 sigma and sigma is half the radius (spec 03 section 4.5).
    private const double KernelExtentPerRadius = 1.5;

    // A glow dilates by 0.46 of the radius and blurs with a sigma of a sixth of it, which reaches 3 sigma further: 0.96 of the radius.
    private const double GlowExtentPerRadius = 1;

    /// <summary>Gets the bounds of a layer's content together with all effects: the union of the content bounds and the output bounds of every effect.</summary>
    /// <param name="contentBounds">The bounds of the content in page space.</param>
    /// <param name="stack">The effects of the layer in any order, or <see langword="null"/> for none.</param>
    /// <returns>The smallest rectangle that contains <paramref name="contentBounds"/> and the output bounds of every effect; the normalized content bounds when there is no effect.</returns>
    public static RectangleF Compute(RectangleF contentBounds, EffectStack? stack)
    {
        if (!contentBounds.IsFinite)
        {
            return contentBounds;
        }

        var content = Box.Of(contentBounds);
        Box union = content;
        if (stack is not null)
        {
            foreach (Effect effect in stack.AsSpan())
            {
                union = Box.Union(union, Output(content, effect));
            }
        }

        return union.ToRectangle();
    }

    /// <summary>Gets the output bounds of one effect: the area it may draw into, which is not necessarily a superset of the content bounds.</summary>
    /// <param name="contentBounds">The bounds of the content in page space.</param>
    /// <param name="effect">The effect.</param>
    /// <returns>The transformed, offset and grown content bounds for a shadow or reflection, the grown bounds for a glow or a growing blur, and the normalized content bounds for the other effects.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="effect"/> is <see langword="null"/>.</exception>
    public static RectangleF OutputBounds(RectangleF contentBounds, Effect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        if (!contentBounds.IsFinite)
        {
            return contentBounds;
        }

        return Output(Box.Of(contentBounds), effect).ToRectangle();
    }

    private static Box Output(Box content, Effect effect)
    {
        return effect switch
        {
            OuterShadowEffect shadow => Offset(content, shadow.Alignment, shadow.ScaleX, shadow.ScaleY, shadow.SkewX, shadow.SkewY, shadow.Distance, shadow.Direction, shadow.BlurRadius),
            ReflectionEffect reflection => Offset(content, reflection.Alignment, reflection.ScaleX, reflection.ScaleY, reflection.SkewX, reflection.SkewY, reflection.Distance, reflection.Direction, reflection.BlurRadius),
            GlowEffect glow => content.Grow(GlowExtentPerRadius * glow.Radius),
            BlurEffect blur => blur.GrowBounds ? content.Grow(KernelExtentPerRadius * blur.Radius) : content,
            SoftEdgeEffect or InnerShadowEffect or FillOverlayEffect => content,
            _ => throw new ArgumentException("The effect is not one of the effects of spec 03 section 4.5.", nameof(effect)),
        };
    }

    // Scale, then skew, both about the anchor; then offset along the direction and grow by 3 sigma (RR-FMT-027, RR-FMT-029).
    private static Box Offset(Box content, EffectAlignment alignment, double scaleX, double scaleY, double skewX, double skewY, double distance, double direction, double blurRadius)
    {
        (double anchorX, double anchorY) = content.Anchor(alignment);
        double tanX = DeterministicMath.Tan(skewX);
        double tanY = DeterministicMath.Tan(skewY);
        (double sin, double cos) = DeterministicMath.SinCos(direction);
        double offsetX = distance * cos;
        double offsetY = distance * sin;

        Box result = Box.Empty;
        for (int corner = 0; corner < 4; corner++)
        {
            double x = (corner & 1) == 0 ? content.Left : content.Right;
            double y = (corner & 2) == 0 ? content.Top : content.Bottom;
            double scaledX = (x - anchorX) * scaleX;
            double scaledY = (y - anchorY) * scaleY;
            double skewedX = scaledX + (tanX * scaledY);
            double skewedY = scaledY + (tanY * scaledX);
            result = result.Include(anchorX + skewedX + offsetX, anchorY + skewedY + offsetY);
        }

        return result.Grow(KernelExtentPerRadius * blurRadius);
    }

    private readonly struct Box
    {
        private Box(double left, double top, double right, double bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        // The identity of Include: the first point replaces it.
        internal static Box Empty => new(double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity);

        internal double Left { get; }

        internal double Top { get; }

        internal double Right { get; }

        internal double Bottom { get; }

        internal static Box Of(RectangleF rectangle)
        {
            double x0 = rectangle.X;
            double y0 = rectangle.Y;
            double x1 = x0 + rectangle.Width;
            double y1 = y0 + rectangle.Height;
            return new Box(Math.Min(x0, x1), Math.Min(y0, y1), Math.Max(x0, x1), Math.Max(y0, y1));
        }

        internal static Box Union(Box a, Box b)
        {
            return new Box(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));
        }

        internal Box Include(double x, double y)
        {
            return new Box(Math.Min(Left, x), Math.Min(Top, y), Math.Max(Right, x), Math.Max(Bottom, y));
        }

        internal Box Grow(double amount)
        {
            return new Box(Left - amount, Top - amount, Right + amount, Bottom + amount);
        }

        internal (double X, double Y) Anchor(EffectAlignment alignment)
        {
            double middleX = Left + ((Right - Left) / 2.0);
            double middleY = Top + ((Bottom - Top) / 2.0);
            double x = alignment switch
            {
                EffectAlignment.TopLeft or EffectAlignment.Left or EffectAlignment.BottomLeft => Left,
                EffectAlignment.Top or EffectAlignment.Center or EffectAlignment.Bottom => middleX,
                _ => Right,
            };
            double y = alignment switch
            {
                EffectAlignment.TopLeft or EffectAlignment.Top or EffectAlignment.TopRight => Top,
                EffectAlignment.Left or EffectAlignment.Center or EffectAlignment.Right => middleY,
                _ => Bottom,
            };
            return (x, y);
        }

        internal RectangleF ToRectangle()
        {
            return new RectangleF((float)Left, (float)Top, (float)(Right - Left), (float)(Bottom - Top));
        }
    }
}
