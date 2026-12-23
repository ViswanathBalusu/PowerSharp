// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Themes;
using LayerBlend = PowerSharp.Graphics.Layers.BlendMode;

namespace PowerSharp.Rendering.Scene;

/// <summary>Turns the effects of a shape into effects of the display list (FR-SCN-181, spec 24 section 6.7.1).</summary>
/// <remarks>
/// Lengths become page points and angles radians on the page. The effects that would change nothing are left out; a shadow without distance and
/// blur lies exactly behind the shape and is one of them.
/// <para>
/// Measured: the σ of a blur of PowerPoint is a third of its radius, for shadows, reflections and the blur effect. That of the display list is half of the radius,
/// so these radii are two thirds of the declared ones.
/// </para>
/// </remarks>
internal static class EffectStackMapper
{
    /// <summary>Gets the effects, or an empty stack when none is visible.</summary>
    /// <param name="effects">The declared effects.</param>
    /// <param name="colors">The theme that resolves the colors.</param>
    /// <param name="placement">Where the shape lies.</param>
    /// <param name="addOverlay">Adds the paint of a fill overlay; <see langword="null"/> when it draws nothing.</param>
    /// <param name="reflectionPlacement">The box of the reflection when it is another one.</param>
    internal static EffectStack Map(EffectList effects, EffectiveTheme colors, in EffectPlacement placement, Func<Fill, PaintId?> addOverlay, EffectPlacement? reflectionPlacement = null)
    {
        var stack = new List<Effect>();
        if (effects.SoftEdge is { } softEdge && Points(softEdge.Radius) is > 0 and var softRadius)
        {
            stack.Add(new SoftEdgeEffect(softRadius));
        }

        if (effects.Blur is { } blur && BlurRadius(blur.Radius) is > 0 and var blurRadius)
        {
            stack.Add(new BlurEffect(blurRadius, blur.Grow));
        }

        AddInnerShadow(stack, effects.InnerShadow, colors, placement);
        if (effects.FillOverlay is { Fill: not NoFill } overlay && addOverlay(overlay.Fill) is { } paint)
        {
            stack.Add(new FillOverlayEffect(paint, MapOverlay(overlay.Blend)));
        }

        AddReflection(stack, effects.Reflection, reflectionPlacement ?? placement);
        AddOuterShadow(stack, effects.OuterShadow, colors, placement);
        if (effects.PresetShadow is { } preset)
        {
            foreach (OuterShadow shadow in PresetShadowTable.Expand(preset))
            {
                AddOuterShadow(stack, shadow, colors, placement);
            }
        }

        if (effects.Glow is { } glow && Points(glow.Radius) is > 0 and var glowRadius && colors.Resolve(glow.Color) is { A: > 0 } glowColor)
        {
            stack.Add(new GlowEffect(glowColor, glowRadius));
        }

        return EffectStack.Create(stack);
    }

    private static void AddInnerShadow(List<Effect> stack, InnerShadow? shadow, EffectiveTheme colors, in EffectPlacement placement)
    {
        if (shadow is null)
        {
            return;
        }

        float blur = BlurRadius(shadow.BlurRadius);
        float distance = Points(shadow.Distance);
        ColorF color = colors.Resolve(shadow.Color);
        if (color.A > 0 && (blur > 0 || distance > 0))
        {
            // PowerPoint shades the side that the direction points to; the display list moves the shade away from the opposite side. The
            // direction always turns and mirrors with the shape.
            float direction = Radians(shadow.Direction) + MathF.PI;
            stack.Add(new InnerShadowEffect(color, blur, distance, EffectSpace.ToPageDirection(direction, placement.Transform)));
        }
    }

    private static void AddOuterShadow(List<Effect> stack, OuterShadow? shadow, EffectiveTheme colors, in EffectPlacement placement)
    {
        if (shadow is null || shadow.ScaleX == default || shadow.ScaleY == default)
        {
            return;
        }

        CopyPlacement declared = new(
            Points(shadow.Distance),
            Radians(shadow.Direction),
            Fraction(shadow.ScaleX),
            Fraction(shadow.ScaleY),
            Skew(shadow.SkewX, shadow.ScaleY),
            Skew(shadow.SkewY, shadow.ScaleX),
            shadow.Alignment);
        float blur = BlurRadius(shadow.BlurRadius);
        ColorF color = colors.Resolve(shadow.Color);
        bool isHidden = blur == 0 && declared is { Distance: 0, ScaleX: 1, ScaleY: 1, SkewX: 0, SkewY: 0 };
        if (color.A > 0 && !isHidden)
        {
            CopyPlacement placed = placement.Place(declared, shadow.RotateWithShape);
            stack.Add(new OuterShadowEffect(
                color,
                blur,
                placed.Distance,
                placed.Direction,
                placed.ScaleX,
                placed.ScaleY,
                placed.SkewX,
                placed.SkewY,
                Map(placed.Alignment),
                shadow.RotateWithShape));
        }
    }

    private static void AddReflection(List<Effect> stack, Reflection? reflection, in EffectPlacement placement)
    {
        if (reflection is null || reflection.ScaleX == default || reflection.ScaleY == default)
        {
            return;
        }

        float startOpacity = Math.Clamp(Fraction(reflection.StartOpacity), 0, 1);
        float endOpacity = Math.Clamp(Fraction(reflection.EndOpacity), 0, 1);
        if (startOpacity == 0 && endOpacity == 0)
        {
            return;
        }

        CopyPlacement declared = new(
            Points(reflection.Distance),
            Radians(reflection.Direction),
            Fraction(reflection.ScaleX),
            Fraction(reflection.ScaleY),
            Skew(reflection.SkewX, reflection.ScaleY),
            Skew(reflection.SkewY, reflection.ScaleX),
            reflection.Alignment);
        bool rotates = reflection.RotateWithShape;
        CopyPlacement placed = placement.Place(declared, rotates);
        float fade = Radians(reflection.FadeDirection);
        float start = Math.Clamp(Fraction(reflection.StartPosition), 0, 1);
        float end = Math.Clamp(Fraction(reflection.EndPosition), 0, 1);
        stack.Add(new ReflectionEffect(
            BlurRadius(reflection.BlurRadius),
            startOpacity,
            endOpacity,
            placement.PlaceOnFade(start, fade, declared, rotates),
            placement.PlaceOnFade(end, fade, declared, rotates),
            placed.Distance,
            placed.Direction,
            rotates ? EffectSpace.ToPageDirection(fade, placement.Transform) : fade,
            placed.ScaleX,
            placed.ScaleY,
            placed.SkewX,
            placed.SkewY,
            Map(placed.Alignment),
            rotates));
    }

    private static EffectAlignment Map(RectAlignment alignment)
    {
        return alignment switch
        {
            RectAlignment.TopLeft => EffectAlignment.TopLeft,
            RectAlignment.Top => EffectAlignment.Top,
            RectAlignment.TopRight => EffectAlignment.TopRight,
            RectAlignment.Left => EffectAlignment.Left,
            RectAlignment.Center => EffectAlignment.Center,
            RectAlignment.Right => EffectAlignment.Right,
            RectAlignment.BottomLeft => EffectAlignment.BottomLeft,
            RectAlignment.BottomRight => EffectAlignment.BottomRight,
            _ => EffectAlignment.Bottom,
        };
    }

    /// <summary>Gets the blend mode of the overlay of a shape. Measured: what the file calls <c>over</c> is the mode "overlay" in PowerPoint.</summary>
    internal static LayerBlend MapOverlay(BlendMode blend)
    {
        return blend == BlendMode.Over ? LayerBlend.Overlay : Map(blend);
    }

    internal static LayerBlend Map(BlendMode blend)
    {
        return blend switch
        {
            BlendMode.Multiply => LayerBlend.Multiply,
            BlendMode.Screen => LayerBlend.Screen,
            BlendMode.Darken => LayerBlend.Darken,
            BlendMode.Lighten => LayerBlend.Lighten,
            _ => LayerBlend.Normal,
        };
    }

    private static float Points(Length length)
    {
        return Math.Max(length.ToPagePoints(), 0);
    }

    private static float BlurRadius(Length length)
    {
        return Points(length) * 2 / 3;
    }

    private static float Fraction(Ratio ratio)
    {
        return (float)ratio.ToFraction();
    }

    /// <summary>
    /// Converts a skew. PowerPoint moves a point by the tangent times its distance in the content, also when that direction is scaled; the display
    /// list multiplies the scaled distance.
    /// </summary>
    private static float Skew(Angle skew, Ratio scale)
    {
        double factor = scale.ToFraction();
        float angle = Radians(skew);
        return angle == 0 || factor == 0 ? angle : (float)DeterministicMath.Atan(DeterministicMath.Tan(angle) / factor);
    }

    private static float Radians(Angle angle)
    {
        return (float)angle.Radians;
    }
}
